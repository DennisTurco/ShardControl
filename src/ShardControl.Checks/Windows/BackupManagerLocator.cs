using System.Runtime.Versioning;
using System.Security;
using Microsoft.Win32;

namespace ShardControl.Checks.Windows;

/// <summary>
/// Trova i database di Backup Manager. Il programma si installa per utente, mentre il servizio gira come
/// sistema: si guardano quindi tutti i profili del PC.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class BackupManagerLocator
{
    private const string ProfileList = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList";
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\BackupManager_is1";

    public static IReadOnlyList<string> FindDatabases()
    {
        using var profiles = Registry.LocalMachine.OpenSubKey(ProfileList);
        if (profiles is null) return [];

        var found = new List<string>();
        foreach (var sid in profiles.GetSubKeyNames())
        {
            using var profile = profiles.OpenSubKey(sid);
            if (profile?.GetValue("ProfileImagePath") is not string folder) continue;
            var database = Path.Combine(folder, BackupManagerReader.DatabaseInProfile);
            if (File.Exists(database) && IsInstalled(sid)) found.Add(database);
        }
        return found;
    }

    /// <summary>La disinstallazione lascia il database: senza questo controllo i suoi backup risulterebbero fermi per sempre.</summary>
    private static bool IsInstalled(string sid)
    {
        using var machine = Registry.LocalMachine.OpenSubKey(UninstallKey);
        if (machine is not null) return true;
        try
        {
            using var user = Registry.Users.OpenSubKey(sid);
            // registro non caricato (utente non collegato): non si può sapere, vale la presenza del database
            if (user is null) return true;
            using var app = user.OpenSubKey(UninstallKey);
            return app is not null;
        }
        catch (SecurityException)
        {
            return true;
        }
    }
}
