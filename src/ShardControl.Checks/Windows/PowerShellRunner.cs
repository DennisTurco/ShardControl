using System.Diagnostics;
using System.Runtime.Versioning;

namespace ShardControl.Checks.Windows;

/// <summary>
/// Esegue comandi PowerShell fissi, definiti nel codice. Non accetta mai comandi che arrivano da fuori:
/// le correzioni possibili sono solo quelle elencate in <see cref="WindowsFixService"/>.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class PowerShellRunner
{
    public static async Task<(int ExitCode, string Output, string Error)> RunAsync(string command, TimeSpan timeout, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", command })
            psi.ArgumentList.Add(arg);

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("PowerShell non avviato");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);

        var output = process.StandardOutput.ReadToEndAsync(cts.Token);
        var error = process.StandardError.ReadToEndAsync(cts.Token);
        try
        {
            await process.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { /* già terminato */ }
            throw;
        }
        return (process.ExitCode, (await output).Trim(), (await error).Trim());
    }
}
