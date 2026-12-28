using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ShardControl.Contracts;

namespace ShardControl.Service.Cloud;

/// <summary>Le API di GestioPro non sono configurate o non rispondono.</summary>
public sealed class GestioProUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>GestioPro ha rifiutato il token del PC (revocato o non valido): il PC torna Base.</summary>
public sealed class DeviceRevokedException() : Exception("Il collegamento del PC a Shard non è più valido");

/// <summary>Il codice di attivazione non è valido, è già stato usato o è scaduto.</summary>
public sealed class ActivationRejectedException(string message) : Exception(message);

/// <summary>
/// Client delle API di GestioPro per Shard Control. L'app parla solo con queste API, mai con il database.
/// Contratto degli endpoint: docs/gestiopro-api.md.
/// </summary>
public sealed class GestioProClient(HttpClient http, IOptions<ShardControlOptions> options, JsonSerializerOptions json)
{
    private const string BasePath = "api/v1/shard-control/devices/";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Value.GestioProBaseUrl);

    public async Task<DeviceActivationResponse> ActivateAsync(DeviceActivationRequest request, CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Post, "activate", null, request, ct);
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Conflict or HttpStatusCode.Gone)
            throw new ActivationRejectedException("Codice non valido, già usato o scaduto: chiedine uno nuovo a Shard");
        await EnsureSuccess(response);
        return await response.Content.ReadFromJsonAsync<DeviceActivationResponse>(json, ct)
               ?? throw new GestioProUnavailableException("Risposta di attivazione vuota");
    }

    public async Task<HeartbeatResponse> HeartbeatAsync(string deviceToken, HeartbeatRequest request, CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Post, "heartbeat", deviceToken, request, ct);
        await EnsureSuccess(response);
        return await response.Content.ReadFromJsonAsync<HeartbeatResponse>(json, ct)
               ?? throw new GestioProUnavailableException("Risposta al segnale vuota");
    }

    /// <summary>Null se per questo PC non c'è niente (versione Base).</summary>
    public async Task<ShardStats?> StatsAsync(string deviceToken, CancellationToken ct)
    {
        using var response = await SendAsync<object?>(HttpMethod.Get, "stats", deviceToken, null, ct);
        await EnsureSuccess(response);
        return response.StatusCode == HttpStatusCode.NoContent ? null : await response.Content.ReadFromJsonAsync<ShardStats>(json, ct);
    }

    public async Task ReportEmergencyAsync(string deviceToken, EmergencyReportRequest request, CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Post, "emergency", deviceToken, request, ct);
        await EnsureSuccess(response);
    }

    public async Task UploadCheckupAsync(string deviceToken, CheckupReport report, CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Post, "checkups", deviceToken, report, ct);
        await EnsureSuccess(response);
    }

    private async Task<HttpResponseMessage> SendAsync<T>(HttpMethod method, string path, string? deviceToken, T body, CancellationToken ct)
    {
        if (!IsConfigured)
            throw new GestioProUnavailableException("Il collegamento a Shard non è configurato su questo PC");

        var baseUri = new Uri(options.Value.GestioProBaseUrl!.TrimEnd('/') + "/");
        using var request = new HttpRequestMessage(method, new Uri(baseUri, BasePath + path))
        {
            Content = body is null ? null : JsonContent.Create(body, options: json),
        };
        if (deviceToken is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Device", deviceToken);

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

    private static Task EnsureSuccess(HttpResponseMessage response)
    {
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new DeviceRevokedException();
        if (!response.IsSuccessStatusCode)
            throw new GestioProUnavailableException($"Shard ha risposto con un errore ({(int)response.StatusCode})");
        return Task.CompletedTask;
    }
}
