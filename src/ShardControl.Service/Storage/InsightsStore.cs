using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using ShardControl.Contracts;

namespace ShardControl.Service.Storage;

/// <summary>Una riga dei dati giornalieri del PC.</summary>
public sealed record DailyMetrics(DateOnly Day, double? DiskUsedGb, double? DiskTotalGb, int? BootSeconds, double OnHours);

/// <summary>
/// Dati per statistiche, salute ed eventi, nello stesso database dello storico (history.db).
/// Restano sul PC: a Shard arrivano solo i check-up dei PC Pro e VIP.
/// </summary>
public sealed class InsightsStore
{
    private readonly string connectionString;
    private readonly JsonSerializerOptions json;

    public InsightsStore(DataPaths paths, JsonSerializerOptions json)
    {
        this.json = json;
        connectionString = new SqliteConnectionStringBuilder { DataSource = paths.HistoryDatabase, Pooling = false }.ToString();
        Execute("""
            CREATE TABLE IF NOT EXISTS metrics_daily (
                day TEXT PRIMARY KEY,
                disk_used_gb REAL, disk_total_gb REAL, boot_seconds INTEGER,
                on_hours REAL NOT NULL DEFAULT 0
            );
            CREATE TABLE IF NOT EXISTS cpu_samples (at TEXT NOT NULL, cpu INTEGER NOT NULL, ram INTEGER);
            CREATE INDEX IF NOT EXISTS ix_cpu_samples_at ON cpu_samples(at);
            CREATE TABLE IF NOT EXISTS events (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                key TEXT NOT NULL UNIQUE,
                at TEXT NOT NULL, kind TEXT NOT NULL, severity TEXT NOT NULL,
                title TEXT NOT NULL, detail TEXT NOT NULL, steps TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_events_at ON events(at);
            CREATE TABLE IF NOT EXISTS state (key TEXT PRIMARY KEY, value TEXT NOT NULL);
            """);
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        return connection;
    }

    private int Execute(string sql, params (string Name, object? Value)[] parameters)
    {
        using var connection = Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd.ExecuteNonQuery();
    }

    private static string Iso(DateTimeOffset at) => at.UtcDateTime.ToString("O");
    private static string Day(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    // ── dati giornalieri ──

    /// <summary>Aggiorna il giorno: i valori nulli non cancellano quelli già salvati; le ore di accensione si sommano.</summary>
    public void UpsertDaily(DateOnly day, double? diskUsedGb, double? diskTotalGb, int? bootSeconds, double addOnHours) => Execute("""
        INSERT INTO metrics_daily (day, disk_used_gb, disk_total_gb, boot_seconds, on_hours) VALUES ($day, $used, $total, $boot, $hours)
        ON CONFLICT(day) DO UPDATE SET
            disk_used_gb = COALESCE($used, disk_used_gb),
            disk_total_gb = COALESCE($total, disk_total_gb),
            boot_seconds = COALESCE($boot, boot_seconds),
            on_hours = MIN(24, on_hours + $hours)
        """, ("$day", Day(day)), ("$used", diskUsedGb), ("$total", diskTotalGb), ("$boot", bootSeconds), ("$hours", addOnHours));

    public IReadOnlyList<DailyMetrics> Daily(DateOnly since)
    {
        using var connection = Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT day, disk_used_gb, disk_total_gb, boot_seconds, on_hours FROM metrics_daily WHERE day >= $since ORDER BY day";
        cmd.Parameters.AddWithValue("$since", Day(since));
        using var r = cmd.ExecuteReader();
        var list = new List<DailyMetrics>();
        while (r.Read())
            list.Add(new DailyMetrics(DateOnly.Parse(r.GetString(0), CultureInfo.InvariantCulture),
                r.IsDBNull(1) ? null : r.GetDouble(1), r.IsDBNull(2) ? null : r.GetDouble(2),
                r.IsDBNull(3) ? null : r.GetInt32(3), r.GetDouble(4)));
        return list;
    }

    // ── carico della CPU ──

    public void AddCpuSample(DateTimeOffset at, int cpu, int? ram) =>
        Execute("INSERT INTO cpu_samples (at, cpu, ram) VALUES ($at, $cpu, $ram)", ("$at", Iso(at)), ("$cpu", cpu), ("$ram", ram));

    /// <summary>Media e massimo per ora.</summary>
    public IReadOnlyList<CpuPoint> CpuHourly(DateTimeOffset since)
    {
        using var connection = Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT substr(at, 1, 13) AS hour, ROUND(AVG(cpu)), MAX(cpu) FROM cpu_samples
            WHERE at >= $since GROUP BY hour ORDER BY hour
            """;
        cmd.Parameters.AddWithValue("$since", Iso(since));
        using var r = cmd.ExecuteReader();
        var list = new List<CpuPoint>();
        while (r.Read())
            list.Add(new CpuPoint(DateTimeOffset.Parse(r.GetString(0) + ":00:00Z", CultureInfo.InvariantCulture), (int)r.GetDouble(1), r.GetInt32(2)));
        return list;
    }

    // ── eventi ──

    /// <summary>Aggiunge l'evento se la chiave è nuova. Restituisce l'id, o null se c'era già.</summary>
    public long? AddEvent(string key, DateTimeOffset at, string kind, string severity, string title, string detail, IReadOnlyList<EventStep> steps)
    {
        using var connection = Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT OR IGNORE INTO events (key, at, kind, severity, title, detail, steps) VALUES ($key, $at, $kind, $sev, $title, $detail, $steps);
            SELECT CASE WHEN changes() = 1 THEN last_insert_rowid() END;
            """;
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$at", Iso(at));
        cmd.Parameters.AddWithValue("$kind", kind);
        cmd.Parameters.AddWithValue("$sev", severity);
        cmd.Parameters.AddWithValue("$title", title);
        cmd.Parameters.AddWithValue("$detail", detail);
        cmd.Parameters.AddWithValue("$steps", JsonSerializer.Serialize(steps, json));
        return cmd.ExecuteScalar() is long id ? id : null;
    }

    public void AppendEventStep(long id, EventStep step, string? severity = null)
    {
        var current = Events(500).FirstOrDefault(e => e.Id == id);
        if (current is null) return;
        Execute("UPDATE events SET steps = $steps, severity = COALESCE($sev, severity) WHERE id = $id",
            ("$steps", JsonSerializer.Serialize(current.Steps.Append(step).ToList(), json)), ("$sev", severity), ("$id", id));
    }

    /// <summary>Gli eventi più recenti per primi.</summary>
    public IReadOnlyList<SecurityEvent> Events(int limit, DateTimeOffset? since = null)
    {
        using var connection = Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT id, at, kind, severity, title, detail, steps FROM events WHERE at >= $since ORDER BY at DESC, id DESC LIMIT $limit";
        cmd.Parameters.AddWithValue("$since", Iso(since ?? DateTimeOffset.MinValue.AddYears(1)));
        cmd.Parameters.AddWithValue("$limit", limit);
        using var r = cmd.ExecuteReader();
        var list = new List<SecurityEvent>();
        while (r.Read())
            list.Add(new SecurityEvent(r.GetInt64(0), DateTimeOffset.Parse(r.GetString(1), CultureInfo.InvariantCulture), r.GetString(2), r.GetString(3),
                r.GetString(4), r.GetString(5), JsonSerializer.Deserialize<List<EventStep>>(r.GetString(6), json) ?? []));
        return list;
    }

    // ── stato ──

    public string? Get(string key)
    {
        using var connection = Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT value FROM state WHERE key = $key";
        cmd.Parameters.AddWithValue("$key", key);
        return cmd.ExecuteScalar() as string;
    }

    public void Set(string key, string? value)
    {
        if (value is null) Execute("DELETE FROM state WHERE key = $key", ("$key", key));
        else Execute("INSERT INTO state (key, value) VALUES ($key, $value) ON CONFLICT(key) DO UPDATE SET value = $value", ("$key", key), ("$value", value));
    }

    public T? Get<T>(string key) => Get(key) is { } s ? JsonSerializer.Deserialize<T>(s, json) : default;
    public void Set<T>(string key, T? value) => Set(key, value is null ? null : JsonSerializer.Serialize(value, json));

    /// <summary>Pulizia: campioni della CPU oltre 8 giorni, dati giornalieri ed eventi oltre i mesi di storico.</summary>
    public void Prune(DateTimeOffset now, int historyMonths)
    {
        Execute("DELETE FROM cpu_samples WHERE at < $before", ("$before", Iso(now.AddDays(-8))));
        Execute("DELETE FROM metrics_daily WHERE day < $before", ("$before", Day(DateOnly.FromDateTime(now.UtcDateTime.AddMonths(-historyMonths)))));
        Execute("DELETE FROM events WHERE at < $before", ("$before", Iso(now.AddMonths(-historyMonths))));
    }
}
