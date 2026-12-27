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
