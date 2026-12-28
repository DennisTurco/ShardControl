using Microsoft.Data.Sqlite;
using ShardControl.Checks;
using ShardControl.Contracts;

namespace ShardControl.Tests;

public class BackupRuleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Day = TimeSpan.FromDays(1);

    private static BackupJob Healthy => new("Documenti", true, Now - 90 * Day, Now - Day / 2, Now + Day / 2, Day);
    /// <summary>Tentato e non riuscito: Backup Manager riprova entro un'ora.</summary>
    private static BackupJob Failing(int days) => Healthy with { LastSuccess = Now - (days + 1) * Day, Next = Now.AddMinutes(40) };

    private static CheckResult Check(params BackupJob[] jobs) => CheckEvaluator.BackupCheck(new BackupStatus(jobs, Now));

    [Fact]
    public void Missing_or_unreadable_backup_manager_never_costs_points()
    {
        Assert.Equal(CheckStatus.Unavailable, CheckEvaluator.BackupCheck(null).Status);
        var unreadable = CheckEvaluator.BackupCheck(new BackupStatus(null, Now));
        Assert.Equal(CheckStatus.Unavailable, unreadable.Status);
        Assert.Contains("non leggibili", unreadable.Detail);
    }

    [Fact]
    public void Regular_backups_are_ok() => Assert.Equal(CheckStatus.Ok, Check(Healthy).Status);

    [Theory]
    [InlineData(1, CheckStatus.Ok)]
    [InlineData(2, CheckStatus.Critical)]
    public void Failing_backup_is_critical_from_the_second_day(int days, CheckStatus expected) =>
        Assert.Equal(expected, Check(Failing(days)).Status);

    [Fact]
    public void Failing_backup_stays_critical_while_the_retry_is_due() =>
        Assert.Equal(CheckStatus.Critical, Check(Failing(5) with { Next = Now.AddMinutes(-3) }).Status);

    [Fact]
    public void One_failing_backup_is_not_hidden_by_the_healthy_ones()
    {
        var result = Check(Healthy, Failing(10) with { Name = "Foto" }, Healthy with { Automatic = false });
        Assert.Equal(CheckStatus.Critical, result.Status);
        Assert.StartsWith("Backup non riuscito: Foto (ultima copia 17/12/2026).", result.Detail);
        Assert.DoesNotContain("Documenti", result.Detail);
        Assert.Equal(10, result.Penalty);
    }

    [Fact]
    public void Never_succeeded_backup_is_critical()
    {
        var result = Check(Healthy with { Created = Now - 5 * Day, LastSuccess = null, Next = Now.AddMinutes(40), Interval = 30 * Day });
        Assert.Equal(CheckStatus.Critical, result.Status);
        Assert.Contains("Documenti (mai eseguito)", result.Detail);
    }

    [Fact]
    public void Long_lists_of_failing_backups_are_shortened() =>
        Assert.Contains(" e altri 2.", Check(Failing(3), Failing(4), Failing(5), Failing(6), Failing(7)).Detail);

    [Fact]
    public void Old_backup_just_made_automatic_is_not_a_failure() =>
        Assert.Equal(CheckStatus.Ok, Check(Healthy with { LastSuccess = Now - 60 * Day, Next = Now + 7 * Day, Interval = 7 * Day }).Status);

    [Fact]
    public void New_backup_waiting_for_its_first_run_is_info() =>
        Assert.Equal(CheckStatus.Info, Check(Healthy with { Created = Now - 5 * Day, LastSuccess = null, Next = Now + 2 * Day, Interval = 7 * Day }).Status);

    [Fact]
    public void Closed_backup_manager_is_a_warning_but_not_right_after_boot()
    {
        var status = new BackupStatus([Healthy with { Next = Now - 14 * Day }], Now);
        Assert.Equal(CheckStatus.Warning, CheckEvaluator.BackupCheck(status).Status);
        Assert.Equal(CheckStatus.Info, CheckEvaluator.BackupCheck(status with { JustStarted = true }).Status);
    }

    [Fact]
    public void Running_backup_is_not_late() =>
        Assert.Equal(CheckStatus.Ok, Check(Healthy with { Next = Now - 14 * Day, Running = true }).Status);

    [Fact]
    public void Expired_subscription_is_a_warning() =>
        Assert.Contains("abbonamento", CheckEvaluator.BackupCheck(new BackupStatus([Healthy], Now, Paused: true)).Detail);

    [Fact]
    public void Manual_backups_are_only_information()
    {
        Assert.Equal(CheckStatus.Info, Check(Healthy with { Automatic = false, Next = null }).Status);
        Assert.Equal(CheckStatus.Info, Check().Status);
    }
}

public sealed class BackupManagerReaderTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("shardcontrol-test-");
    private string DatabasePath => Path.Combine(_folder.FullName, "BackupManager.db");

    public void Dispose() => _folder.Delete(recursive: true);

    private static long Ms(double daysFromNow) => Now.AddDays(daysFromNow).ToUnixTimeMilliseconds();

    /// <summary>Stesse tabelle di Backup Manager, con le sole colonne lette.</summary>
    private SqliteConnection Create(bool softDelete = true)
    {
        var db = new SqliteConnection($"Data Source={DatabasePath};Pooling=False");
        db.Open();
        Run(db, $"""
            PRAGMA journal_mode = WAL;
            CREATE TABLE Configurations (Code TEXT PRIMARY KEY, Value TEXT);
            CREATE TABLE BackupConfigurations (BackupId INTEGER PRIMARY KEY, BackupName TEXT, CreationDate INTEGER, LastBackupDate INTEGER,
                Automatic INTEGER, NextBackupDate INTEGER, TimeIntervalBackup TEXT{(softDelete ? ", DeletedAt INTEGER" : "")});
            CREATE TABLE BackupRequests (BackupConfigurationId INTEGER, StartedDate INTEGER, CompletionDate INTEGER, Status INTEGER);
            CREATE TABLE Subscriptions (StartDate INTEGER, EndDate INTEGER);
            INSERT INTO Configurations VALUES ('SubscriptionNedded', 'False');
            INSERT INTO BackupConfigurations (BackupId, BackupName, CreationDate, LastBackupDate, Automatic, NextBackupDate, TimeIntervalBackup)
                VALUES (1, 'Documenti', {Ms(-90)}, {Ms(-3)}, 1, {Ms(4)}, '7.0:30'), (2, 'Foto', {Ms(-90)}, 0, 0, 0, NULL);
            """);
        return db;
    }

    private static void Run(SqliteConnection db, string sql)
    {
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    [Fact]
    public void Reads_jobs_while_backup_manager_has_the_database_open()
    {
        // connessione aperta: i dati sono ancora nel file -wal
        using var db = Create();
        var (jobs, paused) = BackupManagerReader.Read(DatabasePath, Now);

        Assert.False(paused);
        Assert.Equal(new BackupJob("Documenti", true, Now.AddDays(-90), Now.AddDays(-3), Now.AddDays(4), new TimeSpan(7, 0, 30, 0)), jobs[0]);
        Assert.Equal(new BackupJob("Foto", false, Now.AddDays(-90), null, null, null), jobs[1]);
    }

    [Fact]
    public void Uses_finished_and_running_requests_and_ignores_failed_ones()
    {
        using var db = Create();
        Run(db, $"""
            INSERT INTO BackupRequests VALUES (1, {Ms(-2)}, {Ms(-2)}, 3), (1, {Ms(-1)}, {Ms(-1)}, 4), (1, {Ms(-0.1)}, NULL, 1), (2, {Ms(-9)}, NULL, 1);
            """);
        var jobs = BackupManagerReader.Read(DatabasePath, Now).Jobs;
        Assert.Equal(Now.AddDays(-2), jobs[0].LastSuccess);
        Assert.True(jobs[0].Running);
        Assert.False(jobs[1].Running); // rimasto a metà nove giorni fa
    }

    [Fact]
    public void Skips_deleted_jobs_and_supports_the_older_schema()
    {
        using (var db = Create())
        {
            Run(db, $"UPDATE BackupConfigurations SET DeletedAt = {Ms(-1)} WHERE BackupId = 2");
            Assert.Single(BackupManagerReader.Read(DatabasePath, Now).Jobs);
        }
        File.Delete(DatabasePath);
        using var old = Create(softDelete: false);
        Assert.Equal(2, BackupManagerReader.Read(DatabasePath, Now).Jobs.Count);
    }

    [Fact]
    public void Expired_subscription_pauses_backups()
    {
        using var db = Create();
        Run(db, $"UPDATE Configurations SET Value = 'True'; INSERT INTO Subscriptions VALUES ({Ms(-60)}, {Ms(-30)})");
        Assert.True(BackupManagerReader.Read(DatabasePath, Now).Paused);
        Run(db, $"INSERT INTO Subscriptions VALUES ({Ms(-30)}, {Ms(30)})");
        Assert.False(BackupManagerReader.Read(DatabasePath, Now).Paused);
    }

    [Fact]
    public void Leaves_nothing_next_to_the_original()
    {
        Create().Dispose();
        BackupManagerReader.Read(DatabasePath, Now);
        Assert.Equal([DatabasePath], Directory.GetFiles(_folder.FullName));
    }

    [Fact]
    public void Broken_file_throws_instead_of_looking_empty()
    {
        File.WriteAllText(DatabasePath, "non è un database, solo testo abbastanza lungo da superare l'intestazione di SQLite che è di cento byte");
        Assert.Throws<SqliteException>(() => BackupManagerReader.Read(DatabasePath, Now));
    }
}
