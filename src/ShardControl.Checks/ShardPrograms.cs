namespace ShardControl.Checks;

/// <summary>
/// Programmi di Shard che non hanno ancora una firma digitale: la scansione approfondita non li segnala.
/// Si riconoscono dall'impronta SHA-256 del file e mai da nome o cartella, che un virus può copiare.
/// A ogni rilascio va aggiunta l'impronta dell'eseguibile messo nell'installer:
/// <c>(Get-FileHash ui\release\win-unpacked\BackupManager.exe).Hash</c>
/// </summary>
internal static class ShardPrograms
{
    private static readonly HashSet<string> Hashes = new(StringComparer.OrdinalIgnoreCase)
    {
        "9EDEA2B30B9D8977077A9C799EA8D51F707B680F4FA1DD099806DBB490F0A328", // Backup Manager 3.0.0, 30/09/2026
        "2B3AE3F918DE079F48578713101C53FB583DF25C8C83DF354832BDB9E3616F8D", // Backup Manager 3.0.0, 19/10/2026
        "C5E4EC3DF563242AD06BCA64722BBF84D1D985BE630BEC163B32BB7CD040598C", // Backup Manager 3.1.0, 28/12/2026
        "030A7BB30B2F527CC2E5420338EA0926AF0CE50E074F6E59078B5B753001DE35", // RemindMe 2.0.0, 30/09/2026
        "30805108ACEA293FDEAFEB2CC142A991955EDCC73669886C0D061F5C2D18B3F1", // RemindMe 2.0.1, 19/10/2026
        "BFDDE3E971425D31867E7710CA0A2735ED14755B335651787FB32EF57F699AA9", // DailyPill 1.1.0, 19/10/2026
        "DA37449D821BF51B1730D07E205B252AE2ABE4566BA000AF8454B1A82AA37095", // GestioPro 0.6.0-beta, 17/09/2026
    };

    public static bool IsKnown(string? sha256) => sha256 is not null && Hashes.Contains(sha256);
}
