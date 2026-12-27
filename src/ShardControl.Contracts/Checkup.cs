namespace ShardControl.Contracts;

/// <summary>Esito di un singolo controllo. I colori dell'interfaccia seguono questi valori.</summary>
public enum CheckStatus
{
    /// <summary>Tutto a posto.</summary>
    Ok,
    /// <summary>Da sistemare presto, non blocca.</summary>
    Warning,
    /// <summary>Serve un'azione ora.</summary>
    Critical,
    /// <summary>Informazione senza punteggio (es. antivirus di terze parti).</summary>
    Info,
    /// <summary>Il controllo non si può fare su questo PC.</summary>
    Unavailable,
}

/// <summary>Chi esegue una correzione: il servizio (con i diritti di sistema) o l'utente (apre una finestra di Windows).</summary>
public enum FixKind
{
    /// <summary>La esegue il servizio Shard Control.</summary>
    Service,
    /// <summary>L'interfaccia apre un indirizzo di Windows (es. ms-settings:windowsupdate).</summary>
    OpenUri,
}

/// <summary>Una correzione proposta per un controllo non superato.</summary>
/// <param name="Id">Identificativo stabile, es. "firewall.enable".</param>
/// <param name="Label">Testo del pulsante, es. "Attiva".</param>
/// <param name="Kind">Chi la esegue.</param>
/// <param name="Uri">Indirizzo da aprire se <paramref name="Kind"/> è <see cref="FixKind.OpenUri"/>.</param>
public sealed record FixOption(string Id, string Label, FixKind Kind, string? Uri = null);

/// <summary>Risultato di un controllo del check-up.</summary>
/// <param name="Id">Identificativo stabile del controllo, es. "firewall".</param>
/// <param name="Title">Titolo per l'utente, es. "Firewall".</param>
/// <param name="Status">Esito.</param>
/// <param name="Detail">Una frase che spiega l'esito, es. "Spento sulla rete pubblica".</param>
/// <param name="Penalty">Punti tolti allo Shard Score (0 se superato).</param>
/// <param name="Fix">Correzione disponibile, se esiste.</param>
public sealed record CheckResult(
    string Id,
    string Title,
    CheckStatus Status,
    string Detail,
    int Penalty = 0,
    FixOption? Fix = null);

/// <summary>Un check-up completo del PC.</summary>
/// <param name="CreatedAt">Quando è stato fatto.</param>
/// <param name="MachineName">Nome del PC.</param>
/// <param name="OsDescription">Versione di Windows.</param>
/// <param name="Score">Shard Score da 0 a 100.</param>
/// <param name="Checks">Esito di ogni controllo.</param>
/// <param name="IsSampleData">Vero se i dati sono di prova (servizio avviato fuori da Windows).</param>
public sealed record CheckupReport(
    DateTimeOffset CreatedAt,
    string MachineName,
    string OsDescription,
    int Score,
    IReadOnlyList<CheckResult> Checks,
    bool IsSampleData);

/// <summary>Un punto dello storico dello Shard Score.</summary>
public sealed record ScorePoint(DateTimeOffset CreatedAt, int Score);

/// <summary>Esito di una correzione.</summary>
public sealed record FixResult(string FixId, bool Success, string Message, string? OpenUri = null);

/// <summary>Esito di "Correggi tutto": punteggio prima e dopo e correzioni eseguite.</summary>
public sealed record FixAllResult(int ScoreBefore, int ScoreAfter, IReadOnlyList<FixResult> Fixes, CheckupReport Report);
