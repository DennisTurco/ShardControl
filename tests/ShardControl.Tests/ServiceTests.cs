using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ShardControl.Contracts;
using ShardControl.Service;
using ShardControl.Service.Cloud;
using ShardControl.Service.Storage;

namespace ShardControl.Tests;

internal static class TestJson
{
    public static JsonSerializerOptions Options { get; } = Create();

    private static JsonSerializerOptions Create()
    {
        var o = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        o.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return o;
    }
}

public sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sc-tests-" + Guid.NewGuid().ToString("N"));
    public TempDir() => Directory.CreateDirectory(Path);
    public void Dispose() { try { Directory.Delete(Path, true); } catch { /* file ancora aperti su alcuni sistemi */ } }
}

public class ActivationCodeTests
{
    [Theory]
    [InlineData("SHRD-7KQ2-M9XA", "SHRD-7KQ2-M9XA")]
    [InlineData("shrd 7kq2 m9xa", "SHRD-7KQ2-M9XA")]
    [InlineData("  shrd-7kq2-m9xa ", "SHRD-7KQ2-M9XA")]
    public void Normalizes_valid_codes(string input, string expected)
    {
        Assert.True(DeviceService.TryNormalizeCode(input, out var code));
        Assert.Equal(expected, code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ABCD-7KQ2-M9XA")]
    [InlineData("SHRD-7KQ2")]
    [InlineData(null)]
    public void Rejects_invalid_codes(string? input) => Assert.False(DeviceService.TryNormalizeCode(input, out _));
}

public class HistoryStoreTests
{
    [Fact]
    public void Saves_reads_and_prunes_checkups()
    {
        using var dir = new TempDir();
        var paths = new DataPaths(Options.Create(new ShardControlOptions { DataDirectory = dir.Path }));
        var store = new HistoryStore(paths, TestJson.Options);
        var old = new CheckupReport(DateTimeOffset.UtcNow.AddMonths(-14), "PC", "W", 50, [], true);
        var recent = new CheckupReport(DateTimeOffset.UtcNow, "PC", "W", 80, [new("firewall", "Firewall", CheckStatus.Ok, "Attivo")], true);
        store.Add(old);
        store.Add(recent);

        Assert.Equal(80, store.Latest()?.Score);
        Assert.Equal("firewall", store.Latest()?.Checks[0].Id);
        Assert.Equal(2, store.Scores(DateTimeOffset.UtcNow.AddYears(-2)).Count);

        Assert.Equal(1, store.Prune(DateTimeOffset.UtcNow.AddMonths(-13)));
        Assert.Single(store.Scores(DateTimeOffset.UtcNow.AddYears(-2)));
    }
}

public class GestioProClientTests
{
    private sealed class StubHandler(HttpStatusCode status, string body = "{}") : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            LastRequest = request;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static GestioProClient Client(StubHandler handler, string? baseUrl = "https://gestiopro.example") =>
        new(new HttpClient(handler), Options.Create(new ShardControlOptions { GestioProBaseUrl = baseUrl }), TestJson.Options);

    [Fact]
    public async Task Not_configured_means_unavailable_without_network_calls()
    {
        var handler = new StubHandler(HttpStatusCode.OK);
        await Assert.ThrowsAsync<GestioProUnavailableException>(() =>
            Client(handler, baseUrl: null).ActivateAsync(new DeviceActivationRequest("SHRD-AAAA-BBBB", "PC", "W", "0.1"), default));
        Assert.Null(handler.LastRequest);
    }

    [Fact]
    public async Task Activation_calls_the_documented_endpoint()
    {
        var body = JsonSerializer.Serialize(new DeviceActivationResponse("d1", "tok", "Studio Bianchi", Tier.Pro, PlanSource.AssistanceContract, null), TestJson.Options);
        var handler = new StubHandler(HttpStatusCode.OK, body);
        var response = await Client(handler).ActivateAsync(new DeviceActivationRequest("SHRD-AAAA-BBBB", "PC", "W", "0.1"), default);

        Assert.Equal("https://gestiopro.example/api/v1/shard-control/devices/activate", handler.LastRequest?.RequestUri?.ToString());
        Assert.Equal(Tier.Pro, response.Tier);
        Assert.Equal(PlanSource.AssistanceContract, response.PlanSource);
    }

    [Fact]
    public async Task Rejected_code_is_reported_in_plain_words()
    {
        var ex = await Assert.ThrowsAsync<ActivationRejectedException>(() =>
            Client(new StubHandler(HttpStatusCode.BadRequest)).ActivateAsync(new DeviceActivationRequest("SHRD-AAAA-BBBB", "PC", "W", "0.1"), default));
        Assert.Contains("Codice non valido", ex.Message);
    }

    [Fact]
    public async Task Heartbeat_sends_the_device_token_and_detects_revocation()
    {
        var handler = new StubHandler(HttpStatusCode.Unauthorized);
        await Assert.ThrowsAsync<DeviceRevokedException>(() => Client(handler).HeartbeatAsync("secret", new HeartbeatRequest("0.1", 80), default));
        Assert.Equal("Device", handler.LastRequest?.Headers.Authorization?.Scheme);
        Assert.Equal("secret", handler.LastRequest?.Headers.Authorization?.Parameter);
    }

    [Fact]
    public async Task Revoked_device_goes_back_to_base_and_keeps_nothing_secret()
    {
        using var dir = new TempDir();
        var paths = new DataPaths(Options.Create(new ShardControlOptions { DataDirectory = dir.Path }));
        var store = new DeviceStateStore(paths, new DevelopmentSecretProtector(), TestJson.Options);
        store.Save(new DeviceState("d1", store.ProtectToken("tok"), "Studio Bianchi", Tier.Pro, PlanSource.AssistanceContract, null, null));

        var device = new DeviceService(Client(new StubHandler(HttpStatusCode.Unauthorized)), store, TimeProvider.System, NullLogger<DeviceService>.Instance);
        await device.HeartbeatAsync(80, default);

        Assert.Null(device.Current);
    }
}

public class LocalApiTokenTests
{
    [Fact]
    public void Token_file_is_written_only_when_published()
    {
        using var dir = new TempDir();
        var paths = new DataPaths(Options.Create(new ShardControlOptions { DataDirectory = dir.Path }));
        File.WriteAllText(paths.UiToken, "token-del-servizio-gia-acceso");

        var token = new ShardControl.Service.Security.LocalApiToken(paths);
        // creato ma non pubblicato (es. porta occupata): il file resta quello del servizio acceso
        Assert.Equal("token-del-servizio-gia-acceso", File.ReadAllText(paths.UiToken));

        token.Publish();
        Assert.Equal(token.Value, File.ReadAllText(paths.UiToken));
        Assert.True(token.IsValid(token.Value));
        Assert.False(token.IsValid("token-del-servizio-gia-acceso"));
    }
}
