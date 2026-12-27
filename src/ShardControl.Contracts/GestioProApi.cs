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

/// <summary>Risposta al segnale periodico: il livello può cambiare (es. contratto scaduto).</summary>
public sealed record HeartbeatResponse(Tier Tier, PlanSource PlanSource, DateTimeOffset? PlanUntil, string? CustomerName);

/// <summary>POST /api/v1/shard-control/devices/emergency: Shard riceve una notifica (e un'email) prima che il PC si scolleghi.</summary>
public sealed record EmergencyReportRequest(int? LastScore, string? Note);

/// <summary>POST /api/v1/shard-control/devices/heartbeat</summary>
public sealed record HeartbeatRequest(string AppVersion, int? LastScore);
