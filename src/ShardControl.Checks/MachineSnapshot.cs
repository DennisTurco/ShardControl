namespace ShardControl.Checks;

// Dati grezzi letti dal PC. Un valore null significa "non è stato possibile leggerlo":
// il controllo corrispondente risulta "non disponibile" invece di dare un falso allarme.

/// <summary>Stato di Microsoft Defender (WMI MSFT_MpComputerStatus, MSFT_MpPreference, MSFT_MpThreat).</summary>
/// <param name="ServiceEnabled">Il servizio antimalware è attivo.</param>
/// <param name="RealTimeProtection">Protezione in tempo reale attiva.</param>
/// <param name="SignatureAgeDays">Età delle firme in giorni.</param>
/// <param name="FullScanAgeDays">Giorni dall'ultima scansione completa (null se mai fatta).</param>
/// <param name="ActiveThreats">Minacce ancora attive.</param>
/// <param name="ControlledFolderAccess">Accesso controllato alle cartelle attivo (null se non leggibile).</param>
public sealed record DefenderStatus(
    bool ServiceEnabled,
    bool RealTimeProtection,
    int SignatureAgeDays,
    int? FullScanAgeDays,
    int ActiveThreats,
    bool? ControlledFolderAccess);

/// <summary>Stato di un profilo del firewall di Windows.</summary>
public sealed record FirewallProfile(string Name, bool Enabled);

/// <summary>Salute e spazio del disco di sistema.</summary>
/// <param name="Health">"Healthy", "Warning", "Unhealthy" o null se non leggibile.</param>
/// <param name="FreeBytes">Spazio libero sul disco di sistema.</param>
/// <param name="TotalBytes">Capacità del disco di sistema.</param>
public sealed record DiskStatus(string? Health, long FreeBytes, long TotalBytes)
{
    public double FreePercent => TotalBytes > 0 ? FreeBytes * 100.0 / TotalBytes : 0;
}

/// <summary>Aggiornamenti di Windows. Le firme dell'antivirus non contano: hanno il loro controllo.</summary>
/// <param name="Pending">Da scaricare o installare.</param>
/// <param name="AwaitingRestart">Installati, si completano solo riavviando il PC.</param>
/// <param name="Optional">Facoltativi: Windows li propone ma non li installa da solo.</param>
public sealed record UpdateStatus(int Pending, int AwaitingRestart = 0, int Optional = 0);

/// <summary>Esito dell'ultimo backup di Backup Manager.</summary>
public sealed record BackupStatus(DateTimeOffset? LastSuccess, bool LastRunFailed, int FailedDays);

/// <summary>Tutto quello che serve al check-up, letto in una volta sola.</summary>
public sealed record MachineSnapshot(
    string MachineName,
    string OsDescription,
    int OsBuild,
    DefenderStatus? Defender,
    IReadOnlyList<string> ThirdPartyAntivirus,
    IReadOnlyList<FirewallProfile>? Firewall,
    UpdateStatus? Updates,
    DiskStatus? Disk,
    bool? UacEnabled,
    bool? Smb1Enabled,
    BackupStatus? Backup);
