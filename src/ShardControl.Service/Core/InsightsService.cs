using System.Globalization;
using ShardControl.Checks;
using ShardControl.Contracts;
using ShardControl.Service.Cloud;
using ShardControl.Service.Storage;

namespace ShardControl.Service.Core;

/// <summary>
/// Hardware, salute, statistiche ed eventi del PC. Raccoglie i dati ogni 15 minuti (<see cref="CollectAsync"/>)
/// e trasforma in eventi quello che succede: minacce, correzioni, scansioni, spegnimenti, cali dello score.
/// </summary>
public sealed class InsightsService(
    IInsightSource source,
    InsightsStore store,
    HistoryStore history,
    IScanService scans,
    DeviceService device,
    TimeProvider time,
    ILogger<InsightsService> logger)
{
    /// <summary>Consumo stimato di un PC fisso acceso (W): serve solo per la stima dell'energia.</summary>
    public const double EstimatedWatts = 40;

    private readonly SemaphoreSlim collecting = new(1, 1);
    private (HardwareInventory Value, DateTimeOffset At)? hardware;
    private (StabilityReport Value, DateTimeOffset At)? stability;

    private bool IsPro => device.Current?.Tier is Tier.Pro or Tier.Vip;
    private DateOnly Today => DateOnly.FromDateTime(time.GetLocalNow().DateTime);

    public async Task<HardwareInventory> HardwareAsync(CancellationToken ct)
    {
        if (hardware is not { } h || time.GetUtcNow() - h.At >= TimeSpan.FromHours(1))
            hardware = h = (await source.ReadHardwareAsync(ct), time.GetUtcNow());
        // la garanzia arriva da GestioPro con il segnale: si aggiunge ogni volta, fuori dalla copia tenuta un'ora
        var linked = device.Current;
        return h.Value with { WarrantyUntil = linked?.WarrantyUntil, WarrantyProvider = linked?.WarrantyProvider };
    }

    public Task<LiveHealth> LiveAsync(CancellationToken ct) => source.ReadLiveAsync(ct);

    public async Task<StabilityReport> StabilityAsync(CancellationToken ct)
    {
        if (stability is { } s && time.GetUtcNow() - s.At < TimeSpan.FromMinutes(10)) return s.Value;
        var value = await source.ReadStabilityAsync(30, ct);
        stability = (value, time.GetUtcNow());
        return value;
    }

    public IReadOnlyList<CpuPoint> CpuLastWeek() => store.CpuHourly(time.GetUtcNow().AddDays(-7));

    public IReadOnlyList<SecurityEvent> Events()
    {
        RecordScanIfFinished();
        return store.Events(200);
    }

    // ── statistiche ──

    public StatsReport Stats()
    {
        var today = Today;
        var firstMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(-11);
        var months = Enumerable.Range(0, 12).Select(i => firstMonth.AddMonths(i)).ToList();
        static string Key(DateOnly d) => d.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        static string KeyOf(DateTimeOffset d) => d.LocalDateTime.ToString("yyyy-MM", CultureInfo.InvariantCulture);

        var since = new DateTimeOffset(firstMonth.ToDateTime(TimeOnly.MinValue));
        var scores = history.Scores(since);
        var events = store.Events(5000, since);
        var daily = store.Daily(firstMonth);

        List<MonthValue> ByMonth(Func<string, double?> value) => months.Select(m => new MonthValue(Key(m), value(Key(m)))).ToList();

        var scoreByMonth = ByMonth(k => scores.Where(s => KeyOf(s.CreatedAt) == k).Select(s => (double)s.Score).DefaultIfEmpty(double.NaN).Average() is var v && !double.IsNaN(v) ? Math.Round(v) : null);
        var threats = events.Where(e => e.Kind == "threat").ToList();
        var threatsByMonth = ByMonth(k => threats.Count(e => KeyOf(e.At) == k));
        var diskByMonth = ByMonth(k => daily.Where(d => Key(d.Day) == k && d.DiskUsedGb is not null).Select(d => d.DiskUsedGb).LastOrDefault() is double gb ? Math.Round(gb) : null);
        var bootByMonth = ByMonth(k => daily.Where(d => Key(d.Day) == k && d.BootSeconds is not null).Select(d => (double)d.BootSeconds!.Value).DefaultIfEmpty(double.NaN).Average() is var b && !double.IsNaN(b) ? Math.Round(b) : null);
        var energyByMonth = ByMonth(k => daily.Where(d => Key(d.Day) == k).Sum(d => d.OnHours) is var hours && hours > 0 ? Math.Round(hours * EstimatedWatts / 1000, 1) : null);

        var lastMonthDays = daily.Where(d => d.Day > today.AddDays(-30) && d.OnHours > 0).ToList();
        var diskTotal = daily.LastOrDefault(d => d.DiskTotalGb is not null)?.DiskTotalGb;

        return new StatsReport(
            ThreatsBlocked: threats.Count(e => e.Severity != "crit"),
            ScoreChange: scores.Count > 1 ? scores[^1].Score - scores[0].Score : 0,
            Checkups: scores.Count,
            FixesApplied: events.Where(e => e.Kind == "fix").Sum(e => Math.Max(1, e.Steps.Count(s => s.Severity == "ok"))),
            Scans: events.Count(e => e.Kind == "scan"),
            CurrentScore: scores.Count > 0 ? scores[^1].Score : null,
            ScoreByMonth: scoreByMonth,
            ThreatsByMonth: threatsByMonth,
            DiskUsedGbByMonth: diskByMonth,
            DiskTotalGb: diskTotal is null ? null : Math.Round(diskTotal.Value),
            DiskFullEstimate: DiskFullEstimate(daily, diskTotal, today),
            BootSecondsByMonth: bootByMonth,
            EnergyKwhByMonth: energyByMonth,
            OnHoursPerDay: lastMonthDays.Count > 0 ? Math.Round(lastMonthDays.Average(d => d.OnHours), 1) : null,
            IsSampleData: source.IsSampleData);
    }

    /// <summary>Retta sugli ultimi 120 giorni: quando il disco sarà pieno, se succede entro 5 anni.</summary>
    internal static DateOnly? DiskFullEstimate(IReadOnlyList<DailyMetrics> daily, double? total, DateOnly today)
    {
        var points = daily.Where(d => d.DiskUsedGb is not null && d.Day > today.AddDays(-120))
            .Select(d => (X: (double)(d.Day.DayNumber - today.DayNumber), Y: d.DiskUsedGb!.Value)).ToList();
        if (total is null || points.Count < 14) return null;
        var mx = points.Average(p => p.X);
        var my = points.Average(p => p.Y);
        var den = points.Sum(p => (p.X - mx) * (p.X - mx));
        if (den <= 0) return null;
        var slope = points.Sum(p => (p.X - mx) * (p.Y - my)) / den; // GB al giorno
        if (slope < 0.01) return null;
        var days = (total.Value - points[^1].Y) / slope;
        return days is > 0 and < 365 * 5 ? today.AddDays((int)days) : null;
    }

    // ── raccolta periodica ──

    public async Task CollectAsync(TimeSpan interval, CancellationToken ct)
    {
        await collecting.WaitAsync(ct);
        try
        {
            var now = time.GetUtcNow();
            var live = await source.ReadLiveAsync(ct);
            if (live.CpuLoadPercent is int cpu) store.AddCpuSample(now, cpu, live.RamUsedPercent);

            var drive = source.ReadSystemDrive();
            int? boot = null;
            if (store.Get("boot_day") != Today.ToString("O"))
            {
                // il tempo di avvio cambia solo dopo un riavvio: basta leggerlo una volta al giorno
                boot = (await source.ReadStabilityAsync(1, ct)).AverageBootSeconds;
                store.Set("boot_day", Today.ToString("O"));
            }
            store.UpsertDaily(Today, drive is { } d ? d.Used / 1e9 : null, drive is { } t ? t.Total / 1e9 : null, boot, interval.TotalHours);

            await SyncThreatsAsync(ct);
            await SyncShutdownsAsync(ct);
            RecordScanIfFinished();
            store.Prune(now, 13);
        }
        finally
        {
            collecting.Release();
        }
    }

    private async Task SyncThreatsAsync(CancellationToken ct)
    {
        foreach (var t in await source.ReadThreatsAsync(ct))
        {
            var what = t.Resource ?? t.ThreatName;
            var steps = new List<EventStep>
            {
                new(t.DetectedAt, "crit", $"Rilevato \"{what}\"", t.ThreatName),
                t.ActionSuccess
                    ? new(t.DetectedAt, "ok", "Microsoft Defender lo blocca", "Messo in quarantena prima che potesse fare danni")
                    : new(t.DetectedAt, "crit", "Microsoft Defender non è riuscito a bloccarlo", "Fai una scansione completa o chiama Shard"),
            };
            if (IsPro && time.GetUtcNow() - t.DetectedAt < TimeSpan.FromDays(1))
                steps.Add(new(time.GetUtcNow(), "info", "Segnalato a Shard", "La minaccia arriva a Shard con il check-up del PC", ByShard: true));
            store.AddEvent($"threat:{t.Id}", t.DetectedAt, "threat", t.ActionSuccess ? "warn" : "crit",
                t.ActionSuccess ? "Minaccia bloccata" : "Minaccia non bloccata", $"{t.ThreatName}{(t.Resource is null ? "" : $" · {t.Resource}")}", steps);
        }
    }

    private async Task SyncShutdownsAsync(CancellationToken ct)
    {
        foreach (var at in (await StabilityAsync(ct)).UnexpectedShutdowns)
            store.AddEvent($"shutdown:{at.UtcTicks}", at, "shutdown", "warn", "Spegnimento improvviso", "Il PC si è spento senza passare da Windows",
                [new(at, "warn", "Il PC si spegne all'improvviso", "Possibile mancanza di corrente o blocco del PC"),
                 new(at, "info", "Al riavvio Windows lo registra", "Se succede spesso può essere l'alimentatore o il surriscaldamento")]);
    }

    // ── eventi dalle azioni dell'utente ──

    public void RecordScanIfFinished()
    {
        var s = scans.Current;
        if (s.Running || s.FinishedAt is not { } end || s.StartedAt is not { } start) return;
        var kind = s.Type switch { ScanType.Full => "completa", ScanType.Deep => "approfondita", _ => "rapida" };
        var found = s.ThreatsFound ?? 0;
        var toCheck = (s.DeepChecks ?? []).Where(c => c.Status is CheckStatus.Warning or CheckStatus.Critical).ToList();
        store.AddEvent($"scan:{start.UtcTicks}", end, "scan", found > 0 || toCheck.Count > 0 ? "warn" : "ok", $"Scansione {kind} terminata",
            (s.Message ?? "") + (toCheck.Count > 0 ? $" · {toCheck.Count} punti da controllare" : ""),
            [new(start, "info", $"Scansione {kind} avviata", "Microsoft Defender controlla i file del PC"),
             new(end, found > 0 ? "warn" : "ok", s.Message ?? "Scansione terminata", found > 0 ? "Le minacce sono state messe in quarantena" : toCheck.Count > 0 ? "Restano dei punti da controllare" : "Il PC è pulito"),
             .. toCheck.Select(c => new EventStep(end, c.Status == CheckStatus.Critical ? "crit" : "warn", c.Title, c.Detail))]);
    }

    public void RecordFixes(int scoreBefore, int scoreAfter, IReadOnlyList<FixResult> fixes)
    {
        var applied = fixes.Where(f => f.Success && f.OpenUri is null).ToList();
        if (applied.Count == 0) return;
        var now = time.GetUtcNow();
        var steps = applied.Select(f => new EventStep(now, "ok", f.Message, "Correzione automatica di Shard Control")).ToList();
        steps.Add(new(now, scoreAfter >= scoreBefore ? "ok" : "warn", $"Shard Score da {scoreBefore} a {scoreAfter}", "Check-up rifatto subito dopo le correzioni"));
        store.AddEvent($"fix:{now.UtcTicks}", now, "fix", "ok", applied.Count == 1 ? "Correzione applicata" : $"{applied.Count} correzioni applicate",
            string.Join(" · ", applied.Select(f => f.Message)), steps);
    }

    /// <summary>Un calo di almeno 10 punti diventa un evento, con i controlli che non vanno.</summary>
    public void RecordCheckup(CheckupReport report)
    {
        var previous = store.Get("last_score") is { } p ? int.Parse(p, CultureInfo.InvariantCulture) : (int?)null;
        store.Set("last_score", report.Score.ToString(CultureInfo.InvariantCulture));
        if (previous is not int before || before - report.Score < 10) return;
        var failing = report.Checks.Where(c => c.Status is CheckStatus.Warning or CheckStatus.Critical).Select(c => c.Title).ToList();
        store.AddEvent($"drop:{report.CreatedAt.UtcTicks}", report.CreatedAt, "scoreDrop", report.Score < 60 ? "crit" : "warn", "Lo Shard Score è sceso",
            $"Da {before} a {report.Score}",
            [new(report.CreatedAt, "warn", $"Shard Score da {before} a {report.Score}", failing.Count > 0 ? string.Join(" · ", failing) : "Controlla la panoramica"),
             new(report.CreatedAt, "info", "Le correzioni sono nella panoramica", "Molte si fanno con un clic")]);
    }

    // ── dati di prova ──

    /// <summary>Solo col PC di prova: 12 mesi di storico finto, così statistiche ed eventi hanno qualcosa da mostrare.</summary>
    public void SeedSampleHistory(string machineName, string osDescription)
    {
        if (!source.IsSampleData || store.Get("sample_seeded") is not null) return;
        var now = time.GetUtcNow();
        var today = Today;
        var rnd = new Random(7);

        for (var i = 365; i >= 1; i--)
        {
            var day = today.AddDays(-i);
            var weekend = day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            // stesse unità della lettura vera (GB decimali): il PC di prova ha 476 GiB, cioè circa 511 GB
            var used = 268 + 72 * (1 - i / 365.0) + rnd.NextDouble() * 2;
            int? boot = weekend ? null : (i > 110 ? 47 + rnd.Next(0, 6) : 27 + rnd.Next(0, 4));
            store.UpsertDaily(day, used, 511, boot, weekend ? 24 : 21 + rnd.Next(0, 3));
        }
        for (var h = 24 * 7; h >= 1; h--)
        {
            var at = now.AddHours(-h);
            var hour = at.ToLocalTime().Hour;
            var busy = hour is >= 8 and < 19 && at.ToLocalTime().DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
            for (var k = 0; k < 4; k++)
                store.AddCpuSample(at.AddMinutes(k * 15), busy ? 15 + rnd.Next(0, 35) + (k == 2 ? rnd.Next(0, 40) : 0) : 2 + rnd.Next(0, 7), 45 + rnd.Next(0, 20));
        }

        int[] monthly = [52, 55, 58, 61, 57, 66, 72, 70, 71, 74, 72];
        for (var m = 0; m < monthly.Length; m++)
        {
            var monthStart = now.AddMonths(m - 11);
            for (var k = 0; k < 6; k++)
                history.Add(new CheckupReport(monthStart.AddDays(k * 4 + 1), machineName, osDescription, Math.Clamp(monthly[m] + rnd.Next(-3, 4), 0, 100), [], IsSampleData: true));
        }

        var fixAt = now.AddMonths(-5).AddDays(3);
        store.AddEvent("sample:fix", fixAt, "fix", "ok", "2 correzioni applicate", "Firewall attivato su tutte le reti · Firme antivirus aggiornate",
            [new(fixAt, "ok", "Firewall attivato su tutte le reti", "Correzione automatica di Shard Control"),
             new(fixAt, "ok", "Firme antivirus aggiornate", "Correzione automatica di Shard Control"),
             new(fixAt, "ok", "Shard Score da 61 a 72", "Check-up rifatto subito dopo le correzioni")]);
        var dropAt = now.AddMonths(-7).AddDays(10);
        store.AddEvent("sample:drop", dropAt, "scoreDrop", "warn", "Lo Shard Score è sceso", "Da 70 a 57",
            [new(dropAt, "warn", "Shard Score da 70 a 57", "Aggiornamenti di Windows · Firme antivirus"),
             new(dropAt, "info", "Le correzioni sono nella panoramica", "Molte si fanno con un clic")]);
        foreach (var (days, kind) in new[] { (75, "completa"), (40, "rapida"), (12, "rapida") })
        {
            var at = now.AddDays(-days);
            store.AddEvent($"sample:scan:{days}", at, "scan", "ok", $"Scansione {kind} terminata", "Nessuna minaccia trovata",
                [new(at.AddMinutes(kind == "completa" ? -48 : -4), "info", $"Scansione {kind} avviata", "Microsoft Defender controlla i file del PC"),
                 new(at, "ok", "Nessuna minaccia trovata", "Il PC è pulito")]);
        }
        store.Set("sample_seeded", now.ToString("O"));
        logger.LogInformation("Storico di prova di 12 mesi creato per statistiche ed eventi");
    }
}
