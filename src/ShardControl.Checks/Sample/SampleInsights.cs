using ShardControl.Contracts;

namespace ShardControl.Checks.Sample;

/// <summary>Hardware, salute e minacce di prova per lo sviluppo fuori da Windows.</summary>
public sealed class SampleInsightSource(SampleMachine machine, TimeProvider time) : IInsightSource
{
    private readonly Lock gate = new();
    private double cpu = 18, ram = 52, cpuTemp = 47, diskTemp = 36;

    public bool IsSampleData => true;

    public Task<HardwareInventory> ReadHardwareAsync(CancellationToken ct)
    {
        var disk = machine.Snapshot.Disk;
        return Task.FromResult(new HardwareInventory(
            Manufacturer: "Lenovo", Model: "ThinkCentre M70q Gen 2", SerialNumber: "MJ0F4K2Q",
            OsDescription: machine.Snapshot.OsDescription, WindowsActivated: true,
            BiosVersion: "M3AKT4BA", BiosDate: new DateOnly(2023, 8, 14),
            Cpu: "Intel Core i5-11400T", CpuCores: 6,
            RamBytes: 16L << 30, RamDescription: "DDR4-3200 · 2 × 8 GB", RamSlotsUsed: 2, RamSlotsTotal: 2,
            Gpus: ["Intel UHD Graphics 730"],
            Disks: [new DiskInfo("Samsung PM991a 512 GB", "SSD NVMe", 512_110_190_592, "Healthy", 23, (int)diskTemp, 9412)],
            SystemDriveTotalBytes: disk?.TotalBytes, SystemDriveFreeBytes: disk?.FreeBytes,
            Network: [new NetworkAdapterInfo("Intel Ethernet I219-V", "ethernet", 1_000_000_000, true), new NetworkAdapterInfo("Intel Wi-Fi 6 AX201", "wifi", null, false)],
            InstalledPrograms: 64, Tpm2: true, SecureBoot: true, IsSampleData: true));
    }

    public Task<LiveHealth> ReadLiveAsync(CancellationToken ct)
    {
        lock (gate)
        {
            // valori che si muovono un po' a ogni lettura, come su un PC vero
            cpu = Math.Clamp(cpu + Random.Shared.Next(-9, 10), 3, 95);
            ram = Math.Clamp(ram + Random.Shared.Next(-2, 3), 35, 85);
            cpuTemp = Math.Clamp(40 + cpu * 0.35 + Random.Shared.Next(-2, 3), 38, 90);
            diskTemp = Math.Clamp(diskTemp + Random.Shared.Next(-1, 2), 32, 48);
            return Task.FromResult(new LiveHealth(time.GetUtcNow(), (int)cpu, (int)ram, 16L << 30, (int)cpuTemp, null, (int)diskTemp));
        }
    }

    public Task<StabilityReport> ReadStabilityAsync(int days, CancellationToken ct) =>
        Task.FromResult(new StabilityReport(days, 0, [time.GetUtcNow().AddDays(-9).AddHours(-3)], [new AppCrash("OUTLOOK.EXE", 3), new AppCrash("AcroRd32.exe", 1)], 28));

    public Task<IReadOnlyList<ThreatDetection>> ReadThreatsAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        return Task.FromResult<IReadOnlyList<ThreatDetection>>(
        [
            new ThreatDetection("sample-1", now.AddDays(-50).Date.AddHours(9).AddMinutes(12), "Trojan:Win32/Wacatac.B!ml", "Fattura_novembre.zip", true),
            new ThreatDetection("sample-2", now.AddDays(-36).Date.AddHours(16).AddMinutes(44), "PUA:Win32/Presenoker", "convertitore-pdf-setup.exe", true),
        ]);
    }

    public (long Used, long Total)? ReadSystemDrive() =>
        machine.Snapshot.Disk is { } d ? (d.TotalBytes - d.FreeBytes, d.TotalBytes) : null;
}

/// <summary>Isolamento finto: nella prova la rete non si tocca.</summary>
public sealed class SampleNetworkIsolation : INetworkIsolation
{
    public async Task<IReadOnlyList<string>> IsolateAsync(CancellationToken ct)
    {
        await Task.Delay(600, ct);
        return ["Ethernet (prova)", "Wi-Fi (prova)"];
    }

    public async Task<bool> RestoreAsync(IReadOnlyList<string> adapters, CancellationToken ct)
    {
        await Task.Delay(600, ct);
        return true;
    }
}
