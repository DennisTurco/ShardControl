using System.Runtime.Versioning;
using System.Text.Json;

namespace ShardControl.Checks.Windows;

/// <summary>Legge i dati della scansione approfondita con uno script fisso, incluso nel programma (DeepScan.ps1).</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsDeepScan
{
    // verificare la firma di qualche centinaio di file può richiedere minuti su un disco lento
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(10);

    private static readonly Lazy<string> Script = new(() =>
    {
        using var stream = typeof(WindowsDeepScan).Assembly.GetManifestResourceStream("DeepScan.ps1")
            ?? throw new InvalidOperationException("DeepScan.ps1 non incluso");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    });

    public static async Task<DeepSnapshot> CaptureAsync(CancellationToken ct)
    {
        var (exit, output, error) = await PowerShellRunner.RunAsync(Script.Value, Timeout, ct);
        if (exit != 0 || output.Length == 0) throw new InvalidOperationException($"Scansione approfondita: codice {exit}. {error}");
        return Parse(output);
    }

    internal static DeepSnapshot Parse(string json) =>
        JsonSerializer.Deserialize<DeepSnapshot>(json, JsonSerializerOptions.Web) ?? throw new JsonException("Risposta vuota");
}
