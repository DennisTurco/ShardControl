using System.Management;
using System.Runtime.Versioning;

namespace ShardControl.Checks.Windows;

/// <summary>Piccolo aiuto per le query WMI.</summary>
[SupportedOSPlatform("windows")]
internal static class Wmi
{
    public static List<ManagementBaseObject> Query(string scope, string wql)
    {
        using var searcher = new ManagementObjectSearcher(new ManagementScope(scope), new ObjectQuery(wql));
        return searcher.Get().Cast<ManagementBaseObject>().ToList();
    }

    public static ManagementBaseObject? First(string scope, string wql) => Query(scope, wql).FirstOrDefault();

    public static bool Bool(ManagementBaseObject o, string property) =>
        o[property] switch
        {
            bool b => b,
            // alcuni provider (es. firewall) usano 1 = vero
            ushort u => u == 1,
            uint u => u == 1,
            byte b => b == 1,
            _ => false,
        };

    public static long? Long(ManagementBaseObject o, string property) =>
        o[property] is null ? null : Convert.ToInt64(o[property]);
}
