namespace ShardControl.Contracts;

/// <summary>Tipo di scansione di Microsoft Defender.</summary>
public enum ScanType
{
    /// <summary>Cartelle e processi più a rischio, pochi minuti.</summary>
    Quick,
    /// <summary>Tutti i file del PC.</summary>
    Full,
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
public sealed record ScanState(
    bool Running,
    ScanType? Type = null,
    DateTimeOffset? StartedAt = null,
    DateTimeOffset? FinishedAt = null,
    int? ThreatsFound = null,
    string? Message = null)
{
    /// <summary>Nessuna scansione eseguita da quando il servizio è partito.</summary>
    public static ScanState Idle { get; } = new(false);
}
