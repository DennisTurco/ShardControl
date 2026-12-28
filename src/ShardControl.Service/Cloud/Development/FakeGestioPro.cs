using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ShardControl.Contracts;

namespace ShardControl.Service.Cloud.Development;

/// <summary>
/// GestioPro finto, SOLO per lo sviluppo locale (ambiente Development e opzione FakeGestioPro):
/// risponde in memoria alle stesse chiamate HTTP di GestioPro, così il giro completo
/// (attivazione, segnale, check-up, area cliente) passa dai client veri senza rete.
/// Program.cs non lo registra mai fuori da Development.
/// </summary>
public sealed class FakeGestioPro(JsonSerializerOptions json, TimeProvider time)
{
    public const string BaseUrl = "https://gestiopro.fake.local/";
    public const string Password = "password";

    /// <summary>Codici di attivazione di prova: si possono usare più volte.</summary>
    public static readonly IReadOnlyDictionary<string, (Tier Tier, PlanSource Source)> Codes = new Dictionary<string, (Tier, PlanSource)>
    {
        ["SHRD-TEST-PRO1"] = (Tier.Pro, PlanSource.AssistanceContract),
        ["SHRD-TEST-ABBO"] = (Tier.Pro, PlanSource.Subscription),
        ["SHRD-TEST-VIP1"] = (Tier.Vip, PlanSource.Subscription),
    };

    private const string Customer = "Studio Bianchi (prova)";
    private const string DevicePrefix = "fake-device:";
    private const string UserPrefix = "fake-portal:";

    private sealed class FakeCustomer
    {
        public required PortalUser User;
        public required string Password;
        public string? Company;
        public required string Phone;
        public PortalContract? Contract;
        public PortalInterventionInProgress? Live;
        public List<PortalTicket> Tickets = [];
        public List<PortalIntervention> Interventions = [];
        public List<PortalActiveService> Services = [];
    }

    private readonly Lock gate = new();
    private readonly List<FakeCustomer> customers = Seed(time.GetUtcNow());

    /// <summary>Utenti di prova del portale: tutti con la password "password".</summary>
    public IEnumerable<string> Usernames => customers.Select(c => c.User.Username);

    public HttpMessageHandler CreateHandler() => new Handler(this);

    private sealed class Handler(FakeGestioPro fake) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            await Task.Delay(150, ct); // un po' di attesa, come una chiamata vera
            return await fake.HandleAsync(request, ct);
        }
    }

    private async Task<HttpResponseMessage> HandleAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var path = request.RequestUri!.AbsolutePath.TrimEnd('/');
        var method = request.Method.Method;
        var auth = request.Headers.Authorization;

        // ── dispositivi (Shard Control) ──
        if (path.StartsWith("/api/v1/shard-control/devices/"))
        {
            var action = path["/api/v1/shard-control/devices/".Length..];
            if (action == "activate" && method == "POST")
            {
                var body = await Body<DeviceActivationRequest>(request, ct);
                if (body is null || !Codes.TryGetValue(body.Code, out var plan))
                    return Problem(HttpStatusCode.NotFound, "Codice di attivazione non trovato");
                var token = DevicePrefix + body.Code;
                return Json(new DeviceActivationResponse(Guid.NewGuid().ToString(), token, Customer, plan.Tier, plan.Source, PlanUntil(plan.Source)));
            }
            // il token del PC contiene il codice usato: sopravvive ai riavvii del servizio
            if (auth?.Scheme != "Device" || auth.Parameter is not { } t || !t.StartsWith(DevicePrefix) || !Codes.TryGetValue(t[DevicePrefix.Length..], out var p))
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            return action switch
            {
                "heartbeat" when method == "POST" => Json(new HeartbeatResponse(p.Tier, p.Source, PlanUntil(p.Source), Customer, Warranty(p).Until, Warranty(p).Provider)),
                "stats" when method == "GET" => Json(new ShardStats(
                    p.Source == PlanSource.AssistanceContract ? new AssistanceStats(4, 125, 40) : null,
                    new ScoreComparison(74, 71, 58, 24))),
                "checkups" when method == "POST" => new HttpResponseMessage(HttpStatusCode.NoContent),
                "emergency" when method == "POST" => new HttpResponseMessage(HttpStatusCode.NoContent),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        }

        // ── portale clienti ──
        if (path == "/api/v1/auth/login" && method == "POST")
        {
            var body = await Body<PortalLoginRequest>(request, ct);
            var login = body?.Username.Trim().ToLowerInvariant();
            lock (gate)
            {
                var c = customers.FirstOrDefault(c => c.User.Username == login || c.User.Email.Equals(login, StringComparison.OrdinalIgnoreCase));
                if (c is null || body!.Password != c.Password)
                    return Json(new { message = "Credenziali non valide" }, HttpStatusCode.Unauthorized);
                return Json(new PortalLoginResponse(UserPrefix + c.User.Id, c.User));
            }
        }

        FakeCustomer? me;
        lock (gate)
            me = auth?.Scheme == "Bearer" && auth.Parameter is { } bearer && bearer.StartsWith(UserPrefix)
                ? customers.FirstOrDefault(c => UserPrefix + c.User.Id == bearer)
                : null;
        if (me is null) return new HttpResponseMessage(HttpStatusCode.Unauthorized);

        var userPath = $"/api/v1/users/{me.User.Id}";
        switch (method, path)
        {
            case ("GET", "/api/v1/users/me"): return Json(me.User);
            case ("GET", "/api/v1/users/logout"): return new HttpResponseMessage(HttpStatusCode.OK);
            case ("GET", "/api/v1/portal/dashboard"):
                lock (gate)
                    return Json(new PortalDashboard(me.User.Name, me.User.Surname, me.Company, me.User.Email, me.Phone, me.Contract,
                        SuggestedProducts, me.Tickets.Where(t => t.TicketStatus is 1 or 2).Select(t => new PortalTicket(t.Id, t.Summary, t.TicketStatus)).ToList(), me.Live));
            case ("GET", "/api/v1/portal/tickets"): lock (gate) return Json(me.Tickets.ToList());
            case ("GET", "/api/v1/portal/interventions"): lock (gate) return Json(me.Interventions.ToList());
            case ("GET", "/api/v1/portal/services"): lock (gate) return Json(me.Services.ToList());
            case ("POST", "/api/v1/portal/tickets"):
            {
                var body = await Body<PortalTicketRequest>(request, ct);
                if (body is null || string.IsNullOrWhiteSpace(body.Summary) || body.Summary.Length > 50 || string.IsNullOrWhiteSpace(body.Description))
                    return Problem(HttpStatusCode.BadRequest, "Dati del ticket non validi");
                lock (gate)
                {
                    var ticket = new PortalTicket(customers.SelectMany(c => c.Tickets).Max(t => t.Id) + 1, body.Summary, 1, body.TicketUrgency, time.GetUtcNow());
                    me.Tickets.Insert(0, ticket);
                    return Json(new PortalTicket(ticket.Id, ticket.Summary, ticket.TicketStatus));
                }
            }
            case ("POST", "/api/v1/portal/contract-request"): return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        if (method == "PUT" && path == userPath)
        {
            var body = await Body<PortalProfileUpdate>(request, ct);
            if (body is null) return Problem(HttpStatusCode.BadRequest, "Dati non validi");
            lock (gate)
            {
                if (customers.Any(c => c != me && c.User.Username == body.Username.ToLowerInvariant()))
                    return Problem(HttpStatusCode.Conflict, "Username già in uso");
                me.User = me.User with { Username = body.Username.ToLowerInvariant(), Email = body.Email, Name = body.Name, Surname = body.Surname, EmailNotificationsEnabled = body.EmailNotificationsEnabled };
                return Json(me.User);
            }
        }
        if (method == "PUT" && path == userPath + "/change-password")
        {
            var body = await Body<PortalPasswordChange>(request, ct);
            lock (gate)
            {
                if (body is null || body.OldPassword != me.Password) return Problem(HttpStatusCode.BadRequest, "La password attuale non è corretta");
                me.Password = body.NewPassword;
                return Json(me.User);
            }
        }
        if (method == "PUT" && path.StartsWith("/api/v1/users/")) return new HttpResponseMessage(HttpStatusCode.Forbidden);

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    /// <summary>Garanzia di prova: PRO1 scaduta, VIP1 valida e di Shard, ABBO sconosciuta.</summary>
    private (DateOnly? Until, string? Provider) Warranty((Tier Tier, PlanSource Source) plan)
    {
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        return plan switch
        {
            (Tier.Vip, _) => (today.AddYears(2), "Shard"),
            (_, PlanSource.AssistanceContract) => (today.AddMonths(-4), null),
            _ => (null, null),
        };
    }

    private DateTimeOffset? PlanUntil(PlanSource source) =>
        source == PlanSource.None ? null : new DateTimeOffset(time.GetUtcNow().Year + 1, 12, 31, 0, 0, 0, TimeSpan.Zero);

    private async Task<T?> Body<T>(HttpRequestMessage request, CancellationToken ct) where T : class
    {
        if (request.Content is null) return null;
        try { return await request.Content.ReadFromJsonAsync<T>(json, ct); }
        catch (JsonException) { return null; }
    }

    private HttpResponseMessage Json<T>(T body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = JsonContent.Create(body, options: json) };

    private HttpResponseMessage Problem(HttpStatusCode status, string title) => Json(new { status = (int)status, title }, status);

    private static readonly List<PortalProduct> SuggestedProducts =
    [
        new(1, "PC assemblato su misura", "Per sostituire i PC più vecchi: componenti scelti per il tuo lavoro e 3 anni di garanzia.", 1),
        new(2, "Formazione anti-phishing", "30 minuti con il personale per riconoscere le email truffa.", 2),
        new(3, "Pacchetto sito VIP", "Risposta entro 24 h, modifiche illimitate e SEO avanzato con report mensili.", 2),
    ];

    private static List<FakeCustomer> Seed(DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        DateTimeOffset Ago(double days, int hour = 10) => new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero).AddDays(-days).AddHours(hour);
        PortalUser User(string username, string email, string name, string surname) =>
            new(Guid.NewGuid(), 3, username, email, name, surname, false, true, now.AddMonths(-14));

        return
        [
            new()
            {
                User = User("mbianchi", "m.bianchi@studiobianchi.it", "Maria", "Bianchi"),
                Password = Password, Company = "Studio Bianchi", Phone = "+39 0521 123456",
                Contract = new("Contratto di assistenza annuale", "C-2026-001", new DateOnly(today.Year + 1, 12, 31), "Attivo"),
                Live = new(58, now.AddMinutes(-25), "Tecnico Shard"),
                Tickets =
                [
                    new(223, "Problema con la stampante o lo scanner", 1, 2, Ago(1)),
                    new(221, "Il computer è lento o si blocca", 2, 3, Ago(5)),
                    new(214, "Problema con la posta elettronica", 3, 2, Ago(12)),
                    new(205, "Accesso ad account o password", 3, 3, Ago(25)),
                    new(198, "Richiesta di informazioni", 4, 1, Ago(37)),
                ],
                Interventions =
                [
                    new(58, now.AddMinutes(-25), null, null, "Richiesta di assistenza da Shard Control"),
                    new(51, Ago(5, 15), Ago(5, 15).AddMinutes(45), 221, "Pulizia dell'avvio e aggiornamenti su PC-SEGRETERIA"),
                    new(44, Ago(50, 9), Ago(50, 9).AddMinutes(30), null, "Verifica dopo una minaccia bloccata su PC-SEGRETERIA"),
                ],
                Services =
                [
                    new("Contratto di assistenza", $"fino al 31/12/{today.Year + 1}"),
                    new("Sito studiobianchi.it · pacchetto Premium", "10 €/mese"),
                    new("Backup Manager", "4 licenze"),
                    new("Shard Control", "Pro, incluso nel contratto"),
                ],
            },
            new()
            {
                User = User("lverdi", "l.verdi@officinaverdi.it", "Luca", "Verdi"),
                Password = Password, Company = "Officina Verdi", Phone = "+39 0521 654321",
                Contract = new("Contratto di assistenza annuale", "C-2026-007", today.AddDays(10), "In scadenza"),
                Tickets = [new(210, "Internet non funziona", 3, 4, Ago(20))],
                Services = [new("Contratto di assistenza", $"fino al {today.AddDays(10):dd/MM/yyyy}")],
            },
            new()
            {
                User = User("prossi", "p.rossi@example.it", "Paolo", "Rossi"),
                Password = Password, Company = "Rossi Arredamenti", Phone = "+39 333 1234567",
                Contract = new("Contratto di assistenza annuale", "C-2025-004", today.AddDays(-20), "Scaduto"),
            },
            new()
            {
                User = User("gneri", "g.neri@example.it", "Giulia", "Neri"),
                Password = Password, Company = null, Phone = "+39 347 7654321",
            },
        ];
    }
}
