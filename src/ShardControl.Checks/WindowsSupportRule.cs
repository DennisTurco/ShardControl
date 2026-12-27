using ShardControl.Contracts;

namespace ShardControl.Checks;

/// <summary>
/// Dice se la versione di Windows riceve ancora aggiornamenti di sicurezza, a partire dal numero di build.
/// Le date vanno tenute aggiornate a ogni nuova versione di Windows.
/// </summary>
public static class WindowsSupportRule
{
    // Build di Windows 11 e fine del supporto per le edizioni Home e Pro.
    private static readonly (int Build, string Name, DateOnly EndOfSupport)[] Windows11 =
    [
        (22000, "21H2", new DateOnly(2023, 10, 10)),
        (22621, "22H2", new DateOnly(2024, 10, 8)),
        (22631, "23H2", new DateOnly(2025, 11, 11)),
        (26100, "24H2", new DateOnly(2026, 10, 13)),
        (26200, "25H2", new DateOnly(2027, 10, 12)),
    ];

    /// <summary>Fine del supporto di Windows 10 (senza aggiornamenti estesi a pagamento).</summary>
    public static readonly DateOnly Windows10EndOfSupport = new(2025, 10, 14);

    public static CheckResult Evaluate(int build, DateOnly today)
    {
        const string title = "Supporto di Windows";

        if (build < 22000)
        {
            return today > Windows10EndOfSupport
                ? new CheckResult(CheckCatalog.WindowsSupport, title, CheckStatus.Warning,
                    "Windows 10 non riceve più aggiornamenti di sicurezza dal 14/10/2025 (salvo aggiornamenti estesi a pagamento)",
                    CheckCatalog.Penalty.UnsupportedWindows)
                : new CheckResult(CheckCatalog.WindowsSupport, title, CheckStatus.Ok, "Windows 10 supportato");
        }

        // la versione più recente conosciuta con build minore o uguale a quella del PC
        var known = Windows11.LastOrDefault(v => v.Build <= build);
        if (known == default)
            return new CheckResult(CheckCatalog.WindowsSupport, title, CheckStatus.Ok, $"Windows 11 (build {build})");

        var newer = Windows11.Any(v => v.Build > known.Build);
        if (today > known.EndOfSupport)
        {
            return new CheckResult(CheckCatalog.WindowsSupport, title, CheckStatus.Warning,
                $"Windows 11 {known.Name} non riceve più aggiornamenti di sicurezza dal {known.EndOfSupport:dd/MM/yyyy}: aggiorna alla versione più recente",
                CheckCatalog.Penalty.UnsupportedWindows,
                new FixOption(CheckCatalog.Fixes.OpenWindowsUpdate, "Aggiorna Windows", FixKind.OpenUri, CheckCatalog.Fixes.WindowsUpdateUri));
        }

        var detail = newer
            ? $"Windows 11 {known.Name} · supportato fino al {known.EndOfSupport:dd/MM/yyyy}"
            : $"Windows 11 {known.Name} · supportato";
        return new CheckResult(CheckCatalog.WindowsSupport, title, CheckStatus.Ok, detail);
    }
}
