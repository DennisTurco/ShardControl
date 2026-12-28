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

/// <summary>Un backup configurato in Backup Manager.</summary>
/// <param name="Name">Nome dato dall'utente. Compare nel check-up, quindi sui PC collegati arriva anche a Shard.</param>
/// <param name="Automatic">Eseguito da solo a intervalli; gli altri partono solo a mano.</param>
/// <param name="Created">Quando è stato configurato.</param>
/// <param name="LastSuccess">Ultimo backup riuscito (null se mai).</param>
/// <param name="Next">Prossima esecuzione prevista. Dopo un tentativo non riuscito è al massimo un'ora più avanti.</param>
/// <param name="Interval">Ogni quanto va eseguito.</param>
/// <param name="Running">In corso adesso.</param>
public sealed record BackupJob(
    string Name,
    bool Automatic,
    DateTimeOffset Created,
    DateTimeOffset? LastSuccess,
    DateTimeOffset? Next,
    TimeSpan? Interval,
    bool Running = false);

/// <summary>Backup di Backup Manager su questo PC.</summary>
/// <param name="Jobs">Backup configurati (null se il database c'è ma non è leggibile).</param>
/// <param name="ReadAt">Momento della lettura.</param>
/// <param name="Paused">Backup automatici in pausa: abbonamento di Backup Manager scaduto.</param>
/// <param name="JustStarted">PC acceso da poco: Backup Manager può non aver ancora recuperato i backup arretrati.</param>
public sealed record BackupStatus(IReadOnlyList<BackupJob>? Jobs, DateTimeOffset ReadAt, bool Paused = false, bool JustStarted = false);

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
