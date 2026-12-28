using System.Buffers.Binary;
using System.ComponentModel;
using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace ShardControl.Checks.Windows;

/// <summary>Usura, temperatura e ore di accensione di un disco. Null = il disco non lo comunica.</summary>
internal sealed record DiskCounters(int? WearPercent, int? TemperatureC, long? PowerOnHours);

/// <summary>
/// Legge i contatori dei dischi: gli NVMe direttamente dal loro registro di salute, gli altri dai contatori di
/// affidabilità di Windows. Questi ultimi richiedono i diritti di amministratore e si ottengono solo a partire
/// dal singolo disco: interrogando la classe da sola Windows non restituisce niente.
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class DiskCountersReader
{
    private const uint IoctlStorageQueryProperty = 0x2D1400;
    private const int HeaderSize = 8;            // PropertyId, QueryType (o Version, Size nella risposta)
    private const int ProtocolDataSize = 40;     // STORAGE_PROTOCOL_SPECIFIC_DATA
    internal const int HealthLogSize = 512;

    public static DiskCounters? Read(ManagementObject disk, bool isNvme, bool isHardDisk)
    {
        if (isNvme && int.TryParse(disk["DeviceId"] as string, out var number))
        {
            try { return ReadNvme(number); }
            catch (Win32Exception) { /* driver che non lo supporta: si prova con i contatori di Windows */ }
        }

        using var related = disk.GetRelated("MSFT_StorageReliabilityCounter");
        var c = related.Cast<ManagementBaseObject>().FirstOrDefault();
        if (c is null) return null;
        return new DiskCounters(
            // l'usura ha senso solo per gli SSD: i dischi meccanici riportano sempre 0
            isHardDisk ? null : (int?)Wmi.Long(c, "Wear"),
            Wmi.Long(c, "Temperature") is > 0 and < 120 and var t ? (int)t : null,
            Wmi.Long(c, "PowerOnHours"));
    }

    private static DiskCounters ReadNvme(int number)
    {
        // accesso 0: basta per chiedere le proprietà, non permette di leggere né scrivere i dati
        using var handle = CreateFile($@"\\.\PhysicalDrive{number}", 0, 3, 0, 3, 0, 0);
        if (handle.IsInvalid) throw new Win32Exception();

        var buffer = new byte[HeaderSize + ProtocolDataSize + HealthLogSize];
        void Put(int offset, int value) => BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(offset), value);
        Put(0, 50);                                  // StorageDeviceProtocolSpecificProperty
        Put(HeaderSize, 3);                          // ProtocolTypeNvme
        Put(HeaderSize + 4, 2);                      // NVMeDataTypeLogPage
        Put(HeaderSize + 8, 2);                      // registro 2: SMART / salute
        Put(HeaderSize + 16, ProtocolDataSize);      // ProtocolDataOffset
        Put(HeaderSize + 20, HealthLogSize);         // ProtocolDataLength
        if (!DeviceIoControl(handle, IoctlStorageQueryProperty, buffer, buffer.Length, buffer, buffer.Length, out _, 0))
            throw new Win32Exception();

        var offset = HeaderSize + BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(HeaderSize + 16));
        if (offset < 0 || offset > buffer.Length - HealthLogSize) throw new Win32Exception("Risposta del disco non valida");
        return ParseNvmeHealth(buffer.AsSpan(offset, HealthLogSize));
    }

    /// <summary>Registro di salute NVMe: temperatura in kelvin (byte 1-2), usura (5), ore di accensione (128).</summary>
    internal static DiskCounters ParseNvmeHealth(ReadOnlySpan<byte> log)
    {
        var celsius = BinaryPrimitives.ReadUInt16LittleEndian(log[1..]) - 273;
        var hours = BinaryPrimitives.ReadUInt64LittleEndian(log[128..]);
        return new DiskCounters(
            Math.Min((int)log[5], 100), // lo standard permette valori oltre 100 a vita utile superata
            celsius is > 0 and < 120 ? celsius : null,
            hours <= long.MaxValue ? (long)hours : null);
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint creation, uint flags, nint template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, int inputSize, [Out] byte[] output, int outputSize, out int returned, nint overlapped);
}
