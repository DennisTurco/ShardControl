using ShardControl.Contracts;
using static ShardControl.Checks.CheckCatalog;

namespace ShardControl.Checks.Sample;

/// <summary>
/// PC finto per lo sviluppo fuori da Windows (es. Ubuntu): stessi controlli e stesse regole,
/// con dati di prova che cambiano quando si applicano le correzioni o si fa una scansione.
/// </summary>
public sealed class SampleMachine
{
    private readonly Lock gate = new();
    private MachineSnapshot snapshot = new(
        MachineName: "PC-RECEPTION (prova)",
        OsDescription: "Windows 11 Pro 25H2 (dati di prova)",
        OsBuild: 26200,
        Defender: new DefenderStatus(true, true, SignatureAgeDays: 0, FullScanAgeDays: 45, ActiveThreats: 0, ControlledFolderAccess: false),
        ThirdPartyAntivirus: [],
        Firewall: [new("Domain", true), new("Private", true), new("Public", false)],
        Updates: new UpdateStatus(Pending: 3),
        Disk: new DiskStatus("Healthy", FreeBytes: 158L << 30, TotalBytes: 476L << 30),
        UacEnabled: true,
        Smb1Enabled: false,
        Backup: new BackupStatus(
            [new("Documenti", Automatic: true, DateTimeOffset.Now.AddMonths(-6), LastSuccess: DateTimeOffset.Now.AddHours(-5),
                Next: DateTimeOffset.Now.AddHours(19), Interval: TimeSpan.FromDays(1))],
            ReadAt: DateTimeOffset.Now));

    public MachineSnapshot Snapshot { get { lock (gate) return snapshot; } }

    public void Update(Func<MachineSnapshot, MachineSnapshot> change)
    {
        lock (gate) snapshot = change(snapshot);
    }
}

public sealed class SampleCheckSource(SampleMachine machine, TimeProvider time) : ICheckSource
{
    public bool IsSampleData => true;

    public async Task<CheckRun> RunAllAsync(CancellationToken ct)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(400), time, ct); // un check-up vero richiede qualche secondo
        var s = machine.Snapshot;
        return new CheckRun(s.MachineName, s.OsDescription, CheckEvaluator.Evaluate(s, DateOnly.FromDateTime(time.GetLocalNow().DateTime)));
    }
}

public sealed class SampleFixService(SampleMachine machine, IScanService scans) : IFixService
{
    public Task<FixResult> ApplyAsync(string fixId, CancellationToken ct)
    {
        FixResult result;
        switch (fixId)
        {
            case Fixes.EnableFirewall:
                machine.Update(s => s with { Firewall = s.Firewall?.Select(p => p with { Enabled = true }).ToList() });
                result = new(fixId, true, "Firewall attivato su tutte le reti");
                break;
            case Fixes.UpdateSignatures:
                machine.Update(s => s with { Defender = s.Defender! with { SignatureAgeDays = 0 } });
                result = new(fixId, true, "Firme antivirus aggiornate");
                break;
            case Fixes.EnableRansomwareShield:
                machine.Update(s => s with { Defender = s.Defender! with { ControlledFolderAccess = true } });
                result = new(fixId, true, "Scudo anti-ransomware attivato");
                break;
            case Fixes.OpenWindowsUpdate:
                // nella prova si finge che l'utente installi gli aggiornamenti
                machine.Update(s => s with { Updates = new UpdateStatus(0) });
                result = new(fixId, true, "Apri Windows Update per installare gli aggiornamenti", Fixes.WindowsUpdateUri);
                break;
            case Fixes.OpenStorageSettings:
                result = new(fixId, true, "Apri le impostazioni di archiviazione per liberare spazio", Fixes.StorageSettingsUri);
                break;
            case Fixes.StartFullScan:
                result = scans.TryStart(ScanType.Full)
                    ? new(fixId, true, "Scansione completa avviata")
                    : new(fixId, false, "C'è già una scansione in corso");
                break;
            default:
                result = new(fixId, false, "Correzione non disponibile");
                break;
        }
        return Task.FromResult(result);
    }
}

public sealed class SampleScanService(SampleMachine machine, TimeProvider time) : IScanService
{
    private readonly Lock gate = new();
    private ScanState current = ScanState.Idle;

    private static readonly DeepSnapshot SampleDeepScan = new(
        new StartupCounts(Autostart: 9, Service: 142, Driver: 38, Task: 61),
        [new StartupItem("autostart", "svchost", "chiave Run", @"C:\Users\Maria\AppData\Roaming\upd\svchost.exe", "NotSigned", SystemName: true)],
        [new ListeningPort(445, "System")], Smb1: false, RemoteDesktop: false, RemoteDesktopNla: true);

    /// <summary>Durata simulata delle scansioni.</summary>
    public TimeSpan QuickDuration { get; init; } = TimeSpan.FromSeconds(15);
    public TimeSpan FullDuration { get; init; } = TimeSpan.FromSeconds(40);

    public ScanState Current { get { lock (gate) return current; } }

    public bool TryStart(ScanType type)
    {
        lock (gate)
        {
            if (current.Running) return false;
            current = new ScanState(true, type, time.GetUtcNow());
        }
        _ = Task.Run(async () =>
        {
            await Task.Delay(type == ScanType.Full ? FullDuration : QuickDuration, time);
            if (type == ScanType.Full)
                machine.Update(s => s with { Defender = s.Defender! with { FullScanAgeDays = 0 } });
            lock (gate)
                current = current with { Running = false, FinishedAt = time.GetUtcNow(), ThreatsFound = 0, Message = "Nessuna minaccia trovata",
                    DeepChecks = type == ScanType.Deep ? DeepScanEvaluator.Evaluate(SampleDeepScan) : null };
        });
        return true;
    }
}
