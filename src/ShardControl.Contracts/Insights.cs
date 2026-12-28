namespace ShardControl.Contracts;

// Hardware, salute, statistiche, eventi ed emergenza: dati letti dal PC, che restano sul PC.

/// <summary>Inventario del PC letto da Windows. Solo la garanzia arriva da GestioPro (la inserisce Shard): null se non si conosce.</summary>
public sealed record HardwareInventory(
    string? Manufacturer,
    string? Model,
    string? SerialNumber,
    string OsDescription,
    bool? WindowsActivated,
    string? BiosVersion,
    DateOnly? BiosDate,
    string? Cpu,
    int? CpuCores,
    long? RamBytes,
    string? RamDescription,
    int? RamSlotsUsed,
    int? RamSlotsTotal,
    IReadOnlyList<string> Gpus,
    IReadOnlyList<DiskInfo> Disks,
    long? SystemDriveTotalBytes,
    long? SystemDriveFreeBytes,
    IReadOnlyList<NetworkAdapterInfo> Network,
    int? InstalledPrograms,
    bool? Tpm2,
    bool? SecureBoot,
    bool IsSampleData,
    bool SerialFromMotherboard = false,
    DateOnly? WarrantyUntil = null,
    string? WarrantyProvider = null);

/// <summary>Disco fisico. Health: "Healthy", "Warning", "Unhealthy" (come Windows).</summary>
public sealed record DiskInfo(string Name, string? MediaType, long SizeBytes, string? Health, int? WearPercent, int? TemperatureC, long? PowerOnHours);

/// <summary>Scheda di rete fisica. Kind: "ethernet", "wifi", "other".</summary>
public sealed record NetworkAdapterInfo(string Name, string Kind, long? SpeedBitsPerSecond, bool Connected);

/// <summary>Carico e temperature in questo momento. Null = non leggibile su questo PC.</summary>
public sealed record LiveHealth(DateTimeOffset At, int? CpuLoadPercent, int? RamUsedPercent, long? RamTotalBytes, int? CpuTemperatureC, int? GpuTemperatureC, int? DiskTemperatureC);

/// <summary>Stabilità di Windows negli ultimi giorni (registro eventi).</summary>
public sealed record StabilityReport(
    int Days,
    int BlueScreens,
    IReadOnlyList<DateTimeOffset> UnexpectedShutdowns,
    IReadOnlyList<AppCrash> AppCrashes,
    int? AverageBootSeconds);

public sealed record AppCrash(string App, int Count);

/// <summary>Carico della CPU in un'ora (per il grafico a 7 giorni).</summary>
public sealed record CpuPoint(DateTimeOffset At, int Average, int Max);

/// <summary>Valore di un mese ("2026-03"); null se il PC non ha dati per quel mese.</summary>
public sealed record MonthValue(string Month, double? Value);

/// <summary>Il PC in numeri: ultimi 12 mesi.</summary>
public sealed record StatsReport(
    int ThreatsBlocked,
    int ScoreChange,
    int Checkups,
    int FixesApplied,
    int Scans,
    int? CurrentScore,
    IReadOnlyList<MonthValue> ScoreByMonth,
    IReadOnlyList<MonthValue> ThreatsByMonth,
    IReadOnlyList<MonthValue> DiskUsedGbByMonth,
    double? DiskTotalGb,
    DateOnly? DiskFullEstimate,
    IReadOnlyList<MonthValue> BootSecondsByMonth,
    IReadOnlyList<MonthValue> EnergyKwhByMonth,
    double? OnHoursPerDay,
    bool IsSampleData);

/// <summary>Passaggio di un evento. Severity: "crit", "warn", "ok", "info". ByShard: passaggio fatto da Shard.</summary>
public sealed record EventStep(DateTimeOffset At, string Severity, string Title, string Detail, bool ByShard = false);

/// <summary>Cosa è successo sul PC e cosa è stato fatto. Kind: "threat", "fix", "scan", "shutdown", "scoreDrop", "emergency".</summary>
public sealed record SecurityEvent(long Id, DateTimeOffset At, string Kind, string Severity, string Title, string Detail, IReadOnlyList<EventStep> Steps);

/// <summary>Minaccia rilevata da Microsoft Defender.</summary>
public sealed record ThreatDetection(string Id, DateTimeOffset DetectedAt, string ThreatName, string? Resource, bool ActionSuccess);

/// <summary>Pulsante di emergenza: PC isolato dalla rete.</summary>
public sealed record EmergencyState(bool Isolated, DateTimeOffset? Since, bool ShardNotified, string? Message);
