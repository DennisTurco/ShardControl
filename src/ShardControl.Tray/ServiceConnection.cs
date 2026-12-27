using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ShardControl.Contracts;

namespace ShardControl.Tray;

/// <summary>Collegamento alle API locali del servizio (127.0.0.1) con il token letto da ProgramData.</summary>
internal sealed class ServiceConnection : IDisposable
{
    public const int Port = 47821;
    public static readonly Uri BaseUri = new($"http://127.0.0.1:{Port}/");
    public const string TokenHeader = "X-ShardControl-Token";

    private static readonly string TokenFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Shard", "ShardControl", "ui-token");

    private static readonly JsonSerializerOptions Json = CreateJson();
    private readonly HttpClient http = new() { BaseAddress = BaseUri, Timeout = TimeSpan.FromSeconds(10) };

    /// <summary>Il token cambia a ogni avvio del servizio: si rilegge ogni volta.</summary>
    public static string? ReadToken()
    {
        try { return File.Exists(TokenFile) ? File.ReadAllText(TokenFile).Trim() : null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    public async Task<AppStatus?> GetStatusAsync(CancellationToken ct)
    {
        var token = ReadToken();
        if (token is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/status");
        request.Headers.Add(TokenHeader, token);
        try
        {
            using var response = await http.SendAsync(request, ct);
            return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<AppStatus>(Json, ct) : null;
        }
        catch (HttpRequestException) { return null; }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return null; }
    }

    public void Dispose() => http.Dispose();

    private static JsonSerializerOptions CreateJson()
    {
        var o = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        o.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return o;
    }
}
