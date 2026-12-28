using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using ShardControl.Contracts;
using ShardControl.Service.Security;

namespace ShardControl.Tests;

/// <summary>Prova le API locali con il PC di prova, senza rete e senza Windows.</summary>
public sealed class ApiTests : IDisposable
{
    private readonly TempDir dir = new();
    private readonly WebApplicationFactory<Program> factory;
    private readonly HttpClient client;

    public ApiTests()
    {
        factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            // UseSetting (non ConfigureAppConfiguration): Program.cs legge questi valori prima di creare l'host.
            // Senza, su Windows i test userebbero il PC vero e "Correggi tutto" ne cambierebbe le impostazioni.
            b.UseSetting("ShardControl:DataDirectory", dir.Path);
            b.UseSetting("ShardControl:UseSampleData", "true");
            b.UseSetting("ShardControl:GestioProBaseUrl", "");
        });
        client = factory.CreateClient();
        // dal servizio e non dal file ui-token: il file si scrive ad avvio finito, il test potrebbe arrivare prima
        client.DefaultRequestHeaders.Add(LocalApiToken.HeaderName, factory.Services.GetRequiredService<LocalApiToken>().Value);
    }

    public void Dispose()
    {
        client.Dispose();
        factory.Dispose();
        dir.Dispose();
    }

    [Fact]
    public async Task Api_requires_the_local_token()
    {
        using var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync("/api/health")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/status")).StatusCode);
    }

    [Fact]
    public async Task Checkup_returns_score_and_sample_flag()
    {
        var report = await (await client.PostAsync("/api/checkup", null)).Content.ReadFromJsonAsync<CheckupReport>(TestJson.Options);
        Assert.NotNull(report);
        Assert.True(report!.IsSampleData);
        Assert.InRange(report.Score, 0, 100);
        Assert.Contains(report.Checks, c => c.Id == "firewall");
    }

    [Fact]
    public async Task Fix_all_raises_the_score()
    {
        var result = await (await client.PostAsync("/api/fixes/all", null)).Content.ReadFromJsonAsync<FixAllResult>(TestJson.Options);
        Assert.NotNull(result);
        Assert.True(result!.ScoreAfter > result.ScoreBefore);
        Assert.Equal(result.Fixes.Count, result.Fixes.Select(f => f.FixId).Distinct().Count());
    }

    [Fact]
    public async Task Unknown_fixes_are_refused()
    {
        var response = await client.PostAsync("/api/fixes/format-c", null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Only_one_scan_at_a_time()
    {
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/scan", new ScanRequest(ScanType.Quick), TestJson.Options)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/scan", new ScanRequest(ScanType.Full), TestJson.Options)).StatusCode);
    }

    [Fact]
    public async Task Activation_without_configuration_explains_what_to_do()
    {
        var invalid = await client.PostAsJsonAsync("/api/activation", new ActivationRequest("ciao"), TestJson.Options);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var notConfigured = await client.PostAsJsonAsync("/api/activation", new ActivationRequest("SHRD-7KQ2-M9XA"), TestJson.Options);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, notConfigured.StatusCode);

        var status = await client.GetFromJsonAsync<AppStatus>("/api/status", TestJson.Options);
        Assert.Equal(Tier.Base, status!.Tier);
        Assert.False(status.CloudConfigured);
    }
}
