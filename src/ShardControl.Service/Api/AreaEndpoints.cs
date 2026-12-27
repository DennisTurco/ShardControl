using ShardControl.Contracts;
using ShardControl.Service.Cloud;
using ShardControl.Service.Security;

namespace ShardControl.Service.Api;

/// <summary>API locali dell'area cliente: passano tutte dalle API del portale di GestioPro.</summary>
public static class AreaEndpoints
{
    public static void MapCustomerAreaApi(this WebApplication app)
    {
        var area = app.MapGroup("/api/area").AddEndpointFilter<LocalTokenFilter>();

        area.MapGet("", (CustomerAreaService svc) => Results.Ok(svc.Status));

        area.MapPost("/login", (PortalLoginRequest request, CustomerAreaService svc, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrEmpty(request.Password))
                return Task.FromResult(Problem("Scrivi email o username e password", StatusCodes.Status400BadRequest));
            return Run(() => svc.LoginAsync(request, ct));
        });

        area.MapPost("/logout", (CustomerAreaService svc, CancellationToken ct) => Run(() => svc.LogoutAsync(ct)));

        area.MapGet("/dashboard", (CustomerAreaService svc, CancellationToken ct) => Run(() => svc.DashboardAsync(ct)));
        area.MapGet("/tickets", (CustomerAreaService svc, CancellationToken ct) => RunOptional(() => svc.TicketsAsync(ct)));
        area.MapGet("/interventions", (CustomerAreaService svc, CancellationToken ct) => RunOptional(() => svc.InterventionsAsync(ct)));
        area.MapGet("/services", (CustomerAreaService svc, CancellationToken ct) => RunOptional(() => svc.ServicesAsync(ct)));

        area.MapPost("/tickets", (PortalTicketRequest request, CustomerAreaService svc, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Summary) || request.Summary.Length > 50)
                return Task.FromResult(Problem("Scegli la categoria del problema", StatusCodes.Status400BadRequest));
            if (string.IsNullOrWhiteSpace(request.Description) || request.Description.Length > 1000)
                return Task.FromResult(Problem("Descrivi il problema (al massimo 1000 caratteri)", StatusCodes.Status400BadRequest));
            if (request.TicketUrgency is < 1 or > 4)
                return Task.FromResult(Problem("Scegli l'urgenza", StatusCodes.Status400BadRequest));
            return Run(() => svc.OpenTicketAsync(request with { Summary = request.Summary.Trim(), Description = request.Description.Trim() }, ct));
        });

        area.MapPost("/contract-request", (CustomerAreaService svc, CancellationToken ct) =>
            Run(async () => { await svc.ContractRequestAsync(ct); return Results.NoContent(); }));

        area.MapPut("/profile", (PortalProfileUpdate update, CustomerAreaService svc, CancellationToken ct) =>
        {
            if (new[] { update.Username, update.Email, update.Name, update.Surname }.Any(string.IsNullOrWhiteSpace))
                return Task.FromResult(Problem("Nome, cognome, email e username sono obbligatori", StatusCodes.Status400BadRequest));
            return Run(() => svc.UpdateProfileAsync(update with
            {
                Username = update.Username.Trim(), Email = update.Email.Trim(), Name = update.Name.Trim(), Surname = update.Surname.Trim(),
            }, ct));
        });

        area.MapPut("/password", (PortalPasswordChange change, CustomerAreaService svc, CancellationToken ct) =>
        {
            if (string.IsNullOrEmpty(change.OldPassword))
                return Task.FromResult(Problem("Scrivi la password attuale", StatusCodes.Status400BadRequest));
            if (change.NewPassword is null || change.NewPassword.Length < 6)
                return Task.FromResult(Problem("La nuova password deve avere almeno 6 caratteri", StatusCodes.Status400BadRequest));
            return Run(async () => { await svc.ChangePasswordAsync(change, ct); return Results.NoContent(); });
        });
    }

    private static Task<IResult> Run<T>(Func<Task<T>> action) => Handle(async () =>
    {
        var result = await action();
        return result as IResult ?? Results.Ok(result);
    });

    /// <summary>Endpoint che GestioPro potrebbe non avere ancora: 404 = "non ancora disponibile".</summary>
    private static Task<IResult> RunOptional<T>(Func<Task<T?>> action) where T : class => Handle(async () =>
        await action() is { } result ? Results.Ok(result) : Problem("Non ancora disponibile", StatusCodes.Status404NotFound));

    private static async Task<IResult> Handle(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (PortalSessionExpiredException ex)
        {
            // 401 riservato all'area: l'interfaccia torna alla schermata di accesso
            return Problem(ex.Message, StatusCodes.Status401Unauthorized, "area-login-required");
        }
        catch (PortalRejectedException ex)
        {
            return Problem(ex.Message, StatusCodes.Status400BadRequest);
        }
        catch (GestioProUnavailableException ex)
        {
            return Problem(ex.Message, StatusCodes.Status503ServiceUnavailable);
        }
    }

    private static IResult Problem(string detail, int status, string? type = null) =>
        Results.Problem(detail, statusCode: status, type: type);
}
