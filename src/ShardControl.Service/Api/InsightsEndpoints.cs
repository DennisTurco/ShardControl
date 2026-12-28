using ShardControl.Service.Cloud;
using ShardControl.Service.Core;
using ShardControl.Service.Security;

namespace ShardControl.Service.Api;

/// <summary>API locali di hardware, salute, statistiche, eventi ed emergenza.</summary>
public static class InsightsEndpoints
{
    public static void MapInsightsApi(this WebApplication app)
    {
        var api = app.MapGroup("/api").AddEndpointFilter<LocalTokenFilter>();

        api.MapGet("/hardware", async (InsightsService insights, CancellationToken ct) => Results.Ok(await insights.HardwareAsync(ct)));
        api.MapGet("/health/live", async (InsightsService insights, CancellationToken ct) => Results.Ok(await insights.LiveAsync(ct)));
        api.MapGet("/health/stability", async (InsightsService insights, CancellationToken ct) => Results.Ok(await insights.StabilityAsync(ct)));
        api.MapGet("/health/cpu", (InsightsService insights) => Results.Ok(insights.CpuLastWeek()));
        api.MapGet("/stats", (InsightsService insights) => Results.Ok(insights.Stats()));
        api.MapGet("/stats/shard", async (DeviceService device, CancellationToken ct) => await device.ShardStatsAsync(ct) is { } stats ? Results.Ok(stats) : Results.NoContent());
        api.MapGet("/events", (InsightsService insights) => Results.Ok(insights.Events()));

        api.MapGet("/emergency", (EmergencyService emergency) => Results.Ok(emergency.Current));
        api.MapPost("/emergency", async (EmergencyService emergency, CancellationToken ct) => Results.Ok(await emergency.IsolateAsync(ct)));
        api.MapDelete("/emergency", async (EmergencyService emergency, CancellationToken ct) => Results.Ok(await emergency.RestoreAsync(ct)));
    }
}
