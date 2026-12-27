using ShardControl.Checks;
using ShardControl.Contracts;
using ShardControl.Service.Storage;

namespace ShardControl.Service.Core;

/// <summary>Esegue i check-up, calcola lo Shard Score, salva lo storico e applica le correzioni.</summary>
public sealed class CheckupService(
    ICheckSource checks,
    IFixService fixes,
    HistoryStore history,
    TimeProvider time,
    ILogger<CheckupService> logger)
{
    private readonly SemaphoreSlim running = new(1, 1);
    private CheckupReport? latest;

    /// <summary>Avvisato dopo ogni check-up (per l'invio a Shard).</summary>
    public event Func<CheckupReport, Task>? Completed;

    /// <summary>Avvisato dopo correzioni riuscite: punteggio prima, dopo, correzioni (per gli eventi).</summary>
    public event Action<int, int, IReadOnlyList<FixResult>>? Fixed;

    public CheckupReport? Latest => latest ??= history.Latest();

    public async Task<CheckupReport> RunAsync(CancellationToken ct)
    {
        await running.WaitAsync(ct);
        try
        {
            var run = await checks.RunAllAsync(ct);
            var report = new CheckupReport(
                CreatedAt: time.GetUtcNow(),
                MachineName: run.MachineName,
                OsDescription: run.OsDescription,
                Score: ScoreCalculator.Compute(run.Checks),
                Checks: run.Checks,
                IsSampleData: checks.IsSampleData);
            history.Add(report);
            latest = report;
            logger.LogInformation("Check-up completato: Shard Score {Score}", report.Score);
            if (Completed is { } handler)
                _ = Task.Run(() => handler(report), CancellationToken.None);
            return report;
        }
        finally
        {
            running.Release();
        }
    }

    public async Task<FixResult> FixAsync(string fixId, CancellationToken ct)
    {
        var known = Latest?.Checks.Any(c => c.Fix?.Id == fixId) == true || IsKnownFix(fixId);
        if (!known) return new FixResult(fixId, false, "Correzione non disponibile");
        var before = Latest?.Score;
        var result = await fixes.ApplyAsync(fixId, ct);
        if (result.Success && result.OpenUri is null)
        {
            var after = await RunAsync(ct); // aggiorna subito il punteggio
            Fixed?.Invoke(before ?? after.Score, after.Score, [result]);
        }
        return result;
    }

    /// <summary>
    /// Applica tutte le correzioni che il servizio può fare da solo e rifà il check-up.
    /// Quelle che richiedono l'utente (aprire Windows Update) tornano come indirizzi da aprire.
    /// </summary>
    public async Task<FixAllResult> FixAllAsync(CancellationToken ct)
    {
        var before = await RunAsync(ct);
        var results = new List<FixResult>();
        var toFix = before.Checks
            .Where(c => c.Status is CheckStatus.Warning or CheckStatus.Critical && c.Fix is not null)
            .DistinctBy(c => c.Fix!.Id);
        foreach (var check in toFix)
        {
            var fix = check.Fix!;
            results.Add(fix.Kind == FixKind.Service
                ? await fixes.ApplyAsync(fix.Id, ct)
                : new FixResult(fix.Id, true, $"{check.Title}: da completare nella finestra di Windows", fix.Uri));
        }
        var after = await RunAsync(ct);
        Fixed?.Invoke(before.Score, after.Score, results);
        return new FixAllResult(before.Score, after.Score, results, after);
    }

    private static bool IsKnownFix(string fixId) => fixId is
        CheckCatalog.Fixes.EnableFirewall or CheckCatalog.Fixes.UpdateSignatures or CheckCatalog.Fixes.EnableRansomwareShield or
        CheckCatalog.Fixes.StartFullScan or CheckCatalog.Fixes.OpenWindowsUpdate or CheckCatalog.Fixes.OpenStorageSettings;
}
