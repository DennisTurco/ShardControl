using ShardControl.Contracts;

namespace ShardControl.Checks;

/// <summary>Calcola lo Shard Score: si parte da 100 e si tolgono i punti dei controlli non superati.</summary>
public static class ScoreCalculator
{
    public static int Compute(IEnumerable<CheckResult> checks)
    {
        var penalty = checks
            .Where(c => c.Status is CheckStatus.Warning or CheckStatus.Critical)
            .Sum(c => Math.Max(0, c.Penalty));
        return Math.Clamp(100 - penalty, 0, 100);
    }

    /// <summary>Fascia di colore: 80-100 verde, 60-79 giallo, sotto 60 rosso.</summary>
    public static CheckStatus Band(int score) => score switch
    {
        >= 80 => CheckStatus.Ok,
        >= 60 => CheckStatus.Warning,
        _ => CheckStatus.Critical,
    };
}
