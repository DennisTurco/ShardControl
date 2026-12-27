using ShardControl.Checks;
using ShardControl.Contracts;
using ShardControl.Service.Cloud;
using ShardControl.Service.Core;
using ShardControl.Service.Security;
using ShardControl.Service.Storage;

namespace ShardControl.Service.Api;

/// <summary>API locali usate dall'interfaccia (solo 127.0.0.1, protette dal token locale).</summary>
public static class Endpoints
{
    public static void MapShardControlApi(this WebApplication app)
    {
        app.MapGet("/api/health", () => Results.Ok(new { status = "ok", version = DeviceService.AppVersion }));

        var api = app.MapGroup("/api").AddEndpointFilter<LocalTokenFilter>();

        api.MapGet("/status", (CheckupService checkups, IScanService scans, DeviceService device, EmergencyService emergency) => Results.Ok(BuildStatus(checkups, scans, device) with { Isolated = emergency.Current.Isolated }));

        api.MapPost("/checkup", async (CheckupService checkups, CancellationToken ct) => Results.Ok(await checkups.RunAsync(ct)));

        api.MapGet("/history", (HistoryStore history, TimeProvider time, int? days) =>
            Results.Ok(history.Scores(time.GetUtcNow().AddDays(-Math.Clamp(days ?? 365, 1, 400)))));

        api.MapPost("/fixes/all", async (CheckupService checkups, CancellationToken ct) => Results.Ok(await checkups.FixAllAsync(ct)));

        api.MapPost("/fixes/{fixId}", async (string fixId, CheckupService checkups, CancellationToken ct) =>
        {
            var result = await checkups.FixAsync(fixId, ct);
            return result.Success ? Results.Ok(result) : Results.UnprocessableEntity(result);
        });

        api.MapGet("/scan", (IScanService scans) => Results.Ok(scans.Current));

        api.MapPost("/scan", (ScanRequest request, IScanService scans) =>
            scans.TryStart(request.Type)
                ? Results.Accepted("/api/scan", scans.Current)
                : Results.Conflict(scans.Current));

        api.MapPost("/activation", async (ActivationRequest request, DeviceService device, CheckupService checkups, IScanService scans, CancellationToken ct) =>
        {
            if (!DeviceService.TryNormalizeCode(request.Code, out var code))
                return Results.Problem("Il codice ha la forma SHRD-XXXX-XXXX: controlla di averlo scritto bene", statusCode: StatusCodes.Status400BadRequest);
            if (!device.IsConfigured)
                return Results.Problem("Il collegamento a Shard non è configurato su questo PC: contatta Shard", statusCode: StatusCodes.Status503ServiceUnavailable);
            try
            {
                var report = checkups.Latest;
                await device.ActivateAsync(code, report?.MachineName ?? Environment.MachineName, report?.OsDescription ?? "", ct);
                if (report is not null) _ = device.UploadAsync(report, CancellationToken.None);
                return Results.Ok(BuildStatus(checkups, scans, device));
            }
            catch (ActivationRejectedException ex)
            {
                return Results.Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest);
            }
            catch (GestioProUnavailableException ex)
            {
                return Results.Problem(ex.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        });

        api.MapDelete("/activation", (DeviceService device, CheckupService checkups, IScanService scans) =>
        {
            device.Deactivate();
            return Results.Ok(BuildStatus(checkups, scans, device));
        });
    }

    internal static AppStatus BuildStatus(CheckupService checkups, IScanService scans, DeviceService device)
    {
        var state = device.Current;
        return new AppStatus(
            Tier: state?.Tier ?? Tier.Base,
            PlanSource: state?.PlanSource ?? PlanSource.None,
            CustomerName: state?.CustomerName,
            PlanUntil: state?.PlanUntil,
            LastCheckup: checkups.Latest,
            Scan: scans.Current,
            CloudConfigured: device.IsConfigured,
            LastSync: state?.LastSync,
            AppVersion: DeviceService.AppVersion);
    }
}
