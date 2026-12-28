using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using ShardControl.Contracts;
using static ShardControl.Checks.CheckCatalog;

namespace ShardControl.Checks.Windows;

/// <summary>Check-up reale su Windows.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsCheckSource(WindowsProbe probe, TimeProvider time) : ICheckSource
{
    public bool IsSampleData => false;

    public async Task<CheckRun> RunAllAsync(CancellationToken ct)
    {
        var snapshot = await probe.CaptureAsync(ct);
        var checks = CheckEvaluator.Evaluate(snapshot, DateOnly.FromDateTime(time.GetLocalNow().DateTime));
        return new CheckRun(snapshot.MachineName, snapshot.OsDescription, checks);
    }
}

/// <summary>
/// Correzioni su Windows. L'elenco è chiuso: ogni id corrisponde a un comando scritto qui,
/// e il servizio rifiuta qualsiasi altra richiesta.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsFixService(IScanService scans, ILogger<WindowsFixService> logger) : IFixService
{
    private static readonly IReadOnlyDictionary<string, (string Command, string Done)> Commands = new Dictionary<string, (string, string)>
    {
        [Fixes.EnableFirewall] = ("Set-NetFirewallProfile -Profile Domain,Public,Private -Enabled True", "Firewall attivato su tutte le reti"),
        [Fixes.UpdateSignatures] = ("Update-MpSignature", "Firme antivirus aggiornate"),
        [Fixes.EnableRansomwareShield] = ("Set-MpPreference -EnableControlledFolderAccess Enabled", "Scudo anti-ransomware attivato"),
    };

    public async Task<FixResult> ApplyAsync(string fixId, CancellationToken ct)
    {
        switch (fixId)
        {
            case Fixes.OpenWindowsUpdate:
                return new FixResult(fixId, true, "Apri Windows Update per installare gli aggiornamenti", Fixes.WindowsUpdateUri);
            case Fixes.OpenStorageSettings:
                return new FixResult(fixId, true, "Apri le impostazioni di archiviazione per liberare spazio", Fixes.StorageSettingsUri);
            case Fixes.StartFullScan:
                return scans.TryStart(ScanType.Full)
                    ? new FixResult(fixId, true, "Scansione completa avviata")
                    : new FixResult(fixId, false, "C'è già una scansione in corso");
        }

        if (!Commands.TryGetValue(fixId, out var fix))
            return new FixResult(fixId, false, "Correzione non disponibile");

        try
        {
            var (exit, _, error) = await PowerShellRunner.RunAsync(fix.Command, TimeSpan.FromMinutes(3), ct);
            if (exit == 0) return new FixResult(fixId, true, fix.Done);
            logger.LogWarning("Correzione {Fix} non riuscita: {Error}", fixId, error);
            return new FixResult(fixId, false, "La correzione non è riuscita: riprova o chiedi assistenza");
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Correzione {Fix} non riuscita", fixId);
            return new FixResult(fixId, false, "La correzione non è riuscita: riprova o chiedi assistenza");
        }
    }
}

/// <summary>Scansioni di Microsoft Defender con Start-MpScan.</summary>
[SupportedOSPlatform("windows")]
public sealed class DefenderScanService(TimeProvider time, ILogger<DefenderScanService> logger) : IScanService
{
    private readonly Lock gate = new();
    private ScanState current = ScanState.Idle;

    public ScanState Current { get { lock (gate) return current; } }

    public bool TryStart(ScanType type)
    {
        lock (gate)
        {
            if (current.Running) return false;
            current = new ScanState(true, type, time.GetUtcNow());
        }
        _ = Task.Run(() => RunAsync(type));
        return true;
    }

    private async Task RunAsync(ScanType type)
    {
        var scanType = type == ScanType.Full ? "FullScan" : "QuickScan";
        // conta le minacce rilevate dall'inizio della scansione
        var command = $"$s = Get-Date; Start-MpScan -ScanType {scanType}; @(Get-MpThreatDetection | Where-Object {{ $_.InitialDetectionTime -ge $s }}).Count";
        ScanState final;
        try
        {
            var timeout = type == ScanType.Full ? TimeSpan.FromHours(6) : TimeSpan.FromMinutes(45);
            var (exit, output, error) = await PowerShellRunner.RunAsync(command, timeout, CancellationToken.None);
            var threats = int.TryParse(output.Split('\n').LastOrDefault()?.Trim(), out var n) ? n : 0;
            final = exit == 0
                ? Current with { Running = false, FinishedAt = time.GetUtcNow(), ThreatsFound = threats,
                    Message = threats == 0 ? "Nessuna minaccia trovata" : $"{threats} minacce trovate e messe in quarantena da Microsoft Defender" }
                : Current with { Running = false, FinishedAt = time.GetUtcNow(), Message = "La scansione non è riuscita" };
            if (exit != 0) logger.LogWarning("Scansione non riuscita: {Error}", error);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Scansione non riuscita");
            final = Current with { Running = false, FinishedAt = time.GetUtcNow(), Message = "La scansione non è riuscita" };
        }
        if (type == ScanType.Deep)
        {
            // anche se Defender non parte (es. antivirus di terze parti) questi controlli servono lo stesso
            IReadOnlyList<CheckResult> deep;
            try { deep = DeepScanEvaluator.Evaluate(await WindowsDeepScan.CaptureAsync(CancellationToken.None)); }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Controlli approfonditi non riusciti");
                deep = [DeepScanEvaluator.Unavailable];
            }
            final = final with { DeepChecks = deep, FinishedAt = time.GetUtcNow() };
        }
        lock (gate) current = final;
    }
}
