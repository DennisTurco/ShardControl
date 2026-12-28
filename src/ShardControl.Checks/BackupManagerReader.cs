using Microsoft.Data.Sqlite;

namespace ShardControl.Checks;

/// <summary>
/// Legge i backup dal database SQLite di Backup Manager. Non apre mai l'originale: lavora su una copia
/// temporanea, così il servizio non crea file nelle cartelle dell'utente e non blocca Backup Manager.
/// Si usa il database e non le API locali di Backup Manager, che esistono solo mentre il programma è aperto.
/// </summary>
public static class BackupManagerReader
{
    /// <summary>Percorso del database dentro il profilo dell'utente (come <c>DatabasePaths</c> di Backup Manager).</summary>
    public static readonly string DatabaseInProfile = Path.Combine("Documents", "Shard", "data", "BackupManager.db");

    // codici di BackupStatus in Backup Manager
    private const int InProgress = 1;
    private const int Finished = 3;

    private const int MaxAttempts = 3;

    /// <summary>Un backup "in corso" da più tempo è rimasto a metà (PC spento durante la copia).</summary>
    private static readonly TimeSpan MaxRunTime = TimeSpan.FromDays(1);

    /// <summary>Backup configurati e pausa per abbonamento scaduto. Lancia un'eccezione se il database non è leggibile.</summary>
    public static (IReadOnlyList<BackupJob> Jobs, bool Paused) Read(string databasePath, DateTimeOffset now)
    {
        for (var attempt = 1; ; attempt++)
        {
            var folder = Directory.CreateTempSubdirectory("shardcontrol-");
            try
            {
                var copy = Path.Combine(folder.FullName, "backup.db");
                CopyDatabase(databasePath, copy);
                return ReadCopy(copy, now);
            }
            catch (Exception ex) when (attempt < MaxAttempts && ex is SqliteException or IOException and not FileNotFoundException)
            {
                // Backup Manager stava scrivendo: si riprova con una copia nuova
                Thread.Sleep(200);
            }
            finally
            {
                try { folder.Delete(recursive: true); }
                catch (IOException) { /* resta nella cartella temporanea: non ferma il check-up */ }
            }
        }
    }

    private static void CopyDatabase(string source, string destination)
    {
        var before = Stamp(source);
        CopyShared(source, destination);
        // le ultime scritture possono essere ancora nel file -wal
        if (File.Exists(source + "-wal")) CopyShared(source + "-wal", destination + "-wal");
        if (Stamp(source) != before) throw new IOException("Database di Backup Manager modificato durante la copia");
    }

    private static (long, DateTime, long, DateTime) Stamp(string path)
    {
        var db = new FileInfo(path);
        var wal = new FileInfo(path + "-wal");
        return (db.Length, db.LastWriteTimeUtc, wal.Exists ? wal.Length : 0, wal.Exists ? wal.LastWriteTimeUtc : default);
    }

    private static void CopyShared(string source, string destination)
    {
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write);
        input.CopyTo(output);
    }

    private static (IReadOnlyList<BackupJob>, bool) ReadCopy(string path, DateTimeOffset now)
    {
        var connectionString = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWrite, Pooling = false };
        using var db = new SqliteConnection(connectionString.ToString());
        db.Open();
        // il file arriva dalla cartella di un utente: niente funzioni con effetti dentro viste o trigger
        using (var pragma = Command(db, "PRAGMA trusted_schema = OFF")) pragma.ExecuteNonQuery();
        return (ReadJobs(db, now), IsPaused(db, now));
    }

    private static List<BackupJob> ReadJobs(SqliteConnection db, DateTimeOffset now)
    {
        // DeletedAt esiste dalla versione 5 dello schema
        var filter = Exists(db, "SELECT 1 FROM pragma_table_info('BackupConfigurations') WHERE name = 'DeletedAt'")
            ? "WHERE c.DeletedAt IS NULL"
            : "";
        using var command = Command(db, $"""
            SELECT c.BackupName, c.Automatic, c.CreationDate, c.LastBackupDate, c.NextBackupDate, c.TimeIntervalBackup,
                   (SELECT MAX(r.CompletionDate) FROM BackupRequests r WHERE r.BackupConfigurationId = c.BackupId AND r.Status = {Finished}),
                   (SELECT MAX(r.StartedDate) FROM BackupRequests r WHERE r.BackupConfigurationId = c.BackupId AND r.Status = {InProgress})
            FROM BackupConfigurations c {filter}
            """);
        using var reader = command.ExecuteReader();
        var jobs = new List<BackupJob>();
        while (reader.Read())
        {
            var lastDate = Date(reader, 3);
            var lastFinished = Date(reader, 6);
            jobs.Add(new BackupJob(
                Name: reader.GetString(0),
                Automatic: reader.GetInt64(1) == 1,
                Created: Date(reader, 2) ?? now,
                LastSuccess: lastDate is null || lastFinished > lastDate ? lastFinished : lastDate,
                Next: Date(reader, 4),
                Interval: reader.IsDBNull(5) ? null : ParseInterval(reader.GetString(5)),
                Running: Date(reader, 7) is { } started && now - started < MaxRunTime));
        }
        return jobs;
    }

    /// <summary>Con l'abbonamento richiesto e scaduto Backup Manager non esegue i backup automatici e non lo registra.</summary>
    private static bool IsPaused(SqliteConnection db, DateTimeOffset now)
    {
        if (!Exists(db, "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'Subscriptions'")) return false;
        // "SubscriptionNedded" è scritto così in Backup Manager
        return Exists(db, "SELECT 1 FROM Configurations WHERE Code = 'SubscriptionNedded' AND lower(Value) = 'true'")
            && !Exists(db, $"SELECT 1 FROM Subscriptions WHERE {now.ToUnixTimeMilliseconds()} BETWEEN StartDate AND EndDate");
    }

    private static SqliteCommand Command(SqliteConnection db, string sql)
    {
        var command = db.CreateCommand();
        command.CommandText = sql;
        return command;
    }

    private static bool Exists(SqliteConnection db, string sql)
    {
        using var command = Command(db, sql);
        return command.ExecuteScalar() is not null;
    }

    /// <summary>Date in millisecondi dal 1970; 0 vuol dire "nessuna data".</summary>
    private static DateTimeOffset? Date(SqliteDataReader reader, int column) =>
        !reader.IsDBNull(column) && reader.GetInt64(column) is > 0 and var ms ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : null;

    /// <summary>Formato di Backup Manager: "giorni.ore:minuti", per esempio "7.0:0".</summary>
    internal static TimeSpan? ParseInterval(string text)
    {
        var parts = text.Split('.', ':');
        return parts.Length == 3 && int.TryParse(parts[0], out var days) && int.TryParse(parts[1], out var hours) && int.TryParse(parts[2], out var minutes)
            ? new TimeSpan(days, hours, minutes, 0)
            : null;
    }
}
