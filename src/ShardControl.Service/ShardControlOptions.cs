namespace ShardControl.Service;

/// <summary>Configurazione del servizio (sezione "ShardControl" di appsettings.json).</summary>
public sealed class ShardControlOptions
{
    public const string Section = "ShardControl";

    /// <summary>Porta locale delle API per l'interfaccia. Ascolta solo su 127.0.0.1.</summary>
    public int Port { get; set; } = 47821;

    /// <summary>Cartella dei dati. Vuota = predefinita (ProgramData su Windows, ~/.local/share su Linux).</summary>
    public string? DataDirectory { get; set; }

    /// <summary>Usa il PC finto con dati di prova. Sempre attivo fuori da Windows.</summary>
    public bool UseSampleData { get; set; }

    /// <summary>Indirizzo delle API di GestioPro, es. https://gestiopro.shardpc.it. Vuoto = solo versione Base.</summary>
    public string? GestioProBaseUrl { get; set; }

    /// <summary>
    /// Solo sviluppo: usa un GestioPro finto in memoria (codici SHRD-TEST-…, utenti di prova dell'area cliente).
    /// Ignorato fuori dall'ambiente Development.
    /// </summary>
    public bool FakeGestioPro { get; set; }

    /// <summary>Ogni quante ore fare il check-up automatico.</summary>
    public double CheckupIntervalHours { get; set; } = 4;

    /// <summary>Ogni quanti minuti mandare il segnale a Shard (solo PC attivati).</summary>
    public double HeartbeatIntervalMinutes { get; set; } = 15;

    /// <summary>Mesi di storico conservati sul PC.</summary>
    public int HistoryMonths { get; set; } = 13;

    /// <summary>Origini ammesse per l'interfaccia in sviluppo (server Vite).</summary>
    public string[] DevCorsOrigins { get; set; } = ["http://localhost:5173", "http://127.0.0.1:5173"];
}
