namespace ShardControl.Contracts;

/// <summary>Livello di Shard Control.</summary>
public enum Tier
{
    /// <summary>Gratuita, per tutti, lavora solo in locale.</summary>
    Base,
    /// <summary>Abbonamento a Shard Control oppure incluso nel contratto di assistenza.</summary>
    Pro,
    /// <summary>Quota fissa con priorità e servizi extra (da valutare).</summary>
    Vip,
}

/// <summary>Da dove arriva il livello Pro o VIP. Lo decide GestioPro.</summary>
public enum PlanSource
{
    /// <summary>Nessun piano: versione Base.</summary>
    None,
    /// <summary>Incluso nel contratto di assistenza attivo.</summary>
    AssistanceContract,
    /// <summary>Abbonamento a Shard Control.</summary>
    Subscription,
}

/// <summary>Stato dell'app mostrato dall'interfaccia.</summary>
/// <param name="Tier">Livello attuale.</param>
/// <param name="PlanSource">Origine del piano.</param>
/// <param name="CustomerName">Cliente Shard collegato, se il PC è attivato.</param>
/// <param name="PlanUntil">Scadenza del piano.</param>
/// <param name="LastCheckup">Ultimo check-up, se esiste.</param>
/// <param name="Scan">Stato della scansione.</param>
/// <param name="CloudConfigured">Vero se è configurato l'indirizzo delle API di GestioPro.</param>
/// <param name="LastSync">Ultimo invio riuscito a Shard.</param>
/// <param name="AppVersion">Versione del servizio.</param>
/// <param name="Isolated">Vero se il PC è isolato dalla rete con il pulsante di emergenza.</param>
public sealed record AppStatus(
    Tier Tier,
    PlanSource PlanSource,
    string? CustomerName,
    DateTimeOffset? PlanUntil,
    CheckupReport? LastCheckup,
    ScanState Scan,
    bool CloudConfigured,
    DateTimeOffset? LastSync,
    string AppVersion,
    bool Isolated = false);

/// <summary>Richiesta di attivazione dall'interfaccia: il codice dato da Shard.</summary>
public sealed record ActivationRequest(string Code);
