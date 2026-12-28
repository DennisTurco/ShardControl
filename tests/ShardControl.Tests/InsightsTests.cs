using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using ShardControl.Contracts;
using ShardControl.Service.Core;
using ShardControl.Service.Security;
using ShardControl.Service.Storage;

namespace ShardControl.Tests;

public class DiskEstimateTests
{
    private static readonly DateOnly Today = new(2026, 12, 27);

    private static List<DailyMetrics> Growth(double perDay, int days = 90) =>
        Enumerable.Range(0, days).Select(i => new DailyMetrics(Today.AddDays(i - days + 1), 300 + perDay * i, 500, null, 8)).ToList();

    [Fact]
    public void Disk_full_date_follows_the_growth()
    {
        // 0,5 GB al giorno, 155 GB liberi alla fine → circa 310 giorni
        var estimate = InsightsService.DiskFullEstimate(Growth(0.5), 500, Today);
        Assert.NotNull(estimate);
        Assert.InRange(estimate!.Value.DayNumber - Today.DayNumber, 300, 320);
    }

    [Fact]
    public void No_estimate_when_the_disk_does_not_grow_or_data_is_short()
    {
        Assert.Null(InsightsService.DiskFullEstimate(Growth(0), 500, Today));
        Assert.Null(InsightsService.DiskFullEstimate(Growth(0.5, days: 5), 500, Today));
        Assert.Null(InsightsService.DiskFullEstimate(Growth(0.001), 500, Today));
    }
}

public sealed class InsightsApiTests : IDisposable
{
    private readonly TempDir dir = new();
    private readonly WebApplicationFactory<Program> factory;
    private readonly HttpClient client;

    public InsightsApiTests()
    {
        factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("ShardControl:DataDirectory", dir.Path);
            b.UseSetting("ShardControl:UseSampleData", "true");
            b.UseSetting("ShardControl:GestioProBaseUrl", "");
        });
        client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(LocalApiToken.HeaderName, factory.Services.GetRequiredService<LocalApiToken>().Value);
    }

    public void Dispose()
    {
        client.Dispose();
        factory.Dispose();
        dir.Dispose();
    }

    [Theory]
    [InlineData("/api/hardware")]
    [InlineData("/api/health/live")]
    [InlineData("/api/health/stability")]
    [InlineData("/api/health/cpu")]
    [InlineData("/api/stats")]
    [InlineData("/api/events")]
    [InlineData("/api/emergency")]
    public async Task Insight_endpoints_answer_and_require_the_local_token(string path)
    {
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(path)).StatusCode);
        using var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task Emergency_isolates_then_restores_and_leaves_an_event()
    {
        var isolated = await (await client.PostAsync("/api/emergency", null)).Content.ReadFromJsonAsync<EmergencyState>(TestJson.Options);
        Assert.True(isolated!.Isolated);
        Assert.False(isolated.ShardNotified); // PC non collegato a Shard
        Assert.Contains("Chiama Shard", isolated.Message);
        Assert.True((await client.GetFromJsonAsync<AppStatus>("/api/status", TestJson.Options))!.Isolated);

        // un secondo clic non isola di nuovo
        var again = await (await client.PostAsync("/api/emergency", null)).Content.ReadFromJsonAsync<EmergencyState>(TestJson.Options);
        Assert.Equal(isolated.Since, again!.Since);

        var restored = await (await client.DeleteAsync("/api/emergency")).Content.ReadFromJsonAsync<EmergencyState>(TestJson.Options);
        Assert.False(restored!.Isolated);

        var events = await client.GetFromJsonAsync<List<SecurityEvent>>("/api/events", TestJson.Options);
        var emergency = Assert.Single(events!, e => e.Kind == "emergency");
        Assert.Contains(emergency.Steps, s => s.Title == "PC scollegato dalla rete");
        Assert.Contains(emergency.Steps, s => s.Title == "Rete ricollegata");
    }

    [Fact]
    public async Task Threats_become_events_once_and_count_in_the_stats()
    {
        var insights = factory.Services.GetRequiredService<InsightsService>();
        await insights.CollectAsync(TimeSpan.FromMinutes(15), CancellationToken.None);
        await insights.CollectAsync(TimeSpan.FromMinutes(15), CancellationToken.None);

        var threats = insights.Events().Where(e => e.Kind == "threat").ToList();
        Assert.Equal(2, threats.Count);
        Assert.All(threats, t => Assert.Contains(t.Steps, s => s.Title == "Microsoft Defender lo blocca"));

        var stats = insights.Stats();
        Assert.Equal(2, stats.ThreatsBlocked);
        Assert.Equal(12, stats.ScoreByMonth.Count);
        Assert.True(stats.OnHoursPerDay > 0); // 2 raccolte da 15 minuti
    }

    [Fact]
    public async Task Fixes_and_big_score_drops_are_recorded()
    {
        await client.PostAsync("/api/fixes/all", null);
        var insights = factory.Services.GetRequiredService<InsightsService>();
        Assert.Contains(insights.Events(), e => e.Kind == "fix");

        var store = factory.Services.GetRequiredService<InsightsStore>();
        store.Set("last_score", "90");
        insights.RecordCheckup(new CheckupReport(DateTimeOffset.UtcNow, "PC", "Windows", 70, [], true));
        Assert.Contains(insights.Events(), e => e.Kind == "scoreDrop" && e.Detail == "Da 90 a 70");
    }
}
