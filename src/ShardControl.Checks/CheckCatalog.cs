namespace ShardControl.Checks;

/// <summary>
/// Identificativi, titoli e punti dei controlli. I pesi sono quelli dell'analisi
/// (sezione 4, "Punteggio") e vanno tarati nel pilota.
/// </summary>
public static class CheckCatalog
{
    public const string Antivirus = "antivirus";
    public const string ActiveThreats = "threats";
    public const string Firewall = "firewall";
    public const string WindowsUpdate = "windows-update";
    public const string FullScan = "full-scan";
    public const string Disk = "disk";
    public const string RansomwareShield = "ransomware-shield";
    public const string Uac = "uac";
    public const string Smb1 = "smb1";
    public const string WindowsSupport = "windows-support";
    public const string Backup = "backup";

    /// <summary>Punti tolti allo Shard Score quando il controllo non è superato.</summary>
    public static class Penalty
    {
        public const int ActiveThreat = 40;
        public const int RealTimeProtectionOff = 35;
        public const int OldSignatures = 15;
        public const int FirewallOff = 15;
        public const int PendingUpdates = 10;
        public const int RestartRequired = 5;
        public const int NoRecentFullScan = 5;
        public const int DiskUnhealthy = 10;
        public const int LowDiskSpace = 5;
        public const int RansomwareShieldOff = 10;
        public const int UacOff = 10;
        public const int Smb1On = 10;
        public const int UnsupportedWindows = 15;
        public const int BackupFailed = 10;
    }

    /// <summary>Soglie dei controlli.</summary>
    public static class Threshold
    {
        /// <summary>Firme più vecchie di così sono un problema.</summary>
        public const int SignatureMaxAgeDays = 3;
        /// <summary>Oltre questo numero di aggiornamenti in attesa si tolgono punti.</summary>
        public const int MaxPendingUpdates = 2;
        /// <summary>Giorni dopo cui si consiglia una scansione completa.</summary>
        public const int FullScanMaxAgeDays = 30;
        /// <summary>Spazio libero minimo sul disco di sistema, in percentuale.</summary>
        public const double MinFreeSpacePercent = 10;
        /// <summary>Giorni di ritardo dopo cui un backup automatico è un problema.</summary>
        public const int BackupMaxLateDays = 2;
    }

    /// <summary>Correzioni conosciute. Gli id sono stabili: l'interfaccia li rimanda al servizio.</summary>
    public static class Fixes
    {
        public const string EnableFirewall = "firewall.enable";
        public const string UpdateSignatures = "defender.update-signatures";
        public const string EnableRansomwareShield = "ransomware-shield.enable";
        public const string StartFullScan = "defender.full-scan";
        public const string OpenWindowsUpdate = "windows-update.open";
        public const string OpenStorageSettings = "storage.open";

        public const string WindowsUpdateUri = "ms-settings:windowsupdate";
        public const string StorageSettingsUri = "ms-settings:storagesense";
    }
}
