using ShardControl.Contracts;

namespace ShardControl.Checks;

/// <summary>Esito grezzo di un giro di controlli, prima del calcolo del punteggio.</summary>
public sealed record CheckRun(string MachineName, string OsDescription, IReadOnlyList<CheckResult> Checks);

/// <summary>Esegue tutti i controlli del check-up.</summary>
public interface ICheckSource
{
    /// <summary>Vero se i risultati sono dati di prova (fuori da Windows).</summary>
    bool IsSampleData { get; }

    Task<CheckRun> RunAllAsync(CancellationToken ct);
}

/// <summary>Esegue le correzioni che spettano al servizio.</summary>
public interface IFixService
{
    Task<FixResult> ApplyAsync(string fixId, CancellationToken ct);
}

/// <summary>Avvia e segue le scansioni di Microsoft Defender.</summary>
public interface IScanService
{
    ScanState Current { get; }

    /// <summary>Avvia una scansione in background. Restituisce falso se ce n'è già una in corso.</summary>
    bool TryStart(ScanType type);
}

/// <summary>Hardware, salute e minacce del PC: letture in sola lettura.</summary>
public interface IInsightSource
{
    bool IsSampleData { get; }

    Task<HardwareInventory> ReadHardwareAsync(CancellationToken ct);

    Task<LiveHealth> ReadLiveAsync(CancellationToken ct);

    Task<StabilityReport> ReadStabilityAsync(int days, CancellationToken ct);

    /// <summary>Minacce rilevate da Defender (storico di Windows, di solito 30-90 giorni).</summary>
    Task<IReadOnlyList<ThreatDetection>> ReadThreatsAsync(CancellationToken ct);

    /// <summary>Spazio usato sul disco di sistema, in byte (usato, totale).</summary>
    (long Used, long Total)? ReadSystemDrive();
}

/// <summary>
/// Pulsante di emergenza: scollega il PC dalla rete disattivando le schede di rete fisiche, e le riattiva.
/// Comandi fissi nel codice, come le correzioni.
/// </summary>
public interface INetworkIsolation
{
    /// <summary>Disattiva le schede attive e restituisce i loro nomi (per riattivare solo quelle).</summary>
    Task<IReadOnlyList<string>> IsolateAsync(CancellationToken ct);

    Task<bool> RestoreAsync(IReadOnlyList<string> adapters, CancellationToken ct);
}
