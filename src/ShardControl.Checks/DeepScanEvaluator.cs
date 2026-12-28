using ShardControl.Contracts;

namespace ShardControl.Checks;

/// <summary>Un programma che parte da solo e che non ha una firma valida (quelli firmati si contano soltanto).</summary>
/// <param name="Kind">"autostart", "service", "driver" o "task".</param>
/// <param name="Signature">Stato della firma di Windows (es. "NotSigned", "HashMismatch") oppure "Script".</param>
/// <param name="SystemName">Ha lo stesso nome di un file di Windows ma sta in un'altra cartella.</param>
/// <param name="Sha256">Impronta del file, solo se non è firmato.</param>
public sealed record StartupItem(string Kind, string Name, string Source, string Path, string Signature, bool SystemName = false, string? Command = null, string? Sha256 = null);

public sealed record StartupCounts(int Autostart, int Service, int Driver, int Task);

/// <summary>Porta aperta verso la rete e programma che la usa.</summary>
public sealed record ListeningPort(int Port, string? Process);

/// <summary>Dati della scansione approfondita, letti in una volta sola. Null = non leggibile.</summary>
public sealed record DeepSnapshot(
    StartupCounts Counts,
    IReadOnlyList<StartupItem> Items,
    IReadOnlyList<ListeningPort> Ports,
    bool? Smb1,
    bool? RemoteDesktop,
    bool? RemoteDesktopNla);

/// <summary>
/// Regole della scansione approfondita: quello che l'antivirus non segnala ma che va guardato.
/// "Non firmato" non vuol dire virus: molti programmi piccoli non lo sono, quindi i testi invitano a controllare.
/// </summary>
public static class DeepScanEvaluator
{
    /// <summary>Oltre questo numero i programmi non firmati in avvio si riassumono in una riga.</summary>
    internal const int MaxListed = 8;

    private static readonly FixOption OpenStartup = new("startup.open", "Apri App di avvio", FixKind.OpenUri, "ms-settings:startupapps");
    private static readonly HashSet<string> SystemProcesses = new(StringComparer.OrdinalIgnoreCase)
        { "System", "svchost", "lsass", "wininit", "services", "spoolsv", "vmms", "Idle" };
    private static readonly Dictionary<int, string> RiskyPorts = new() { [21] = "FTP", [23] = "Telnet", [5900] = "VNC" };

    public static CheckResult Unavailable { get; } =
        new("deep", "Controlli approfonditi", CheckStatus.Unavailable, "Non è stato possibile completarli su questo PC");

    public static IReadOnlyList<CheckResult> Evaluate(DeepSnapshot snapshot)
    {
        var s = snapshot with { Items = snapshot.Items.Where(i => !ShardPrograms.IsKnown(i.Sha256)).ToList() };
        return
        [
            .. Autostart(s),
            Group(s, "deep-services", "Servizi e driver", ["service", "driver"], $"{s.Counts.Service} servizi e {s.Counts.Driver} driver"),
            Group(s, "deep-tasks", "Attività pianificate", ["task"], $"{s.Counts.Task} attività"),
            RemoteAccess(s),
            Ports(s.Ports),
        ];
    }

    private static bool IsUnsigned(StartupItem i) => i.Signature is "NotSigned" or "HashMismatch" or "NotTrusted";
    private static bool IsTampered(StartupItem i) => i.Signature == "HashMismatch";
    private static bool InTemp(StartupItem i) => i.Path.Contains(@"\Temp\", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<CheckResult> Autostart(DeepSnapshot s)
    {
        const string id = "deep-autostart";
        var found = s.Items.Where(i => i.Kind == "autostart" && (IsUnsigned(i) || i.Signature == "Script"))
            .Select(i => (Item: i, Critical: IsTampered(i) || i.SystemName || InTemp(i)))
            .OrderByDescending(x => x.Critical).ToList();
        if (found.Count == 0)
            return [new(id, "Programmi in avvio automatico", CheckStatus.Ok, $"{s.Counts.Autostart} programmi, nessuno sospetto")];

        var rows = found.Take(MaxListed).Select((x, n) =>
        {
            var (i, critical) = x;
            var (title, why) = i switch
            {
                _ when IsTampered(i) => ("Programma modificato dopo la firma", "la firma non corrisponde al file"),
                { SystemName: true } => ("Programma con il nome di un file di Windows", "non è nella cartella di Windows e non ha una firma valida"),
                { Signature: "Script" } => ("Script in avvio automatico", "controlla di sapere che cos'è"),
                _ => ("Programma non firmato in avvio automatico", "controlla di conoscerlo"),
            };
            var what = i.Signature == "Script" ? i.Command ?? i.Path : i.Path;
            return new CheckResult($"{id}-{n}", $"{title}: {i.Name}", critical ? CheckStatus.Critical : CheckStatus.Warning,
                $"{what} · {i.Source} · {why}", Fix: OpenStartup);
        }).ToList();
        if (found.Count > MaxListed)
            rows.Add(new CheckResult($"{id}-more", $"Altri {found.Count - MaxListed} programmi da controllare in avvio", CheckStatus.Warning,
                string.Join(" · ", found.Skip(MaxListed).Select(x => x.Item.Name)), Fix: OpenStartup));
        return rows;
    }

    private static CheckResult Group(DeepSnapshot s, string id, string title, string[] kinds, string total)
    {
        var bad = s.Items.Where(i => kinds.Contains(i.Kind) && IsUnsigned(i)).DistinctBy(i => i.Path.ToLowerInvariant()).ToList();
        if (bad.Count == 0) return new(id, title, CheckStatus.Ok, $"{total}: nessun file senza firma");
        var names = string.Join(" · ", bad.Take(4).Select(i => $"{i.Name} ({i.Path})")) + (bad.Count > 4 ? $" · altri {bad.Count - 4}" : "");
        return new(id, title, bad.Any(i => IsTampered(i) || i.SystemName || InTemp(i)) ? CheckStatus.Critical : CheckStatus.Warning,
            $"{total}, {bad.Count} senza firma valida: {names}");
    }

    private static CheckResult RemoteAccess(DeepSnapshot s)
    {
        const string id = "deep-remote", title = "SMBv1 e Desktop remoto";
        if (s.Smb1 is null && s.RemoteDesktop is null) return new(id, title, CheckStatus.Unavailable, "Non è stato possibile controllarli");
        var problems = new List<string>();
        var critical = false;
        if (s.Smb1 == true) { problems.Add("SMBv1 attivo: è un protocollo vecchio, usato dai virus per diffondersi"); critical = true; }
        if (s.RemoteDesktop == true)
        {
            var noNla = s.RemoteDesktopNla == false;
            problems.Add(noNla ? "Desktop remoto attivo senza autenticazione a livello di rete" : "Desktop remoto attivo: spegnilo se non lo usi");
            critical |= noNla;
        }
        if (problems.Count > 0) return new(id, title, critical ? CheckStatus.Critical : CheckStatus.Warning, string.Join(" · ", problems));
        return new(id, title, CheckStatus.Ok, (s.Smb1, s.RemoteDesktop) switch
        {
            (null, _) => "Desktop remoto disattivato, SMBv1 non leggibile",
            (_, null) => "SMBv1 disattivato, Desktop remoto non leggibile",
            _ => "Entrambi disattivati",
        });
    }

    private static CheckResult Ports(IReadOnlyList<ListeningPort> ports)
    {
        const string id = "deep-ports", title = "Porte in ascolto";
        var risky = ports.Where(p => RiskyPorts.ContainsKey(p.Port)).DistinctBy(p => p.Port).ToList();
        if (risky.Count > 0)
            return new(id, title, CheckStatus.Warning, "Servizi poco sicuri raggiungibili dalla rete: " +
                string.Join(" · ", risky.Select(p => $"{RiskyPorts[p.Port]} ({p.Process ?? "programma sconosciuto"}, porta {p.Port})")));

        var programs = ports.Where(p => !string.IsNullOrEmpty(p.Process) && !SystemProcesses.Contains(p.Process))
            .GroupBy(p => p.Process!, StringComparer.OrdinalIgnoreCase)
            .Select(g => $"{g.Key} ({string.Join(", ", g.Select(p => p.Port).Distinct().Order())})").ToList();
        return programs.Count == 0
            ? new(id, title, CheckStatus.Ok, "Nessuna oltre a quelle di Windows")
            // il firewall può bloccarle comunque: è un'informazione, non un allarme
            : new(id, title, CheckStatus.Info, $"Programmi che aspettano collegamenti dalla rete, se il firewall li permette: {string.Join(" · ", programs)}");
    }
}
