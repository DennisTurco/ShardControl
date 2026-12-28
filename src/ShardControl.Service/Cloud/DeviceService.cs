using System.Text.RegularExpressions;
using ShardControl.Contracts;
using ShardControl.Service.Storage;

namespace ShardControl.Service.Cloud;

/// <summary>
/// Collegamento del PC a Shard: attivazione con il codice, segnale periodico, invio dei check-up.
/// Senza collegamento il PC resta nella versione Base e non invia niente.
/// </summary>
public sealed partial class DeviceService(
    GestioProClient client,
    DeviceStateStore store,
    TimeProvider time,
    ILogger<DeviceService> logger)
{
    public static string AppVersion { get; } =
        typeof(DeviceService).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    [GeneratedRegex("^SHRD-[A-Z0-9]{4}-[A-Z0-9]{4}$")]
    private static partial Regex CodeFormat();

    private sealed record CachedStats(string DeviceId, ShardStats? Value, DateTimeOffset ValidUntil);
    private CachedStats? shardStats;

    public bool IsConfigured => client.IsConfigured;

    public DeviceState? Current => store.Load();

    /// <summary>Normalizza il codice ("shrd 7kq2 m9xa" → "SHRD-7KQ2-M9XA") e dice se il formato è valido.</summary>
    public static bool TryNormalizeCode(string? input, out string code)
    {
        var compact = new string((input ?? "").ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
        code = compact.Length == 12 && compact.StartsWith("SHRD") ? $"{compact[..4]}-{compact[4..8]}-{compact[8..]}" : "";
        return CodeFormat().IsMatch(code);
    }

    public async Task<DeviceState> ActivateAsync(string code, string machineName, string osDescription, CancellationToken ct)
    {
        var response = await client.ActivateAsync(new DeviceActivationRequest(code, machineName, osDescription, AppVersion), ct);
        var state = new DeviceState(
            response.DeviceId,
            store.ProtectToken(response.Token),
            response.CustomerName,
            response.Tier,
            response.PlanSource,
            response.PlanUntil,
            time.GetUtcNow());
        store.Save(state);
        logger.LogInformation("PC attivato per {Customer} ({Tier})", state.CustomerName, state.Tier);
        return state;
    }

    /// <summary>Scollega il PC: torna Base, lo storico locale resta.</summary>
    public void Deactivate() => store.Clear();

    public async Task HeartbeatAsync(int? lastScore, CancellationToken ct)
    {
        if (Current is not { } state) return;
        try
        {
            var response = await client.HeartbeatAsync(store.Token(state), new HeartbeatRequest(AppVersion, lastScore), ct);
            store.Save(state with
            {
                Tier = response.Tier,
                PlanSource = response.PlanSource,
                PlanUntil = response.PlanUntil,
                CustomerName = response.CustomerName ?? state.CustomerName,
                WarrantyUntil = response.WarrantyUntil,
                WarrantyProvider = response.WarrantyProvider,
                LastSync = time.GetUtcNow(),
            });
        }
        catch (DeviceRevokedException)
        {
            // contratto scaduto o PC revocato da Shard: si torna Base senza perdere lo storico
            logger.LogWarning("Collegamento revocato da Shard: il PC torna alla versione Base");
            Deactivate();
        }
    }

    /// <summary>Statistiche che arrivano da Shard (Pro e VIP), tenute un'ora. Null se non ci sono o se Shard non risponde.</summary>
    public async Task<ShardStats?> ShardStatsAsync(CancellationToken ct)
    {
        if (Current is not { } state || state.Tier == Tier.Base || !IsConfigured) return null;
        var now = time.GetUtcNow();
        var cached = shardStats?.DeviceId == state.DeviceId ? shardStats : null;
        if (cached is not null && now < cached.ValidUntil) return cached.Value;
        try
        {
            var value = await client.StatsAsync(store.Token(state), ct);
            shardStats = new(state.DeviceId, value, now.AddHours(1));
            return value;
        }
        catch (DeviceRevokedException)
        {
            Deactivate();
            return null;
        }
        catch (GestioProUnavailableException ex)
        {
            // restano gli ultimi valori ricevuti; si riprova tra poco, senza far aspettare la pagina ogni volta
            logger.LogInformation("Statistiche di Shard non disponibili: {Reason}", ex.Message);
            shardStats = new(state.DeviceId, cached?.Value, now.AddMinutes(2));
            return cached?.Value;
        }
    }

    /// <summary>Avvisa Shard dell'emergenza. Vero se l'avviso è arrivato (solo PC collegati).</summary>
    public async Task<bool> ReportEmergencyAsync(int? lastScore, CancellationToken ct)
    {
        if (Current is not { } state || !IsConfigured) return false;
        try
        {
            await client.ReportEmergencyAsync(store.Token(state), new EmergencyReportRequest(lastScore, null), ct);
            return true;
        }
        catch (Exception ex) when (ex is GestioProUnavailableException or DeviceRevokedException or OperationCanceledException)
        {
            logger.LogWarning("Avviso di emergenza a Shard non inviato: {Reason}", ex.Message);
            return false;
        }
    }

    public async Task UploadAsync(CheckupReport report, CancellationToken ct)
    {
        if (Current is not { } state || state.Tier == Tier.Base) return;
        try
        {
            await client.UploadCheckupAsync(store.Token(state), report, ct);
            store.Save(state with { LastSync = time.GetUtcNow() });
        }
        catch (DeviceRevokedException)
        {
            Deactivate();
        }
        catch (GestioProUnavailableException ex)
        {
            // si riprova al prossimo check-up
            logger.LogInformation("Invio del check-up rimandato: {Reason}", ex.Message);
        }
    }
}
