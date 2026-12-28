using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace ShardControl.Checks.Windows;

/// <summary>
/// Legge lo stato del PC con le interfacce ufficiali di Windows (WMI, registro, Windows Update Agent).
/// Ogni lettura è indipendente: se una fallisce, il resto del check-up continua.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsProbe(ILogger<WindowsProbe> logger)
{
    private const string DefenderScope = @"\\.\root\Microsoft\Windows\Defender";
    private const string SecurityCenterScope = @"\\.\root\SecurityCenter2";
    private const string FirewallScope = @"\\.\root\StandardCimv2";
    private const string StorageScope = @"\\.\root\Microsoft\Windows\Storage";
    private const string SmbScope = @"\\.\root\Microsoft\Windows\SMB";

    /// <summary>Tempo massimo per cercare gli aggiornamenti: la ricerca può essere lenta.</summary>
    private static readonly TimeSpan UpdateSearchTimeout = TimeSpan.FromSeconds(90);

    public async Task<MachineSnapshot> CaptureAsync(CancellationToken ct)
    {
        var updates = await TryAsync("aggiornamenti", () => ReadUpdatesAsync(ct))
            ?? await TryAsync("aggiornamenti (Windows Update Agent)", () => ReadUpdatesFromAgentAsync(ct));
        return new MachineSnapshot(
            MachineName: Environment.MachineName,
            OsDescription: OsDescription(),
            OsBuild: Environment.OSVersion.Version.Build,
            Defender: Try("Defender", ReadDefender),
            ThirdPartyAntivirus: Try("antivirus di terze parti", ReadThirdPartyAntivirus) ?? [],
            Firewall: Try("firewall", ReadFirewall),
            Updates: updates,
            Disk: Try("disco", ReadDisk),
            UacEnabled: Try<bool?>("UAC", ReadUac),
            Smb1Enabled: Try<bool?>("SMBv1", ReadSmb1),
            Backup: Try("Backup Manager", ReadBackup));
    }

    private T? Try<T>(string what, Func<T> read)
    {
        try { return read(); }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Lettura non riuscita: {What}", what);
            return default;
        }
    }

    private async Task<T?> TryAsync<T>(string what, Func<Task<T>> read)
    {
        try { return await read(); }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Lettura non riuscita: {What}", what);
            return default;
        }
    }

    internal static string OsDescription()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        var build = Environment.OSVersion.Version.Build;
        // ProductName dice ancora "Windows 10" anche su Windows 11: si corregge con il numero di build
        var product = (key?.GetValue("ProductName") as string ?? "Windows").Replace("Windows 10", build >= 22000 ? "Windows 11" : "Windows 10");
        var display = key?.GetValue("DisplayVersion") as string;
        return display is null ? product : $"{product} {display}";
    }

    private static DefenderStatus? ReadDefender()
    {
        var status = Wmi.First(DefenderScope, "SELECT AMServiceEnabled, RealTimeProtectionEnabled, AntivirusSignatureAge, FullScanAge FROM MSFT_MpComputerStatus");
        if (status is null) return null;

        var fullScanAge = Wmi.Long(status, "FullScanAge");
        // 4294967295 (uint.MaxValue) significa "mai eseguita"
        int? fullScanDays = fullScanAge is null || fullScanAge >= uint.MaxValue ? null : (int)fullScanAge;

        var activeThreats = Wmi.Query(DefenderScope, "SELECT IsActive FROM MSFT_MpThreat").Count(t => Wmi.Bool(t, "IsActive"));

        bool? cfa = null;
        var pref = Wmi.First(DefenderScope, "SELECT EnableControlledFolderAccess FROM MSFT_MpPreference");
        if (pref is not null)
            cfa = Wmi.Long(pref, "EnableControlledFolderAccess") == 1; // 0 spento, 1 attivo, 2 solo controllo

        return new DefenderStatus(
            ServiceEnabled: Wmi.Bool(status, "AMServiceEnabled"),
            RealTimeProtection: Wmi.Bool(status, "RealTimeProtectionEnabled"),
            SignatureAgeDays: (int)(Wmi.Long(status, "AntivirusSignatureAge") ?? 0),
            FullScanAgeDays: fullScanDays,
            ActiveThreats: activeThreats,
            ControlledFolderAccess: cfa);
    }

    private static IReadOnlyList<string> ReadThirdPartyAntivirus()
    {
        // SecurityCenter2 esiste solo sulle versioni client di Windows
        return Wmi.Query(SecurityCenterScope, "SELECT displayName, productState FROM AntiVirusProduct")
            .Select(p => (Name: p["displayName"] as string ?? "", State: Wmi.Long(p, "productState") ?? 0))
            .Where(p => !p.Name.Contains("Defender", StringComparison.OrdinalIgnoreCase))
            // bit 12-15 = stato: 1 attivo
            .Where(p => ((p.State >> 12) & 0xF) == 1)
            .Select(p => p.Name)
            .Distinct()
            .ToList();
    }

    private static IReadOnlyList<FirewallProfile> ReadFirewall() =>
        Wmi.Query(FirewallScope, "SELECT Name, Enabled FROM MSFT_NetFirewallProfile")
            .Select(p => new FirewallProfile(p["Name"] as string ?? "?", Wmi.Bool(p, "Enabled")))
            .ToList();

    /// <summary>
    /// Stesso stato della pagina Windows Update (WindowsUpdateManager, solo Windows recenti). Serve perché
    /// Windows Update Agent può non segnalare i riavvii in sospeso, per esempio dopo i driver.
    /// Passa da PowerShell: il progetto compila anche fuori da Windows e non può usare direttamente WinRT.
    /// </summary>
    private const string UpdatesCommand = """
        $ErrorActionPreference = 'Stop'
        $type = [Windows.Management.Update.WindowsUpdateManager, Windows.Management.Update, ContentType = WindowsRuntime]
        $manager = [Activator]::CreateInstance($type, @('ShardControl'))
        $pending = 0; $restart = 0; $optional = 0
        foreach ($u in $manager.GetApplicableUpdates()) {
            $reason = [string]$u.AttentionRequiredInfo.Reason
            if ($reason -like '*Reboot*') { $restart++ }
            elseif ($u.IsMinorImpact) { }
            elseif ($reason -eq 'SeekerUpdate') { $optional++ }
            else { $pending++ }
        }
        "$pending;$restart;$optional"
        """;

    private static async Task<UpdateStatus?> ReadUpdatesAsync(CancellationToken ct)
    {
        var (exit, output, error) = await PowerShellRunner.RunAsync(UpdatesCommand, UpdateSearchTimeout, ct);
        if (exit != 0) throw new InvalidOperationException(error);
        return ParseUpdates(output);
    }

    internal static UpdateStatus ParseUpdates(string output)
    {
        var n = output.Split(';').Select(int.Parse).ToArray();
        return n.Length == 3 ? new UpdateStatus(n[0], n[1], n[2]) : throw new FormatException(output);
    }

    private static Task<UpdateStatus?> ReadUpdatesFromAgentAsync(CancellationToken ct)
    {
        // Windows Update Agent via COM: va eseguito su un thread dedicato e con un tempo massimo
        var search = Task.Run<UpdateStatus?>(() =>
        {
            var sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session");
            if (sessionType is null) return null;
            dynamic session = Activator.CreateInstance(sessionType)!;
            try
            {
                dynamic searcher = session.CreateUpdateSearcher();
                searcher.Online = false; // usa la cache locale: più veloce, niente traffico
                dynamic result = searcher.Search("IsInstalled=0 and IsHidden=0 and Type='Software'");
                var systemInfoType = Type.GetTypeFromProgID("Microsoft.Update.SystemInfo");
                dynamic? systemInfo = systemInfoType is null ? null : Activator.CreateInstance(systemInfoType);
                var restart = systemInfo is not null && (bool)systemInfo.RebootRequired;
                return new UpdateStatus((int)result.Updates.Count, AwaitingRestart: restart ? 1 : 0);
            }
            finally
            {
                Marshal.FinalReleaseComObject(session);
            }
        }, ct);
        return search.WaitAsync(UpdateSearchTimeout, ct);
    }

    private static DiskStatus ReadDisk()
    {
        var root = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
        var drive = new DriveInfo(root);

        string? health = null;
        try
        {
            // HealthStatus: 0 sano, 1 attenzione, 2 non sano. Si prende il caso peggiore tra i dischi.
            var worst = Wmi.Query(StorageScope, "SELECT HealthStatus FROM MSFT_PhysicalDisk")
                .Select(d => Wmi.Long(d, "HealthStatus") ?? 0)
                .Where(h => h is 0 or 1 or 2)
                .DefaultIfEmpty(0)
                .Max();
            health = worst switch { 2 => "Unhealthy", 1 => "Warning", _ => "Healthy" };
        }
        catch
        {
            // salute non leggibile: si valuta solo lo spazio
        }

        return new DiskStatus(health, drive.AvailableFreeSpace, drive.TotalSize);
    }

    private BackupStatus? ReadBackup()
    {
        var databases = BackupManagerLocator.FindDatabases();
        if (databases.Count == 0) return null;

        var now = DateTimeOffset.Now;
        var read = databases
            .Select(path => Try<(IReadOnlyList<BackupJob> Jobs, bool Paused)?>("database di Backup Manager", () => BackupManagerReader.Read(path, now)))
            .OfType<(IReadOnlyList<BackupJob> Jobs, bool Paused)>()
            .ToList();
        return new BackupStatus(
            Jobs: read.Count == 0 ? null : read.SelectMany(r => r.Jobs).ToList(),
            ReadAt: now,
            Paused: read.Any(r => r.Paused && r.Jobs.Any(j => j.Automatic)),
            JustStarted: Environment.TickCount64 < TimeSpan.FromHours(1).TotalMilliseconds);
    }

    private static bool? ReadUac()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System");
        return key?.GetValue("EnableLUA") is int v ? v != 0 : true;
    }

    private static bool? ReadSmb1()
    {
        // questa classe non ha istanze: una query torna sempre vuota, la configurazione la dà solo il metodo
        using var type = new ManagementClass(SmbScope, "MSFT_SmbServerConfiguration", null);
        using var result = type.InvokeMethod("GetConfiguration", null, null);
        return result?["Output"] is ManagementBaseObject cfg ? Wmi.Bool(cfg, "EnableSMB1Protocol") : null;
    }
}
