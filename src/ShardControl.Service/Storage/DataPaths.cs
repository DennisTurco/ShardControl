using Microsoft.Extensions.Options;

namespace ShardControl.Service.Storage;

/// <summary>Percorsi dei file del servizio.</summary>
public sealed class DataPaths
{
    public DataPaths(IOptions<ShardControlOptions> options)
    {
        Root = string.IsNullOrWhiteSpace(options.Value.DataDirectory) ? DefaultRoot() : options.Value.DataDirectory!;
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }
    public string HistoryDatabase => Path.Combine(Root, "history.db");
    public string DeviceState => Path.Combine(Root, "device.json");
    public string PortalSession => Path.Combine(Root, "portal.json");
    public string UiToken => Path.Combine(Root, "ui-token");

    private static string DefaultRoot() => OperatingSystem.IsWindows()
        // il servizio gira come LocalSystem: i dati condivisi stanno in ProgramData
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Shard", "ShardControl")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShardControl");
}
