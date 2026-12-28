using System.Buffers.Binary;
using System.Runtime.Versioning;
using ShardControl.Checks.Windows;

namespace ShardControl.Tests;

[SupportedOSPlatform("windows")]
public class DiskCountersTests
{
    private static byte[] Log(ushort kelvin, byte wear, ulong hours)
    {
        var log = new byte[DiskCountersReader.HealthLogSize];
        BinaryPrimitives.WriteUInt16LittleEndian(log.AsSpan(1), kelvin);
        log[5] = wear;
        BinaryPrimitives.WriteUInt64LittleEndian(log.AsSpan(128), hours);
        return log;
    }

    [Fact]
    public void Nvme_health_log_is_decoded() =>
        Assert.Equal(new DiskCounters(7, 31, 1961), DiskCountersReader.ParseNvmeHealth(Log(304, 7, 1961)));

    [Fact]
    public void Missing_temperature_is_null_and_wear_stops_at_100() =>
        Assert.Equal(new DiskCounters(100, null, 0), DiskCountersReader.ParseNvmeHealth(Log(0, 130, 0)));
}
