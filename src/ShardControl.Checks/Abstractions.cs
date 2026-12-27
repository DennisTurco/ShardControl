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
