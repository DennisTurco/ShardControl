using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using ShardControl.Contracts;
using ShardControl.Service.Cloud;
using ShardControl.Service.Security;

namespace ShardControl.Tests;

/// <summary>Giro completo con il GestioPro finto: codici di prova e area cliente. Il finto vale solo in Development.</summary>
public sealed class FakeGestioProTests : IDisposable
{
    private readonly TempDir dir = new();
    private readonly List<IDisposable> owned = [];

    public void Dispose()
    {
        foreach (var d in owned) d.Dispose();
        dir.Dispose();
    }

    private HttpClient Start(string environment)
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment(environment);
            // UseSetting (not ConfigureAppConfiguration): Program.cs reads these values before the host is built
            b.UseSetting("ShardControl:DataDirectory", dir.Path);
            b.UseSetting("ShardControl:UseSampleData", "true");
            b.UseSetting("ShardControl:GestioProBaseUrl", "");
            b.UseSetting("ShardControl:FakeGestioPro", "true");
        });
        var client = factory.CreateClient();
        owned.Add(client);
        owned.Add(factory);
        client.DefaultRequestHeaders.Add(LocalApiToken.HeaderName, factory.Services.GetRequiredService<LocalApiToken>().Value);
        return client;
    }

    [Fact]
    public async Task Test_codes_activate_only_in_development()
    {
        var dev = Start("Development");
        var ok = await dev.PostAsJsonAsync("/api/activation", new ActivationRequest("shrd test pro1"), TestJson.Options);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var status = await ok.Content.ReadFromJsonAsync<AppStatus>(TestJson.Options);
        Assert.Equal(Tier.Pro, status!.Tier);
        Assert.Equal(PlanSource.AssistanceContract, status.PlanSource);

        var unknown = await dev.PostAsJsonAsync("/api/activation", new ActivationRequest("SHRD-AAAA-BBBB"), TestJson.Options);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
    }

    [Fact]
    public async Task Warranty_from_shard_reaches_the_hardware_page()
    {
        var dev = Start("Development");
        // PC non collegato: nessuna garanzia inventata
        Assert.Null((await dev.GetFromJsonAsync<HardwareInventory>("/api/hardware", TestJson.Options))!.WarrantyUntil);

        await dev.PostAsJsonAsync("/api/activation", new ActivationRequest("SHRD-TEST-VIP1"), TestJson.Options);
        var factory = owned.OfType<WebApplicationFactory<Program>>().Single();
        await factory.Services.GetRequiredService<DeviceService>().HeartbeatAsync(null, default);

        // l'hardware è già in memoria da prima: la garanzia arriva lo stesso
        var hardware = await dev.GetFromJsonAsync<HardwareInventory>("/api/hardware", TestJson.Options);
        Assert.NotNull(hardware!.WarrantyUntil);
        Assert.Equal("Shard", hardware.WarrantyProvider);
    }

    [Fact]
    public async Task Fake_is_ignored_outside_development()
    {
        var prod = Start("Production");
        var response = await prod.PostAsJsonAsync("/api/activation", new ActivationRequest("SHRD-TEST-PRO1"), TestJson.Options);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var area = await prod.GetFromJsonAsync<AreaStatus>("/api/area", TestJson.Options);
        Assert.False(area!.Configured);
    }

    [Fact]
    public async Task Customer_area_login_dashboard_ticket_and_logout()
    {
        var dev = Start("Development");

        Assert.Equal(HttpStatusCode.Unauthorized, (await dev.GetAsync("/api/area/dashboard")).StatusCode);
        var wrong = await dev.PostAsJsonAsync("/api/area/login", new PortalLoginRequest("mbianchi", "sbagliata"), TestJson.Options);
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);

        var login = await dev.PostAsJsonAsync("/api/area/login", new PortalLoginRequest("M.Bianchi@studiobianchi.it", "password"), TestJson.Options);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal("mbianchi", (await login.Content.ReadFromJsonAsync<AreaStatus>(TestJson.Options))!.User!.Username);
        // il token è salvato protetto, non in chiaro
        Assert.DoesNotContain("fake-portal:", File.ReadAllText(Path.Combine(dir.Path, "portal.json")));

        var dashboard = await dev.GetFromJsonAsync<PortalDashboard>("/api/area/dashboard", TestJson.Options);
        Assert.Equal("Attivo", dashboard!.Contract!.Status);
        var openBefore = dashboard.OpenedTickets.Count;

        var bad = await dev.PostAsJsonAsync("/api/area/tickets", new PortalTicketRequest("", "x", 2), TestJson.Options);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var ticket = await dev.PostAsJsonAsync("/api/area/tickets", new PortalTicketRequest("Internet non funziona", "Da stamattina", 3), TestJson.Options);
        Assert.Equal(HttpStatusCode.OK, ticket.StatusCode);
        dashboard = await dev.GetFromJsonAsync<PortalDashboard>("/api/area/dashboard", TestJson.Options);
        Assert.Equal(openBefore + 1, dashboard!.OpenedTickets.Count);

        Assert.NotEmpty((await dev.GetFromJsonAsync<List<PortalTicket>>("/api/area/tickets", TestJson.Options))!);
        Assert.NotEmpty((await dev.GetFromJsonAsync<List<PortalIntervention>>("/api/area/interventions", TestJson.Options))!);
        Assert.Equal(HttpStatusCode.NoContent, (await dev.PostAsync("/api/area/contract-request", null)).StatusCode);

        var shortPw = await dev.PutAsJsonAsync("/api/area/password", new PortalPasswordChange("password", "123"), TestJson.Options);
        Assert.Equal(HttpStatusCode.BadRequest, shortPw.StatusCode);

        var logout = await (await dev.PostAsync("/api/area/logout", null)).Content.ReadFromJsonAsync<AreaStatus>(TestJson.Options);
        Assert.Null(logout!.User);
        Assert.False(File.Exists(Path.Combine(dir.Path, "portal.json")));
    }

    [Fact]
    public async Task Customer_without_contract_sees_no_contract()
    {
        var dev = Start("Development");
        var none = await dev.PostAsJsonAsync("/api/area/login", new PortalLoginRequest("gneri", "password"), TestJson.Options);
        Assert.Equal(HttpStatusCode.OK, none.StatusCode);
        var dashboard = await dev.GetFromJsonAsync<PortalDashboard>("/api/area/dashboard", TestJson.Options);
        Assert.Null(dashboard!.Contract);
    }
}
