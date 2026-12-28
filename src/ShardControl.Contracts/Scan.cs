namespace ShardControl.Contracts;

/// <summary>Tipo di scansione di Microsoft Defender.</summary>
public enum ScanType
{
    /// <summary>Cartelle e processi più a rischio, pochi minuti.</summary>
    Quick,
    /// <summary>Tutti i file del PC.</summary>
    Full,
    /// <summary>Rapida più i controlli che l'antivirus non fa: avvio automatico e firme, porte, SMBv1, Desktop remoto.</summary>
    Deep,
}

/// <summary>Richiesta di avvio di una scansione.</summary>
public sealed record ScanRequest(ScanType Type);

/// <summary>Stato della scansione in corso o dell'ultima eseguita.</summary>
/// <param name="Running">Vero se la scansione è in corso.</param>
/// <param name="Type">Tipo dell'ultima scansione.</param>
/// <param name="StartedAt">Inizio.</param>
/// <param name="FinishedAt">Fine, se terminata.</param>
/// <param name="ThreatsFound">Minacce trovate nell'ultima scansione terminata.</param>
/// <param name="Message">Esito o errore in parole semplici.</param>
/// <param name="DeepChecks">Esito dei controlli in più, solo per la scansione approfondita.</param>
public sealed record ScanState(
    bool Running,
    ScanType? Type = null,
    DateTimeOffset? StartedAt = null,
    DateTimeOffset? FinishedAt = null,
    int? ThreatsFound = null,
    string? Message = null,
    IReadOnlyList<CheckResult>? DeepChecks = null)
{
    /// <summary>Nessuna scansione eseguita da quando il servizio è partito.</summary>
    public static ScanState Idle { get; } = new(false);
}
