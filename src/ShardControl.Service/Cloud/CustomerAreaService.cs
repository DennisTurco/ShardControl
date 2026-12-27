using System.Text.Json;
using ShardControl.Contracts;
using ShardControl.Service.Storage;

namespace ShardControl.Service.Cloud;

/// <summary>Accesso all'area cliente memorizzato sul PC (portal.json): token dell'utente protetto come quello del PC.</summary>
public sealed record PortalSession(string ProtectedToken, PortalUser User, DateTimeOffset LoggedInAt);

/// <summary>
/// Area cliente: accesso con le credenziali del portale di GestioPro, memorizzato sul PC, e chiamate al portale.
/// Se GestioPro rifiuta il token (scaduto o revocato) l'accesso si cancella e l'utente deve rientrare.
/// </summary>
public sealed class CustomerAreaService(
    CustomerPortalClient client,
    DataPaths paths,
    ISecretProtector protector,
    JsonSerializerOptions json,
    TimeProvider time,
    ILogger<CustomerAreaService> logger)
{
    private readonly Lock gate = new();

    public AreaStatus Status => new(client.IsConfigured, Load()?.User);

    public async Task<AreaStatus> LoginAsync(PortalLoginRequest request, CancellationToken ct)
    {
        var login = await client.LoginAsync(request with { Username = request.Username.Trim() }, ct);
        Save(new PortalSession(protector.Protect(login.Token), login.User, time.GetUtcNow()));
        logger.LogInformation("Accesso all'area cliente: {User}", login.User.Username);
        return Status;
    }

    public async Task<AreaStatus> LogoutAsync(CancellationToken ct)
    {
        if (Load() is { } session)
        {
            try { await client.LogoutAsync(protector.Unprotect(session.ProtectedToken), ct); }
            catch (Exception ex) when (ex is GestioProUnavailableException or PortalSessionExpiredException)
            {
                // l'uscita sul PC vale comunque: il token scade da solo
            }
            Clear();
        }
        return Status;
    }

    public Task<PortalDashboard> DashboardAsync(CancellationToken ct) => WithToken((t, _) => client.DashboardAsync(t, ct));
    public Task<List<PortalTicket>?> TicketsAsync(CancellationToken ct) => WithToken((t, _) => client.TicketsAsync(t, ct));
    public Task<List<PortalIntervention>?> InterventionsAsync(CancellationToken ct) => WithToken((t, _) => client.InterventionsAsync(t, ct));
    public Task<List<PortalActiveService>?> ServicesAsync(CancellationToken ct) => WithToken((t, _) => client.ServicesAsync(t, ct));
    public Task<PortalTicket> OpenTicketAsync(PortalTicketRequest request, CancellationToken ct) => WithToken((t, _) => client.OpenTicketAsync(t, request, ct));
    public Task ContractRequestAsync(CancellationToken ct) => WithToken(async (t, _) => { await client.ContractRequestAsync(t, ct); return true; });
    public Task ChangePasswordAsync(PortalPasswordChange change, CancellationToken ct) => WithToken(async (t, s) => { await client.ChangePasswordAsync(t, s.User.Id, change, ct); return true; });

    public Task<AreaStatus> UpdateProfileAsync(PortalProfileUpdate update, CancellationToken ct) => WithToken(async (t, s) =>
    {
        var user = await client.UpdateProfileAsync(t, s.User.Id, update, ct);
        Save(s with { User = user });
        return Status;
    });

    private async Task<T> WithToken<T>(Func<string, PortalSession, Task<T>> call)
    {
        var session = Load() ?? throw new PortalSessionExpiredException();
        try
        {
            return await call(protector.Unprotect(session.ProtectedToken), session);
        }
        catch (PortalSessionExpiredException)
        {
            logger.LogInformation("Accesso all'area cliente scaduto: va rifatto");
            Clear();
            throw;
        }
    }

    private PortalSession? Load()
    {
        lock (gate)
        {
            if (!File.Exists(paths.PortalSession)) return null;
            try { return JsonSerializer.Deserialize<PortalSession>(File.ReadAllText(paths.PortalSession), json); }
            catch (JsonException) { return null; }
        }
    }

    private void Save(PortalSession session)
    {
        lock (gate)
        {
            var tmp = paths.PortalSession + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(session, json));
            File.Move(tmp, paths.PortalSession, overwrite: true);
        }
    }

    private void Clear()
    {
        lock (gate)
        {
            if (File.Exists(paths.PortalSession)) File.Delete(paths.PortalSession);
        }
    }
}
