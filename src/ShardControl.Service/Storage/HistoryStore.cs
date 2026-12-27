using System.Text.Json;
using Microsoft.Data.Sqlite;
using ShardControl.Contracts;

namespace ShardControl.Service.Storage;

/// <summary>Storico dei check-up sul PC (SQLite). Resta anche se il PC torna alla versione Base.</summary>
public sealed class HistoryStore
{
    private readonly string connectionString;
    private readonly JsonSerializerOptions json;

    public HistoryStore(DataPaths paths, JsonSerializerOptions json)
    {
        this.json = json;
        connectionString = new SqliteConnectionStringBuilder { DataSource = paths.HistoryDatabase, Pooling = false }.ToString();
        using var connection = Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS checkups (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                created_at TEXT NOT NULL,
                score INTEGER NOT NULL,
                report TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_checkups_created_at ON checkups(created_at);
            """;
        cmd.ExecuteNonQuery();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        return connection;
    }

    public void Add(CheckupReport report)
    {
        using var connection = Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "INSERT INTO checkups (created_at, score, report) VALUES ($at, $score, $report)";
        cmd.Parameters.AddWithValue("$at", report.CreatedAt.UtcDateTime.ToString("O"));
        cmd.Parameters.AddWithValue("$score", report.Score);
        cmd.Parameters.AddWithValue("$report", JsonSerializer.Serialize(report, json));
        cmd.ExecuteNonQuery();
    }

    public CheckupReport? Latest()
    {
        using var connection = Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT report FROM checkups ORDER BY created_at DESC, id DESC LIMIT 1";
        return cmd.ExecuteScalar() is string s ? JsonSerializer.Deserialize<CheckupReport>(s, json) : null;
    }

    /// <summary>Punteggi dal più vecchio al più recente.</summary>
    public IReadOnlyList<ScorePoint> Scores(DateTimeOffset since)
    {
        using var connection = Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT created_at, score FROM checkups WHERE created_at >= $since ORDER BY created_at";
        cmd.Parameters.AddWithValue("$since", since.UtcDateTime.ToString("O"));
        using var reader = cmd.ExecuteReader();
        var points = new List<ScorePoint>();
        while (reader.Read())
            points.Add(new ScorePoint(DateTimeOffset.Parse(reader.GetString(0)), reader.GetInt32(1)));
        return points;
    }

    /// <summary>Cancella i check-up più vecchi della data indicata.</summary>
    public int Prune(DateTimeOffset olderThan)
    {
        using var connection = Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM checkups WHERE created_at < $before";
        cmd.Parameters.AddWithValue("$before", olderThan.UtcDateTime.ToString("O"));
        return cmd.ExecuteNonQuery();
    }
}
