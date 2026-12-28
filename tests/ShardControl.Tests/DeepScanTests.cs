using ShardControl.Checks;
using ShardControl.Checks.Windows;
using ShardControl.Contracts;

namespace ShardControl.Tests;

public class DeepScanTests
{
    private static DeepSnapshot Snapshot(IReadOnlyList<StartupItem>? items = null, IReadOnlyList<ListeningPort>? ports = null, bool? smb1 = false, bool? rdp = false, bool? nla = true) =>
        new(new StartupCounts(5, 100, 40, 60), items ?? [], ports ?? [], smb1, rdp, nla);

    private static StartupItem Item(string signature, string path = @"C:\App\app.exe", bool systemName = false, string kind = "autostart") =>
        new(kind, "App", "chiave Run", path, signature, systemName);

    [Fact]
    public void Clean_pc_has_no_alarms() =>
        Assert.All(DeepScanEvaluator.Evaluate(Snapshot(ports: [new(445, "System")])), c => Assert.Equal(CheckStatus.Ok, c.Status));

    [Theory]
    [InlineData("NotSigned", @"C:\App\app.exe", false, CheckStatus.Warning)]
    [InlineData("Script", @"C:\App\run.vbs", false, CheckStatus.Warning)]
    [InlineData("NotSigned", @"C:\Users\x\AppData\Roaming\svchost.exe", true, CheckStatus.Critical)]
    [InlineData("NotSigned", @"C:\Users\x\AppData\Local\Temp\a.exe", false, CheckStatus.Critical)]
    [InlineData("HashMismatch", @"C:\App\app.exe", false, CheckStatus.Critical)]
    public void Suspicious_autostart_is_listed(string signature, string path, bool systemName, CheckStatus expected)
    {
        var row = DeepScanEvaluator.Evaluate(Snapshot([Item(signature, path, systemName)]))[0];
        Assert.Equal(expected, row.Status);
        Assert.Contains(path, row.Detail);
        Assert.Equal("ms-settings:startupapps", row.Fix?.Uri);
    }

    [Fact]
    public void Shard_programs_are_recognized_by_hash_and_never_by_name()
    {
        var known = Item("NotSigned", @"C:\App\BackupManager.exe") with { Sha256 = "9edea2b30b9d8977077a9c799ea8d51f707b680f4fa1dd099806dbb490f0a328" };
        Assert.Equal(CheckStatus.Ok, DeepScanEvaluator.Evaluate(Snapshot([known]))[0].Status);
        Assert.Equal(CheckStatus.Warning, DeepScanEvaluator.Evaluate(Snapshot([known with { Sha256 = new string('0', 64) }]))[0].Status);
        Assert.Equal(CheckStatus.Warning, DeepScanEvaluator.Evaluate(Snapshot([known with { Sha256 = null }]))[0].Status);
    }

    [Fact]
    public void Unverifiable_signature_is_not_an_alarm() =>
        Assert.Equal(CheckStatus.Ok, DeepScanEvaluator.Evaluate(Snapshot([Item("UnknownError")]))[0].Status);

    [Fact]
    public void Critical_items_come_first_and_the_rest_is_summarized()
    {
        var items = Enumerable.Range(0, 10).Select(i => Item("NotSigned", $@"C:\App\{i}.exe")).Append(Item("HashMismatch")).ToList();
        var rows = DeepScanEvaluator.Evaluate(Snapshot(items)).Where(c => c.Id.StartsWith("deep-autostart")).ToList();
        Assert.Equal(DeepScanEvaluator.MaxListed + 1, rows.Count);
        Assert.Equal(CheckStatus.Critical, rows[0].Status);
        Assert.StartsWith("Altri 3", rows[^1].Title);
    }

    [Theory]
    [InlineData(true, false, true, CheckStatus.Critical)]
    [InlineData(false, true, true, CheckStatus.Warning)]
    [InlineData(false, true, false, CheckStatus.Critical)]
    [InlineData(false, false, false, CheckStatus.Ok)]
    [InlineData(null, null, null, CheckStatus.Unavailable)]
    public void Smb1_and_remote_desktop(bool? smb1, bool? rdp, bool? nla, CheckStatus expected) =>
        Assert.Equal(expected, DeepScanEvaluator.Evaluate(Snapshot(smb1: smb1, rdp: rdp, nla: nla)).Single(c => c.Id == "deep-remote").Status);

    [Fact]
    public void Ports_inform_and_only_warn_for_risky_services()
    {
        CheckResult Ports(params ListeningPort[] p) => DeepScanEvaluator.Evaluate(Snapshot(ports: p)).Single(c => c.Id == "deep-ports");
        Assert.Equal(CheckStatus.Info, Ports(new(7070, "AnyDesk"), new(7070, "AnyDesk")).Status);
        Assert.Contains("AnyDesk (7070)", Ports(new(7070, "AnyDesk"), new(7070, "AnyDesk")).Detail);
        Assert.Equal(CheckStatus.Warning, Ports(new ListeningPort(23, "tlntsvr")).Status);
    }

    [Fact]
    public void Script_output_is_parsed()
    {
#pragma warning disable CA1416 // solo lettura del JSON: funziona ovunque
        var s = WindowsDeepScan.Parse("""{"counts":{"autostart":1,"service":2,"driver":3,"task":4},"items":[{"kind":"autostart","name":"Citt\u00e0","source":"chiave Run","path":"C:\\a.exe","command":"a","signature":"NotSigned","systemName":true}],"ports":[{"port":80,"process":""}],"smb1":null,"remoteDesktop":false,"remoteDesktopNla":true}""");
#pragma warning restore CA1416
        Assert.Equal("Città", s.Items[0].Name);
        Assert.True(s.Items[0].SystemName);
        Assert.Null(s.Smb1);
        Assert.Equal(4, s.Counts.Task);
    }
}
