using ShardControl.Checks;
using ShardControl.Contracts;
using ShardControl.Service.Cloud;
using ShardControl.Service.Storage;

namespace ShardControl.Service.Core;

/// <summary>
/// Pulsante di emergenza: avvisa Shard (prima, finché c'è la rete), scollega il PC dalla rete e avvia una
/// scansione rapida. "Ricollega la rete" riattiva solo le schede disattivate qui. Lo stato sopravvive ai riavvii.
/// </summary>
public sealed class EmergencyService(
    INetworkIsolation isolation,
    IScanService scans,
    DeviceService device,
    CheckupService checkups,
    InsightsStore store,
    TimeProvider time,
    ILogger<EmergencyService> logger)
{
    public const string ShardPhone = "+39 327 625 7535";
    private const string StateKey = "emergency";

    private sealed record Saved(DateTimeOffset Since, List<string> Adapters, bool Notified, long? EventId);

    private readonly SemaphoreSlim gate = new(1, 1);

    public EmergencyState Current => store.Get<Saved>(StateKey) is { } s
        ? new EmergencyState(true, s.Since, s.Notified, Message(s.Notified))
        : new EmergencyState(false, null, false, null);

    public async Task<EmergencyState> IsolateAsync(CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (store.Get<Saved>(StateKey) is not null) return Current;
            var now = time.GetUtcNow();

            // l'avviso parte prima di staccare la rete, con un tempo massimo: l'isolamento non aspetta Shard
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            var notified = await device.ReportEmergencyAsync(checkups.Latest?.Score, timeout.Token);

            var adapters = await isolation.IsolateAsync(ct);
            var scanStarted = scans.TryStart(ScanType.Quick);

            var steps = new List<EventStep>
            {
                new(now, "crit", "Pulsante di emergenza premuto", "Il PC potrebbe essere sotto attacco"),
                notified
                    ? new(now, "info", "Shard avvisata", "Con lo stato del PC: Shard ti chiamerà a breve", ByShard: true)
                    : new(now, "info", "Shard non avvisata in automatico", device.Current is null ? $"PC non collegato a Shard: chiama il {ShardPhone}" : $"Shard non raggiungibile: chiama il {ShardPhone}"),
                adapters.Count > 0
                    ? new(time.GetUtcNow(), "ok", "PC scollegato dalla rete", string.Join(", ", adapters))
                    : new(time.GetUtcNow(), "warn", "Nessuna scheda di rete scollegata", "Stacca il cavo di rete o spegni il Wi-Fi a mano"),
                new(time.GetUtcNow(), scanStarted ? "info" : "warn", scanStarted ? "Scansione rapida avviata" : "Scansione già in corso", "Non spegnere il PC"),
            };
            var eventId = store.AddEvent($"emergency:{now.UtcTicks}", now, "emergency", "crit", "Pulsante di emergenza", "PC isolato dalla rete", steps);
            store.Set(StateKey, new Saved(now, adapters.ToList(), notified, eventId));
            logger.LogWarning("Emergenza: PC isolato ({Adapters}), Shard avvisata: {Notified}", string.Join(", ", adapters), notified);
            return Current;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<EmergencyState> RestoreAsync(CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (store.Get<Saved>(StateKey) is not { } saved) return Current;
            var ok = await isolation.RestoreAsync(saved.Adapters, ct);
            if (saved.EventId is long id)
                store.AppendEventStep(id, ok
                    ? new EventStep(time.GetUtcNow(), "ok", "Rete ricollegata", "Il PC è di nuovo in rete")
                    : new EventStep(time.GetUtcNow(), "warn", "Rete non ricollegata", "Riattiva la rete dalle impostazioni di Windows o chiama Shard"),
                    ok ? "warn" : null);
            if (ok) store.Set<Saved>(StateKey, null);
            return Current with { Message = ok ? "Il PC è di nuovo collegato alla rete" : "Non è stato possibile ricollegare la rete: riprova o chiama Shard" };
        }
        finally
        {
            gate.Release();
        }
    }

    private static string Message(bool notified) =>
        (notified ? "Shard è stata avvisata con lo stato del PC e ti chiamerà a breve. " : $"Chiama Shard al {ShardPhone} o un tecnico di fiducia. ")
        + "La scansione rapida è in corso: non spegnere il PC.";
}
