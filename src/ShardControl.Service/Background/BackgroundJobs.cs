using Microsoft.Extensions.Options;
using ShardControl.Service.Cloud;
using ShardControl.Service.Core;
using ShardControl.Service.Storage;

namespace ShardControl.Service.Background;

/// <summary>Check-up automatico: poco dopo l'avvio e poi ogni N ore. Pulisce lo storico vecchio.</summary>
public sealed class CheckupScheduler(
    CheckupService checkups,
    DeviceService device,
    HistoryStore history,
    IOptions<ShardControlOptions> options,
    TimeProvider time,
    ILogger<CheckupScheduler> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        checkups.Completed += report => device.UploadAsync(report, CancellationToken.None);

        await Task.Delay(TimeSpan.FromSeconds(5), time, stoppingToken);
        using var timer = new PeriodicTimer(TimeSpan.FromHours(options.Value.CheckupIntervalHours), time);
        do
        {
            try
            {
                await checkups.RunAsync(stoppingToken);
                history.Prune(time.GetUtcNow().AddMonths(-options.Value.HistoryMonths));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Check-up automatico non riuscito");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

/// <summary>Segnale periodico a Shard per i PC attivati: aggiorna il livello (es. contratto scaduto → Base).</summary>
public sealed class HeartbeatScheduler(
    DeviceService device,
    CheckupService checkups,
    IOptions<ShardControlOptions> options,
    TimeProvider time,
    ILogger<HeartbeatScheduler> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(options.Value.HeartbeatIntervalMinutes), time);
        do
        {
            if (device.IsConfigured && device.Current is not null)
            {
                try
                {
                    await device.HeartbeatAsync(checkups.Latest?.Score, stoppingToken);
                }
                catch (GestioProUnavailableException ex)
                {
                    logger.LogInformation("Segnale a Shard non inviato: {Reason}", ex.Message);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Segnale a Shard non riuscito");
                }
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

/// <summary>
/// Raccolta per statistiche, salute ed eventi: ogni minuto controlla le scansioni finite, ogni 15 minuti
/// salva carico, disco, ore di accensione, minacce e spegnimenti improvvisi.
/// </summary>
public sealed class InsightsCollector(
    InsightsService insights,
    CheckupService checkups,
    TimeProvider time,
    ILogger<InsightsCollector> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        checkups.Completed += report => { insights.RecordCheckup(report); return Task.CompletedTask; };
        checkups.Fixed += (before, after, fixes) => insights.RecordFixes(before, after, fixes);

        await Task.Delay(TimeSpan.FromSeconds(8), time, stoppingToken);
        try
        {
            if (checkups.Latest is { } latest) insights.SeedSampleHistory(latest.MachineName, latest.OsDescription);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Storico di prova non creato");
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1), time);
        var tick = 0;
        do
        {
            try
            {
                if (tick++ % (int)Interval.TotalMinutes == 0) await insights.CollectAsync(Interval, stoppingToken);
                else insights.RecordScanIfFinished();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Raccolta dei dati del PC non riuscita");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
