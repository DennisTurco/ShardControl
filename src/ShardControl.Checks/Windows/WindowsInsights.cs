using System.Diagnostics.Eventing.Reader;
using System.Management;
using System.Runtime.Versioning;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using ShardControl.Contracts;

namespace ShardControl.Checks.Windows;

/// <summary>
/// Hardware, salute, stabilità e minacce lette da Windows (WMI, registro, registro eventi).
/// Ogni lettura è indipendente: se una non riesce, il campo resta vuoto.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsInsightSource(ILogger<WindowsInsightSource> logger) : IInsightSource
{
    private const string Cimv2 = @"\\.\root\cimv2";
    private const string StorageScope = @"\\.\root\Microsoft\Windows\Storage";
    private const string NetScope = @"\\.\root\StandardCimv2";
    private const string DefenderScope = @"\\.\root\Microsoft\Windows\Defender";
    private const string TpmScope = @"\\.\root\CIMV2\Security\MicrosoftTpm";
    private const string WmiScope = @"\\.\root\WMI";
    private const string WindowsAppId = "55c92734-d682-4d71-983e-d6ec3f16059f";

    public bool IsSampleData => false;

    public Task<HardwareInventory> ReadHardwareAsync(CancellationToken ct) => Task.Run(() =>
    {
        var cs = Try("sistema", () => Wmi.First(Cimv2, "SELECT Manufacturer, Model FROM Win32_ComputerSystem"));
        var bios = Try("BIOS", () => Wmi.First(Cimv2, "SELECT SerialNumber, SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS"));
        var cpu = Try("CPU", () => Wmi.First(Cimv2, "SELECT Name, NumberOfCores FROM Win32_Processor"));
        var modules = Try("RAM", () => Wmi.Query(Cimv2, "SELECT Capacity, Speed, SMBIOSMemoryType FROM Win32_PhysicalMemory")) ?? [];
        var slots = Try("slot RAM", () => Wmi.Query(Cimv2, "SELECT MemoryDevices, Use FROM Win32_PhysicalMemoryArray")
            .Where(a => Wmi.Long(a, "Use") == 3).Sum(a => (int)(Wmi.Long(a, "MemoryDevices") ?? 0)));
        var drive = ReadSystemDrive();
        // nei PC assemblati il produttore spesso non scrive il seriale: resta quello della scheda madre
        var serial = Clean(bios?["SerialNumber"] as string);
        var boardSerial = serial is not null ? null
            : Try("scheda madre", () => Clean(Wmi.First(Cimv2, "SELECT SerialNumber FROM Win32_BaseBoard")?["SerialNumber"] as string));

        long ram = modules.Sum(m => Wmi.Long(m, "Capacity") ?? 0);
        string? ramDescription = null;
        if (modules.Count > 0)
        {
            var type = (Wmi.Long(modules[0], "SMBIOSMemoryType") ?? 0) switch { 24 => "DDR3", 26 => "DDR4", 34 => "DDR5", _ => null };
            var speed = Wmi.Long(modules[0], "Speed");
            var sizes = modules.Select(m => (Wmi.Long(m, "Capacity") ?? 0) >> 30).ToList();
            var layout = sizes.Distinct().Count() == 1 ? $"{modules.Count} × {sizes[0]} GB" : string.Join(" + ", sizes.Select(s => $"{s} GB"));
            ramDescription = string.Join(" · ", new[] { type is null ? null : speed is > 0 ? $"{type}-{speed}" : type, layout }.Where(x => x is not null));
        }

        return new HardwareInventory(
            Manufacturer: Clean(cs?["Manufacturer"] as string),
            Model: Clean(cs?["Model"] as string),
            SerialNumber: serial ?? boardSerial,
            OsDescription: WindowsProbe.OsDescription(),
            WindowsActivated: Try("attivazione", ReadActivation),
            BiosVersion: Clean(bios?["SMBIOSBIOSVersion"] as string),
            BiosDate: bios?["ReleaseDate"] is string rd ? Try("data BIOS", () => (DateOnly?)DateOnly.FromDateTime(ManagementDateTimeConverter.ToDateTime(rd))) : null,
            Cpu: Clean(cpu?["Name"] as string),
            CpuCores: cpu is null ? null : (int?)Wmi.Long(cpu, "NumberOfCores"),
            RamBytes: ram > 0 ? ram : null,
            RamDescription: ramDescription,
            RamSlotsUsed: modules.Count > 0 ? modules.Count : null,
            RamSlotsTotal: slots is > 0 ? slots : null,
            Gpus: Try("GPU", () => Wmi.Query(Cimv2, "SELECT Name FROM Win32_VideoController").Select(g => Clean(g["Name"] as string)).OfType<string>().Distinct().ToList()) ?? [],
            Disks: Try("dischi", ReadDisks) ?? [],
            SystemDriveTotalBytes: drive?.Total,
            SystemDriveFreeBytes: drive is { } d ? d.Total - d.Used : null,
            Network: Try("rete", ReadNetwork) ?? [],
            InstalledPrograms: Try("programmi", CountPrograms),
            Tpm2: Try("TPM", ReadTpm2),
            SecureBoot: Try("Secure Boot", ReadSecureBoot),
            IsSampleData: false,
            SerialFromMotherboard: boardSerial is not null);
    }, ct);

    public Task<LiveHealth> ReadLiveAsync(CancellationToken ct) => Task.Run(() =>
    {
        var cpu = Try("carico CPU", () => Wmi.First(Cimv2, "SELECT PercentProcessorTime FROM Win32_PerfFormattedData_PerfOS_Processor WHERE Name='_Total'"));
        var os = Try("memoria", () => Wmi.First(Cimv2, "SELECT FreePhysicalMemory, TotalVisibleMemorySize FROM Win32_OperatingSystem"));
        int? ramPercent = null;
        long? ramTotal = null;
        if (os is not null && Wmi.Long(os, "TotalVisibleMemorySize") is long total and > 0)
        {
            ramTotal = total * 1024;
            ramPercent = (int)Math.Round(100.0 * (total - (Wmi.Long(os, "FreePhysicalMemory") ?? 0)) / total);
        }
        var diskTemp = Try("temperatura disco", () => PhysicalDisks().Max(d => d.Counters?.TemperatureC));
        // la zona termica ACPI non c'è su molti PC; la temperatura vera della CPU richiede un driver (punto aperto)
        var zone = Try("zona termica", () => Wmi.Query(WmiScope, "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature")
            .Select(z => (Wmi.Long(z, "CurrentTemperature") ?? 0) / 10.0 - 273.15).Where(t => t is > 5 and < 120).DefaultIfEmpty().Max());

        return new LiveHealth(
            At: DateTimeOffset.UtcNow,
            CpuLoadPercent: cpu is null ? null : (int?)Wmi.Long(cpu, "PercentProcessorTime"),
            RamUsedPercent: ramPercent,
            RamTotalBytes: ramTotal,
            CpuTemperatureC: zone is > 0 ? (int)Math.Round(zone) : null,
            GpuTemperatureC: null,
            DiskTemperatureC: diskTemp);
    }, ct);

    public Task<StabilityReport> ReadStabilityAsync(int days, CancellationToken ct) => Task.Run(() =>
    {
        var ms = (long)TimeSpan.FromDays(days).TotalMilliseconds;
        var shutdowns = Try("spegnimenti", () => Events("System", $"*[System[Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41 and TimeCreated[timediff(@SystemTime) <= {ms}]]]")
            .Select(e => new DateTimeOffset(e.TimeCreated!.Value)).ToList()) ?? [];
        var bsod = Try("schermate blu", () => Events("System", $"*[System[Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting'] and EventID=1001 and TimeCreated[timediff(@SystemTime) <= {ms}]]]").Count());
        var crashes = Try("crash", () => Events("Application", $"*[System[Provider[@Name='Application Error'] and EventID=1000 and TimeCreated[timediff(@SystemTime) <= {ms}]]]")
            .Select(e => e.Properties.Count > 0 ? e.Properties[0].Value as string : null).OfType<string>()
            .GroupBy(a => a, StringComparer.OrdinalIgnoreCase).Select(g => new AppCrash(g.Key, g.Count()))
            .OrderByDescending(c => c.Count).Take(5).ToList()) ?? [];
        var boots = Try("avvio", () => Events("Microsoft-Windows-Diagnostics-Performance/Operational", $"*[System[EventID=100 and TimeCreated[timediff(@SystemTime) <= {ms}]]]")
            .Select(BootMilliseconds).OfType<long>().ToList()) ?? [];

        return new StabilityReport(days, bsod, shutdowns, crashes, boots.Count > 0 ? (int)Math.Round(boots.Average() / 1000) : null);
    }, ct);

    public Task<IReadOnlyList<ThreatDetection>> ReadThreatsAsync(CancellationToken ct) => Task.Run<IReadOnlyList<ThreatDetection>>(() =>
    {
        var names = Try("nomi minacce", () => Wmi.Query(DefenderScope, "SELECT ThreatID, ThreatName FROM MSFT_MpThreat")
            .GroupBy(t => Wmi.Long(t, "ThreatID") ?? 0).ToDictionary(g => g.Key, g => g.First()["ThreatName"] as string ?? "Minaccia")) ?? [];
        return Try("minacce", () => Wmi.Query(DefenderScope, "SELECT DetectionID, ThreatID, InitialDetectionTime, ActionSuccess, Resources FROM MSFT_MpThreatDetection")
            .Select(d => new ThreatDetection(
                Id: d["DetectionID"] as string ?? Guid.NewGuid().ToString(),
                DetectedAt: d["InitialDetectionTime"] is string t ? new DateTimeOffset(ManagementDateTimeConverter.ToDateTime(t)) : DateTimeOffset.UtcNow,
                ThreatName: names.GetValueOrDefault(Wmi.Long(d, "ThreatID") ?? 0, "Minaccia"),
                // "file:_C:\Users\…\Fattura.zip" → solo il nome del file
                Resource: (d["Resources"] as string[])?.FirstOrDefault() is { } r ? Path.GetFileName(r[(r.IndexOf('_') + 1)..]) : null,
                ActionSuccess: Wmi.Bool(d, "ActionSuccess")))
            .ToList()) ?? [];
    }, ct);

    public (long Used, long Total)? ReadSystemDrive()
    {
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\");
            return (drive.TotalSize - drive.AvailableFreeSpace, drive.TotalSize);
        }
        catch { return null; }
    }

    private List<DiskInfo> ReadDisks()
    {
        return PhysicalDisks()
            .Select(p =>
            {
                var (d, c) = p;
                var media = (Wmi.Long(d, "MediaType"), Wmi.Long(d, "BusType")) switch
                {
                    (4, 17) => "SSD NVMe", (4, _) => "SSD", (3, _) => "Disco meccanico", (_, 7) => "USB", _ => null,
                };
                return new DiskInfo(
                    Name: Clean(d["FriendlyName"] as string) ?? "Disco",
                    MediaType: media,
                    SizeBytes: Wmi.Long(d, "Size") ?? 0,
                    Health: (Wmi.Long(d, "HealthStatus") ?? 0) switch { 2 => "Unhealthy", 1 => "Warning", _ => "Healthy" },
                    WearPercent: c?.WearPercent,
                    TemperatureC: c?.TemperatureC,
                    PowerOnHours: c?.PowerOnHours);
            })
            .ToList();
    }

    private readonly Lock disksGate = new();
    private (List<(ManagementBaseObject Disk, DiskCounters? Counters)> Value, long At)? disks;

    /// <summary>Dischi fisici con i contatori. Restano in memoria 30 secondi: la pagina Salute chiede la temperatura ogni 3.</summary>
    private List<(ManagementBaseObject Disk, DiskCounters? Counters)> PhysicalDisks()
    {
        lock (disksGate)
        {
            if (disks is { } cached && Environment.TickCount64 - cached.At < 30_000) return cached.Value;
            var value = Wmi.Query(StorageScope, "SELECT * FROM MSFT_PhysicalDisk")
                .Select(d => (d, Try("contatori disco", () => DiskCountersReader.Read((ManagementObject)d,
                    isNvme: Wmi.Long(d, "BusType") == 17, isHardDisk: Wmi.Long(d, "MediaType") == 3))))
                .ToList();
            disks = (value, Environment.TickCount64);
            return value;
        }
    }

    private static List<NetworkAdapterInfo> ReadNetwork() =>
        Wmi.Query(NetScope, "SELECT Name, InterfaceDescription, NdisPhysicalMedium, Speed, MediaConnectState FROM MSFT_NetAdapter WHERE ConnectorPresent = TRUE")
            .Select(a => new NetworkAdapterInfo(
                Name: Clean(a["InterfaceDescription"] as string) ?? a["Name"] as string ?? "Scheda di rete",
                Kind: Wmi.Long(a, "NdisPhysicalMedium") switch { 9 => "wifi", 14 or 0 => "ethernet", _ => "other" },
                SpeedBitsPerSecond: Wmi.Long(a, "Speed") is > 0 and < long.MaxValue and var s ? s : null,
                Connected: Wmi.Long(a, "MediaConnectState") == 1))
            .ToList();

    private static bool? ReadActivation()
    {
        var p = Wmi.First(Cimv2, $"SELECT LicenseStatus FROM SoftwareLicensingProduct WHERE ApplicationID='{WindowsAppId}' AND PartialProductKey IS NOT NULL");
        return p is null ? null : Wmi.Long(p, "LicenseStatus") == 1;
    }

    private static int CountPrograms()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var uninstall = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            if (uninstall is null) continue;
            foreach (var sub in uninstall.GetSubKeyNames())
            {
                using var key = uninstall.OpenSubKey(sub);
                // componenti di sistema e aggiornamenti non sono "programmi" per l'utente
                if (key?.GetValue("DisplayName") is string name && key.GetValue("SystemComponent") is not 1 && key.GetValue("ParentKeyName") is null)
                    names.Add(name);
            }
        }
        return names.Count;
    }

    private static bool? ReadTpm2()
    {
        var tpm = Wmi.First(TpmScope, "SELECT SpecVersion, IsEnabled_InitialValue FROM Win32_Tpm");
        return tpm is null ? false : Wmi.Bool(tpm, "IsEnabled_InitialValue") && (tpm["SpecVersion"] as string ?? "").StartsWith("2.");
    }

    private static bool? ReadSecureBoot()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State");
        return key?.GetValue("UEFISecureBootEnabled") is int v ? v == 1 : null;
    }

    private static IEnumerable<EventRecord> Events(string log, string xpath)
    {
        using var reader = new EventLogReader(new EventLogQuery(log, PathType.LogName, xpath));
        for (var e = reader.ReadEvent(); e is not null; e = reader.ReadEvent())
            using (e) yield return e;
    }

    private static long? BootMilliseconds(EventRecord e)
    {
        var xml = XDocument.Parse(e.ToXml());
        var value = xml.Descendants().FirstOrDefault(x => x.Name.LocalName == "Data" && (string?)x.Attribute("Name") == "BootTime")?.Value;
        return long.TryParse(value, out var v) && v > 0 ? v : null;
    }

    private static string? Clean(string? s) =>
        string.IsNullOrWhiteSpace(s) || Placeholders.Contains(s.Trim()) ? null : s.Trim();

    /// <summary>Testi che i produttori lasciano nel BIOS quando non compilano il campo.</summary>
    private static readonly HashSet<string> Placeholders = new(StringComparer.OrdinalIgnoreCase)
    {
        "To Be Filled By O.E.M.", "Default string", "System Product Name", "System Serial Number", "System manufacturer", "Not Specified", "None", "N/A", "0",
    };

    private T? Try<T>(string what, Func<T> read)
    {
        try { return read(); }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Lettura non riuscita: {What}", what);
            return default;
        }
    }
}

/// <summary>Isolamento di rete con comandi fissi: solo schede fisiche, e si riattivano solo quelle disattivate qui.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsNetworkIsolation(ILogger<WindowsNetworkIsolation> logger) : INetworkIsolation
{
    public async Task<IReadOnlyList<string>> IsolateAsync(CancellationToken ct)
    {
        const string command = "$a = @(Get-NetAdapter -Physical | Where-Object { $_.Status -ne 'Disabled' }); $a | Disable-NetAdapter -Confirm:$false; $a | ForEach-Object { $_.Name }";
        var (exit, output, error) = await PowerShellRunner.RunAsync(command, TimeSpan.FromMinutes(1), ct);
        if (exit != 0) logger.LogWarning("Isolamento della rete non riuscito: {Error}", error);
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public async Task<bool> RestoreAsync(IReadOnlyList<string> adapters, CancellationToken ct)
    {
        // i nomi vengono da Get-NetAdapter (salvati dal servizio): si quotano comunque
        var names = adapters.Count > 0
            ? string.Join(",", adapters.Select(a => "'" + a.Replace("'", "''") + "'"))
            : null;
        var command = names is null
            ? "Get-NetAdapter -Physical | Enable-NetAdapter -Confirm:$false"
            : $"Enable-NetAdapter -Name @({names}) -Confirm:$false";
        var (exit, _, error) = await PowerShellRunner.RunAsync(command, TimeSpan.FromMinutes(1), ct);
        if (exit != 0) logger.LogWarning("Ripristino della rete non riuscito: {Error}", error);
        return exit == 0;
    }
}
