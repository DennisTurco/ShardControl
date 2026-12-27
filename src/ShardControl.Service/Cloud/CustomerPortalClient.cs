using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ShardControl.Contracts;

namespace ShardControl.Service.Cloud;

/// <summary>GestioPro ha rifiutato il token dell'utente (scaduto o revocato): serve un nuovo accesso.</summary>
public sealed class PortalSessionExpiredException() : Exception("L'accesso all'area cliente è scaduto: accedi di nuovo");

/// <summary>GestioPro ha rifiutato la richiesta (credenziali errate, dati non validi): il messaggio è per l'utente.</summary>
public sealed class PortalRejectedException(string message) : Exception(message);

/// <summary>
/// Client delle API del portale clienti di GestioPro (ruolo Customer), usate dall'area cliente.
/// Stessi endpoint del portale web: l'app non accede mai al database. Contratto: docs/gestiopro-api.md.
/// </summary>
public sealed class CustomerPortalClient(HttpClient http, IOptions<ShardControlOptions> options, JsonSerializerOptions json)
{
    private const string BasePath = "api/v1/";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Value.GestioProBaseUrl);

    public async Task<PortalLoginResponse> LoginAsync(PortalLoginRequest request, CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Post, "auth/login", null, request, ct);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            throw new PortalRejectedException(await ErrorMessage(response, ct) ?? "Credenziali non valide");
        await EnsureSuccess(response, ct);
        var login = await Read<PortalLoginResponse>(response, ct);
        // l'area cliente è solo per i clienti: gli account di Shard (Admin, Operator) usano GestioPro
        if (login.User.UserRole != 3)
            throw new PortalRejectedException("Questo account non è di un cliente: per la gestione usa GestioPro");
        return login;
    }

    public async Task LogoutAsync(string token, CancellationToken ct)
    {
        using var response = await SendAsync<object>(HttpMethod.Get, "users/logout", token, null, ct);
    }

    public async Task<PortalUser> MeAsync(string token, CancellationToken ct) =>
        await GetAsync<PortalUser>("users/me", token, ct) ?? throw new PortalSessionExpiredException();

    public async Task<PortalDashboard> DashboardAsync(string token, CancellationToken ct) =>
        await GetAsync<PortalDashboard>("portal/dashboard", token, ct)
        ?? throw new PortalRejectedException("Il tuo account non è collegato a un cliente Shard: contatta Shard");

    /// <summary>Storico ticket. Null se GestioPro non ha ancora l'endpoint.</summary>
    public Task<List<PortalTicket>?> TicketsAsync(string token, CancellationToken ct) => GetAsync<List<PortalTicket>>("portal/tickets", token, ct);

    /// <summary>Storico assistenze. Null se GestioPro non ha ancora l'endpoint.</summary>
    public Task<List<PortalIntervention>?> InterventionsAsync(string token, CancellationToken ct) => GetAsync<List<PortalIntervention>>("portal/interventions", token, ct);

    /// <summary>Servizi attivi. Null se GestioPro non ha ancora l'endpoint.</summary>
    public Task<List<PortalActiveService>?> ServicesAsync(string token, CancellationToken ct) => GetAsync<List<PortalActiveService>>("portal/services", token, ct);

    public async Task<PortalTicket> OpenTicketAsync(string token, PortalTicketRequest request, CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Post, "portal/tickets", token, request, ct);
        await EnsureSuccess(response, ct);
        return await Read<PortalTicket>(response, ct);
    }

    public async Task ContractRequestAsync(string token, CancellationToken ct)
    {
        using var response = await SendAsync<object>(HttpMethod.Post, "portal/contract-request", token, null, ct);
        await EnsureSuccess(response, ct);
    }

    public async Task<PortalUser> UpdateProfileAsync(string token, Guid userId, PortalProfileUpdate update, CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Put, $"users/{userId}", token, update, ct);
        await EnsureSuccess(response, ct);
        return await Read<PortalUser>(response, ct);
    }

    public async Task ChangePasswordAsync(string token, Guid userId, PortalPasswordChange change, CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Put, $"users/{userId}/change-password", token, change, ct);
        await EnsureSuccess(response, ct);
    }

    private async Task<T?> GetAsync<T>(string path, string token, CancellationToken ct) where T : class
    {
        using var response = await SendAsync<object>(HttpMethod.Get, path, token, null, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        await EnsureSuccess(response, ct);
        return await Read<T>(response, ct);
    }

    private async Task<T> Read<T>(HttpResponseMessage response, CancellationToken ct) =>
        await response.Content.ReadFromJsonAsync<T>(json, ct) ?? throw new GestioProUnavailableException("Risposta vuota da Shard");

    private async Task<HttpResponseMessage> SendAsync<T>(HttpMethod method, string path, string? token, T? body, CancellationToken ct)
    {
        if (!IsConfigured)
            throw new GestioProUnavailableException("Il collegamento a Shard non è configurato su questo PC");

        var baseUri = new Uri(options.Value.GestioProBaseUrl!.TrimEnd('/') + "/");
        using var request = new HttpRequestMessage(method, new Uri(baseUri, BasePath + path));
        if (body is not null) request.Content = JsonContent.Create(body, options: json);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        try
        {
            return await http.SendAsync(request, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new GestioProUnavailableException("Shard non è raggiungibile: controlla la connessione a internet", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new GestioProUnavailableException("Shard non risponde: riprova tra poco", ex);
        }
    }

    private static async Task EnsureSuccess(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode) return;
        if (response.StatusCode == HttpStatusCode.Unauthorized) throw new PortalSessionExpiredException();
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden or HttpStatusCode.Conflict or HttpStatusCode.NotFound)
            throw new PortalRejectedException(await ErrorMessage(response, ct) ?? "Shard non ha accettato la richiesta");
        throw new GestioProUnavailableException($"Shard ha risposto con un errore ({(int)response.StatusCode})");
    }

    /// <summary>Messaggio d'errore di GestioPro: { message } oppure ProblemDetails { detail, title }.</summary>
    private static async Task<string?> ErrorMessage(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            foreach (var name in new[] { "message", "detail", "title" })
                if (doc.RootElement.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String && p.GetString() is { Length: > 0 } s)
                    return s;
        }
        catch (JsonException) { }
        return null;
    }
}
