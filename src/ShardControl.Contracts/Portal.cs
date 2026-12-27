namespace ShardControl.Contracts;

// Area cliente: le stesse API del portale clienti di GestioPro (ruolo Customer, token JWT dell'utente).
// GestioPro serializza gli enum come numeri: qui restano int, come nel suo frontend.
// Contratto completo e endpoint da aggiungere: docs/gestiopro-api.md, sezione "Area cliente".

/// <summary>POST /api/v1/auth/login. Username o email.</summary>
public sealed record PortalLoginRequest(string Username, string Password);

/// <summary>Risposta al login: token JWT (Authorization: Bearer) e utente.</summary>
public sealed record PortalLoginResponse(string Token, PortalUser User);

/// <summary>UserResponseDTO di GestioPro. UserRole: 1 Admin, 2 Operator, 3 Customer.</summary>
public sealed record PortalUser(
    Guid Id,
    int UserRole,
    string Username,
    string Email,
    string Name,
    string Surname,
    bool IsDisabled,
    bool EmailNotificationsEnabled,
    DateTimeOffset? CreatedDate = null);

/// <summary>GET /api/v1/portal/dashboard.</summary>
public sealed record PortalDashboard(
    string Name,
    string Surname,
    string? CompanyName,
    string Email,
    string Phone,
    PortalContract? Contract,
    IReadOnlyList<PortalProduct> SuggestedProducts,
    IReadOnlyList<PortalTicket> OpenedTickets,
    PortalInterventionInProgress? InterventionInProgress);

/// <summary>Contratto di assistenza con la scadenza più lontana. Status: "Attivo", "In scadenza", "Scaduto".</summary>
public sealed record PortalContract(string Title, string Number, DateOnly EndDate, string Status);

/// <summary>Prodotto o servizio consigliato. ItemType: 1 prodotto, 2 servizio.</summary>
public sealed record PortalProduct(int Id, string Name, string? Description, int ItemType);

/// <summary>
/// Ticket. TicketStatus: 1 Da fare, 2 In corso, 3 Completato, 4 Annullato.
/// TicketUrgency e CreationDate arrivano solo dallo storico (endpoint da aggiungere).
/// </summary>
public sealed record PortalTicket(int Id, string Summary, int TicketStatus, int? TicketUrgency = null, DateTimeOffset? CreationDate = null);

/// <summary>Assistenza in corso: intervento senza data di fine.</summary>
public sealed record PortalInterventionInProgress(int Id, DateTimeOffset StartDate, string OperatorFullName);

/// <summary>POST /api/v1/portal/tickets. Summary = categoria (max 50), Description max 1000, TicketUrgency 1-4.</summary>
public sealed record PortalTicketRequest(string Summary, string Description, int TicketUrgency);

/// <summary>PUT /api/v1/users/{id}: profilo e notifiche per email.</summary>
public sealed record PortalProfileUpdate(string Username, string Email, string Name, string Surname, bool EmailNotificationsEnabled);

/// <summary>PUT /api/v1/users/{id}/change-password.</summary>
public sealed record PortalPasswordChange(string OldPassword, string NewPassword);

/// <summary>Storico assistenze (endpoint da aggiungere: GET /api/v1/portal/interventions).</summary>
public sealed record PortalIntervention(int Id, DateTimeOffset StartDate, DateTimeOffset? EndDate, int? TicketId, string? Description);

/// <summary>Servizio attivo del cliente (endpoint da aggiungere: GET /api/v1/portal/services).</summary>
public sealed record PortalActiveService(string Name, string Detail);

/// <summary>Stato dell'area cliente per l'interfaccia: configurata o no, utente collegato o no.</summary>
public sealed record AreaStatus(bool Configured, PortalUser? User);
