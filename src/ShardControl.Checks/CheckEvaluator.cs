using ShardControl.Contracts;
using static ShardControl.Checks.CheckCatalog;

namespace ShardControl.Checks;

/// <summary>
/// Trasforma i dati letti dal PC nei risultati del check-up. È puro (nessun accesso al sistema),
/// così le regole si provano con i test anche fuori da Windows.
/// </summary>
public static class CheckEvaluator
{
    public static IReadOnlyList<CheckResult> Evaluate(MachineSnapshot s, DateOnly today)
    {
        var results = new List<CheckResult>
        {
            Antivirus(s.Defender, s.ThirdPartyAntivirus),
            Threats(s.Defender, s.ThirdPartyAntivirus),
            FirewallCheck(s.Firewall),
            Updates(s.Updates),
            RansomwareShieldCheck(s.Defender, s.ThirdPartyAntivirus),
            FullScanCheck(s.Defender, s.ThirdPartyAntivirus),
            DiskCheck(s.Disk),
            UacCheck(s.UacEnabled),
            Smb1Check(s.Smb1Enabled),
            WindowsSupportRule.Evaluate(s.OsBuild, today),
            BackupCheck(s.Backup),
        };
        return results;
    }

    private static bool ThirdParty(IReadOnlyList<string> others) => others.Count > 0;

    internal static CheckResult Antivirus(DefenderStatus? d, IReadOnlyList<string> others)
    {
        const string title = "Antivirus";
        if (ThirdParty(others))
            return new(CheckCatalog.Antivirus, title, CheckStatus.Info, $"Protezione gestita da {string.Join(", ", others)}");
        if (d is null)
            return new(CheckCatalog.Antivirus, title, CheckStatus.Unavailable, "Stato di Microsoft Defender non leggibile");
        if (!d.ServiceEnabled || !d.RealTimeProtection)
            return new(CheckCatalog.Antivirus, title, CheckStatus.Critical, "Protezione in tempo reale di Microsoft Defender spenta",
                Penalty.RealTimeProtectionOff);
        if (d.SignatureAgeDays > Threshold.SignatureMaxAgeDays)
            return new(CheckCatalog.Antivirus, title, CheckStatus.Warning, $"Firme antivirus vecchie di {d.SignatureAgeDays} giorni",
                Penalty.OldSignatures, new FixOption(Fixes.UpdateSignatures, "Aggiorna firme", FixKind.Service));
        var age = d.SignatureAgeDays == 0 ? "aggiornate oggi" : d.SignatureAgeDays == 1 ? "aggiornate ieri" : $"di {d.SignatureAgeDays} giorni fa";
        return new(CheckCatalog.Antivirus, title, CheckStatus.Ok, $"Microsoft Defender attivo · firme {age}");
    }

    internal static CheckResult Threats(DefenderStatus? d, IReadOnlyList<string> others)
    {
        const string title = "Minacce";
        if (ThirdParty(others) || d is null)
            return new(ActiveThreats, title, CheckStatus.Unavailable, "Gestite dall'antivirus installato");
        return d.ActiveThreats > 0
            ? new(ActiveThreats, title, CheckStatus.Critical,
                d.ActiveThreats == 1 ? "1 minaccia ancora attiva: avvia una scansione o chiedi assistenza" : $"{d.ActiveThreats} minacce ancora attive",
                Penalty.ActiveThreat, new FixOption(Fixes.StartFullScan, "Scansione completa", FixKind.Service))
            : new(ActiveThreats, title, CheckStatus.Ok, "Nessuna minaccia attiva");
    }

    internal static CheckResult FirewallCheck(IReadOnlyList<FirewallProfile>? profiles)
    {
        const string title = "Firewall";
        if (profiles is null || profiles.Count == 0)
            return new(Firewall, title, CheckStatus.Unavailable, "Stato del firewall non leggibile");
        var off = profiles.Where(p => !p.Enabled).Select(p => ProfileName(p.Name)).ToList();
        return off.Count == 0
            ? new(Firewall, title, CheckStatus.Ok, "Attivo su tutte le reti")
            : new(Firewall, title, CheckStatus.Critical, $"Spento sulla rete {string.Join(", ", off)}",
                Penalty.FirewallOff, new FixOption(Fixes.EnableFirewall, "Attiva", FixKind.Service));
    }

    private static string ProfileName(string name) => name.ToLowerInvariant() switch
    {
        "public" => "pubblica",
        "private" => "privata",
        "domain" => "di dominio",
        _ => name,
    };

    internal static CheckResult Updates(UpdateStatus? updates)
    {
        const string title = "Aggiornamenti di Windows";
        if (updates is null)
            return new(WindowsUpdate, title, CheckStatus.Unavailable, "Non è stato possibile controllare gli aggiornamenti");
        var pending = updates.Pending;
        if (updates.AwaitingRestart > 0)
        {
            var restart = updates.AwaitingRestart == 1
                ? "Riavvia il PC per completare 1 aggiornamento"
                : $"Riavvia il PC per completare {updates.AwaitingRestart} aggiornamenti";
            return new(WindowsUpdate, title, CheckStatus.Warning, pending > 0 ? $"{restart} · altri {pending} in attesa" : restart,
                pending > Threshold.MaxPendingUpdates ? Penalty.PendingUpdates : Penalty.RestartRequired,
                new FixOption(Fixes.OpenWindowsUpdate, "Apri Windows Update", FixKind.OpenUri, Fixes.WindowsUpdateUri));
        }
        if (pending == 0)
            return new(WindowsUpdate, title, CheckStatus.Ok, updates.Optional switch
            {
                0 => "Tutto aggiornato",
                1 => "Aggiornato · 1 aggiornamento facoltativo disponibile",
                var n => $"Aggiornato · {n} aggiornamenti facoltativi disponibili",
            });
        var fix = new FixOption(Fixes.OpenWindowsUpdate, "Aggiorna", FixKind.OpenUri, Fixes.WindowsUpdateUri);
        return pending > Threshold.MaxPendingUpdates
            ? new(WindowsUpdate, title, CheckStatus.Warning, $"{pending} aggiornamenti in attesa", Penalty.PendingUpdates, fix)
            : new(WindowsUpdate, title, CheckStatus.Ok, pending == 1 ? "1 aggiornamento in attesa" : $"{pending} aggiornamenti in attesa", 0, fix);
    }

    internal static CheckResult RansomwareShieldCheck(DefenderStatus? d, IReadOnlyList<string> others)
    {
        const string title = "Scudo anti-ransomware";
        if (ThirdParty(others))
            return new(RansomwareShield, title, CheckStatus.Unavailable, "Gestito dall'antivirus installato");
        if (d?.ControlledFolderAccess is null)
            return new(RansomwareShield, title, CheckStatus.Unavailable, "Stato non leggibile");
        return d.ControlledFolderAccess.Value
            ? new(RansomwareShield, title, CheckStatus.Ok, "Cartelle Documenti, Desktop e Immagini protette")
            : new(RansomwareShield, title, CheckStatus.Warning, "Accesso controllato alle cartelle spento",
                Penalty.RansomwareShieldOff, new FixOption(Fixes.EnableRansomwareShield, "Attiva", FixKind.Service));
    }

    internal static CheckResult FullScanCheck(DefenderStatus? d, IReadOnlyList<string> others)
    {
        const string title = "Scansione completa";
        if (ThirdParty(others) || d is null)
            return new(FullScan, title, CheckStatus.Unavailable, "Gestita dall'antivirus installato");
        var fix = new FixOption(Fixes.StartFullScan, "Avvia", FixKind.Service);
        return d.FullScanAgeDays switch
        {
            null => new(FullScan, title, CheckStatus.Warning, "Mai eseguita su questo PC", Penalty.NoRecentFullScan, fix),
            > Threshold.FullScanMaxAgeDays => new(FullScan, title, CheckStatus.Warning, $"L'ultima è di {d.FullScanAgeDays} giorni fa", Penalty.NoRecentFullScan, fix),
            0 => new(FullScan, title, CheckStatus.Ok, "Eseguita oggi"),
            1 => new(FullScan, title, CheckStatus.Ok, "Eseguita ieri"),
            _ => new(FullScan, title, CheckStatus.Ok, $"Eseguita {d.FullScanAgeDays} giorni fa"),
        };
    }

    internal static CheckResult DiskCheck(DiskStatus? disk)
    {
        const string title = "Disco";
        if (disk is null)
            return new(Disk, title, CheckStatus.Unavailable, "Stato del disco non leggibile");
        var free = $"{disk.FreePercent:0}% libero";
        if (disk.Health is "Unhealthy" or "Warning")
            return new(Disk, title, CheckStatus.Warning, $"Il disco segnala problemi di salute · {free}. Fai un backup e chiedi assistenza",
                Penalty.DiskUnhealthy);
        if (disk.FreePercent < Threshold.MinFreeSpacePercent)
            return new(Disk, title, CheckStatus.Warning, $"Spazio quasi esaurito · {free}", Penalty.LowDiskSpace,
                new FixOption(Fixes.OpenStorageSettings, "Libera spazio", FixKind.OpenUri, Fixes.StorageSettingsUri));
        return new(Disk, title, CheckStatus.Ok, disk.Health is null ? free : $"Sano · {free}");
    }

    internal static CheckResult UacCheck(bool? enabled) => enabled switch
    {
        null => new(Uac, "Controllo account utente", CheckStatus.Unavailable, "Stato non leggibile"),
        true => new(Uac, "Controllo account utente", CheckStatus.Ok, "Attivo"),
        false => new(Uac, "Controllo account utente", CheckStatus.Warning,
            "Spento: i programmi possono modificare il PC senza chiedere", Penalty.UacOff),
    };

    internal static CheckResult Smb1Check(bool? enabled) => enabled switch
    {
        null => new(Smb1, "Protocollo SMBv1", CheckStatus.Unavailable, "Stato non leggibile"),
        false => new(Smb1, "Protocollo SMBv1", CheckStatus.Ok, "Disattivato"),
        true => new(Smb1, "Protocollo SMBv1", CheckStatus.Warning,
            "Attivo: è un vecchio protocollo di condivisione usato dai ransomware", Penalty.Smb1On),
    };

    /// <summary>
    /// Backup Manager registra i backup falliti ma non quelli che non riescono nemmeno a partire (es. disco
    /// scollegato): per questo si guarda il ritardo sull'ultimo riuscito, non l'esito dell'ultimo tentativo.
    /// </summary>
    internal static CheckResult BackupCheck(BackupStatus? b)
    {
        const string title = "Backup";
        if (b is null)
            return new(Backup, title, CheckStatus.Unavailable, "Backup Manager non rilevato su questo PC");
        if (b.Jobs is null)
            return new(Backup, title, CheckStatus.Unavailable, "Dati di Backup Manager non leggibili");
        if (b.Jobs.Count == 0)
            return new(Backup, title, CheckStatus.Info, "Backup Manager installato, ma nessun backup impostato");

        var lastSuccess = b.Jobs.Max(j => j.LastSuccess);
        var automatic = b.Jobs.Where(j => j.Automatic).ToList();
        if (automatic.Count == 0)
            return new(Backup, title, CheckStatus.Info, lastSuccess is { } manual
                ? $"Solo backup manuali · ultimo riuscito il {When(manual)}"
                : "Solo backup manuali, nessuno riuscito finora");

        var failing = automatic.Where(j => FailingDays(j, b.ReadAt) >= Threshold.BackupMaxLateDays).ToList();
        if (failing.Count > 0)
        {
            var names = string.Join(", ", failing.OrderBy(j => j.LastSuccess).Take(MaxBackupNames)
                .Select(j => $"{j.Name} ({(j.LastSuccess is { } copy ? $"ultima copia {copy.LocalDateTime:dd/MM/yyyy}" : "mai eseguito")})"));
            var others = failing.Count > MaxBackupNames ? $" e altri {failing.Count - MaxBackupNames}" : "";
            return new(Backup, title, CheckStatus.Critical,
                $"{(failing.Count == 1 ? "Backup non riuscito" : "Backup non riusciti")}: {names}{others}. Controlla in Backup Manager che origine e destinazione esistano",
                Penalty.BackupFailed);
        }

        if (b.Paused)
            return new(Backup, title, CheckStatus.Warning, "Backup automatici in pausa: abbonamento di Backup Manager scaduto", Penalty.BackupFailed);

        var stoppedDays = automatic.Max(j => StoppedDays(j, b.ReadAt));
        if (stoppedDays >= Threshold.BackupMaxLateDays)
            return b.JustStarted
                ? new(Backup, title, CheckStatus.Info, "Backup in ritardo: il PC è acceso da poco, Backup Manager deve ancora recuperarli")
                : new(Backup, title, CheckStatus.Warning, $"Backup automatici fermi da {stoppedDays} giorni: controlla che Backup Manager sia aperto", Penalty.BackupFailed);

        return automatic.Max(j => j.LastSuccess) is { } last
            ? new(Backup, title, CheckStatus.Ok, $"Backup Manager · ultimo backup riuscito il {When(last)}")
            : new(Backup, title, CheckStatus.Info, "Backup automatico impostato, il primo non è ancora stato fatto");
    }

    /// <summary>Oltre questo numero i backup non riusciti si contano soltanto.</summary>
    private const int MaxBackupNames = 3;

    private static string When(DateTimeOffset date) => $"{date.LocalDateTime:dd/MM/yyyy 'alle' HH:mm}";

    /// <summary>Dopo un tentativo non riuscito Backup Manager riprova entro un'ora (o prima, se l'intervallo è più breve).</summary>
    private static readonly TimeSpan BackupRetryDelay = TimeSpan.FromHours(1);

    /// <summary>
    /// Giorni da cui un backup viene tentato senza riuscire. Conta solo se il tentativo è previsto entro un'ora
    /// o è appena scaduto: più avanti è una pianificazione normale (es. backup appena reso automatico), più indietro
    /// vuol dire che nessuno lo sta tentando.
    /// </summary>
    private static int FailingDays(BackupJob job, DateTimeOffset now)
    {
        if (job.Running || job.Interval is not { } interval || job.Next is not { } next) return 0;
        if ((next - now).Duration() > BackupRetryDelay) return 0;
        var due = job.LastSuccess is { } last ? last + interval : job.Created;
        return Math.Max(0, (int)(now - due).TotalDays);
    }

    /// <summary>Giorni da cui un backup doveva partire e nessuno lo ha avviato: Backup Manager è chiuso.</summary>
    private static int StoppedDays(BackupJob job, DateTimeOffset now) =>
        job.Running || job.Next is not { } next ? 0 : Math.Max(0, (int)(now - next).TotalDays);
}
