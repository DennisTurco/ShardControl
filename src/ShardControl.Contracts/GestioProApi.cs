namespace ShardControl.Contracts;

// Contratto con le API di GestioPro (endpoint da aggiungere a GestioPro: vedi docs/gestiopro-api.md).
// L'app non accede mai al database: tutto passa da queste chiamate HTTPS.

/// <summary>POST /api/v1/shard-control/devices/activate</summary>
public sealed record DeviceActivationRequest(string Code, string Hostname, string OsDescription, string AppVersion);

/// <summary>Risposta all'attivazione: il token del PC si usa per tutte le chiamate successive.</summary>
public sealed record DeviceActivationResponse(
    string DeviceId,
    string Token,
    string CustomerName,
    Tier Tier,
    PlanSource PlanSource,
    DateTimeOffset? PlanUntil);

/// <summary>
/// Risposta al segnale periodico: il livello può cambiare (es. contratto scaduto).
/// La garanzia la inserisce Shard a mano in GestioPro: null se non si conosce. WarrantyProvider: null = produttore, "Shard" = PC assemblato da Shard.
/// </summary>
public sealed record HeartbeatResponse(
    Tier Tier,
    PlanSource PlanSource,
    DateTimeOffset? PlanUntil,
    string? CustomerName,
    DateOnly? WarrantyUntil = null,
    string? WarrantyProvider = null);

/// <summary>POST /api/v1/shard-control/devices/emergency: Shard riceve una notifica (e un'email) prima che il PC si scolleghi.</summary>
public sealed record EmergencyReportRequest(int? LastScore, string? Note);

/// <summary>GET /api/v1/shard-control/devices/stats (Pro e VIP): quello che il PC non può sapere da solo. Una parte è null quando non c'è niente di vero da mostrare.</summary>
public sealed record ShardStats(AssistanceStats? Assistance, ScoreComparison? Comparison);

/// <summary>Assistenza coperta dal contratto negli ultimi 12 mesi, per tutto il cliente. HourlyRate è null se Shard non ha impostato la tariffa.</summary>
public sealed record AssistanceStats(int Interventions, int Minutes, decimal? HourlyRate);

/// <summary>Confronto anonimo con i PC degli altri clienti: solo la media e quanti sono.</summary>
public sealed record ScoreComparison(int DeviceScore, int AverageScore, int BetterThanPercent, int Devices);

/// <summary>POST /api/v1/shard-control/devices/heartbeat</summary>
public sealed record HeartbeatRequest(string AppVersion, int? LastScore);
