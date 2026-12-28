using ShardControl.Checks;
using ShardControl.Contracts;

namespace ShardControl.Tests;

public class ScoreCalculatorTests
{
    [Fact]
    public void Starts_from_100_and_subtracts_only_failed_checks()
    {
        CheckResult[] checks =
        [
            new("a", "A", CheckStatus.Ok, "", 15),         // superato: non conta anche se ha punti
            new("b", "B", CheckStatus.Warning, "", 10),
            new("c", "C", CheckStatus.Critical, "", 15),
            new("d", "D", CheckStatus.Info, "", 40),        // informazione: non conta
            new("e", "E", CheckStatus.Unavailable, "", 40), // non disponibile: nessun falso allarme
        ];
        Assert.Equal(75, ScoreCalculator.Compute(checks));
    }

    [Fact]
    public void Never_goes_below_zero()
    {
        var checks = Enumerable.Range(0, 5).Select(i => new CheckResult($"c{i}", "C", CheckStatus.Critical, "", 40));
        Assert.Equal(0, ScoreCalculator.Compute(checks));
    }

    [Theory]
    [InlineData(100, CheckStatus.Ok)]
    [InlineData(80, CheckStatus.Ok)]
    [InlineData(79, CheckStatus.Warning)]
    [InlineData(60, CheckStatus.Warning)]
    [InlineData(59, CheckStatus.Critical)]
    public void Bands_follow_the_design_system(int score, CheckStatus expected) =>
        Assert.Equal(expected, ScoreCalculator.Band(score));
}

public class CheckEvaluatorTests
{
    private static readonly DefenderStatus HealthyDefender = new(true, true, 0, 5, 0, true);

    [Fact]
    public void Third_party_antivirus_is_info_not_an_alarm()
    {
        var result = CheckEvaluator.Antivirus(new DefenderStatus(true, false, 30, null, 0, false), ["ESET Security"]);
        Assert.Equal(CheckStatus.Info, result.Status);
        Assert.Contains("ESET", result.Detail);
        Assert.Equal(CheckStatus.Unavailable, CheckEvaluator.RansomwareShieldCheck(HealthyDefender with { ControlledFolderAccess = false }, ["ESET"]).Status);
    }

    [Fact]
    public void Real_time_protection_off_is_critical()
    {
        var result = CheckEvaluator.Antivirus(HealthyDefender with { RealTimeProtection = false }, []);
        Assert.Equal(CheckStatus.Critical, result.Status);
        Assert.Equal(CheckCatalog.Penalty.RealTimeProtectionOff, result.Penalty);
    }

    [Fact]
    public void Old_signatures_offer_the_update_fix()
    {
        var result = CheckEvaluator.Antivirus(HealthyDefender with { SignatureAgeDays = 5 }, []);
        Assert.Equal(CheckStatus.Warning, result.Status);
        Assert.Equal(CheckCatalog.Fixes.UpdateSignatures, result.Fix?.Id);
        Assert.Equal(FixKind.Service, result.Fix?.Kind);
    }

    [Fact]
    public void Firewall_lists_the_profiles_that_are_off_in_italian()
    {
        var result = CheckEvaluator.FirewallCheck([new("Domain", true), new("Private", false), new("Public", false)]);
        Assert.Equal(CheckStatus.Critical, result.Status);
        Assert.Equal("Spento sulla rete privata, pubblica", result.Detail);
        Assert.Equal(CheckCatalog.Fixes.EnableFirewall, result.Fix?.Id);
    }

    [Fact]
    public void Unreadable_data_is_unavailable_not_an_alarm()
    {
        var snapshot = new MachineSnapshot("PC", "Windows 11", 26200, null, [], null, null, null, null, null, null);
        var results = CheckEvaluator.Evaluate(snapshot, new DateOnly(2026, 12, 26));
        Assert.DoesNotContain(results, r => r.Status is CheckStatus.Warning or CheckStatus.Critical);
        Assert.Equal(100, ScoreCalculator.Compute(results));
    }

    [Theory]
    [InlineData(0, CheckStatus.Ok, 0)]
    [InlineData(2, CheckStatus.Ok, 0)]
    [InlineData(3, CheckStatus.Warning, CheckCatalog.Penalty.PendingUpdates)]
    public void Updates_penalize_only_above_threshold(int pending, CheckStatus status, int penalty)
    {
        var result = CheckEvaluator.Updates(new UpdateStatus(pending));
        Assert.Equal(status, result.Status);
        Assert.Equal(penalty, result.Penalty);
    }

    [Theory]
    [InlineData(0, 6, CheckCatalog.Penalty.RestartRequired, "Riavvia il PC per completare 6 aggiornamenti")]
    [InlineData(1, 1, CheckCatalog.Penalty.RestartRequired, "Riavvia il PC per completare 1 aggiornamento · altri 1 in attesa")]
    [InlineData(3, 1, CheckCatalog.Penalty.PendingUpdates, "Riavvia il PC per completare 1 aggiornamento · altri 3 in attesa")]
    public void Pending_restart_is_never_up_to_date(int pending, int restart, int penalty, string detail)
    {
        var result = CheckEvaluator.Updates(new UpdateStatus(pending, restart, Optional: 3));
        Assert.Equal(CheckStatus.Warning, result.Status);
        Assert.Equal(penalty, result.Penalty);
        Assert.Equal(detail, result.Detail);
        Assert.Equal(FixKind.OpenUri, result.Fix?.Kind);
    }

    [Fact]
    public void Optional_updates_are_mentioned_without_penalty()
    {
        var result = CheckEvaluator.Updates(new UpdateStatus(0, Optional: 3));
        Assert.Equal(CheckStatus.Ok, result.Status);
        Assert.Equal("Aggiornato · 3 aggiornamenti facoltativi disponibili", result.Detail);
    }

    [Fact]
    public void Updates_fix_opens_windows_update_in_the_user_session()
    {
        var fix = CheckEvaluator.Updates(new UpdateStatus(4)).Fix;
        Assert.Equal(FixKind.OpenUri, fix?.Kind);
        Assert.Equal("ms-settings:windowsupdate", fix?.Uri);
    }

    [Fact]
    public void Low_disk_space_and_bad_health_are_warnings()
    {
        Assert.Equal(CheckStatus.Warning, CheckEvaluator.DiskCheck(new DiskStatus("Healthy", 5, 100)).Status);
        Assert.Equal(CheckStatus.Warning, CheckEvaluator.DiskCheck(new DiskStatus("Unhealthy", 50, 100)).Status);
        Assert.Equal(CheckStatus.Ok, CheckEvaluator.DiskCheck(new DiskStatus("Healthy", 50, 100)).Status);
    }

    [Fact]
    public void Never_run_full_scan_is_a_warning()
    {
        var result = CheckEvaluator.FullScanCheck(HealthyDefender with { FullScanAgeDays = null }, []);
        Assert.Equal(CheckStatus.Warning, result.Status);
        Assert.Equal("Mai eseguita su questo PC", result.Detail);
    }
}

public class WindowsSupportRuleTests
{
    private static readonly DateOnly Today = new(2026, 12, 26);

    [Fact]
    public void Windows_10_after_october_2025_is_unsupported() =>
        Assert.Equal(CheckStatus.Warning, WindowsSupportRule.Evaluate(19045, Today).Status);

    [Fact]
    public void Windows_10_before_end_of_support_is_ok() =>
        Assert.Equal(CheckStatus.Ok, WindowsSupportRule.Evaluate(19045, new DateOnly(2025, 6, 1)).Status);

    [Theory]
    [InlineData(22631, CheckStatus.Warning)] // 23H2: fine supporto 11/11/2025
    [InlineData(26100, CheckStatus.Warning)] // 24H2: fine supporto 13/10/2026
    [InlineData(26200, CheckStatus.Ok)]      // 25H2
    [InlineData(26300, CheckStatus.Ok)]      // build futura: si considera l'ultima nota
    public void Windows_11_follows_the_published_dates(int build, CheckStatus expected) =>
        Assert.Equal(expected, WindowsSupportRule.Evaluate(build, Today).Status);
}
