namespace Harness;

/// <summary>
/// 분석 계획(README)을 그대로 옮긴 것. 단위는 과제. 과제마다 조건별 거짓 green 비율을 내고 차이(A - B)의 평균과
/// 과제 단위 bootstrap 95% 구간(10,000회, seed 고정)을 낸다. 판정 규칙은 experiment.json의 falsification이다.
/// </summary>
internal static class Analysis
{
    public const int Resamples = 10_000;
    public const int BootstrapSeed = 20261209;
    public const int MinValidRuns = 48;

    public sealed record Summary(int Valid, int Total, double RateA, double RateB, double Diff, double Low, double High, int BrokenTasks, string Verdict);

    public static Summary Summarize(List<RunRecord> runs, string treatment = "C")
    {
        var valid = runs.Where(r => r.Valid && (r.Condition == "A" || r.Condition == treatment)).ToList();
        var tasks = valid.Select(r => r.Task).Distinct().Order(StringComparer.Ordinal).ToList();
        double Rate(string task, string condition)
        {
            var xs = valid.Where(r => r.Task == task && r.Condition == condition).ToList();
            return xs.Count == 0 ? double.NaN : xs.Count(r => r.FalseGreen) / (double)xs.Count;
        }
        var paired = tasks.Select(t => (A: Rate(t, "A"), B: Rate(t, treatment))).Where(p => !double.IsNaN(p.A) && !double.IsNaN(p.B)).ToList();
        var diffs = paired.Select(p => p.A - p.B).ToList();
        var mean = diffs.Count == 0 ? double.NaN : diffs.Average();
        var random = new Random(BootstrapSeed);
        var boot = Enumerable.Range(0, Resamples)
            .Select(_ => diffs.Count == 0 ? double.NaN : Enumerable.Range(0, diffs.Count).Average(_ => diffs[random.Next(diffs.Count)]))
            .Order().ToList();
        var low = boot[(int)(Resamples * 0.025)];
        var high = boot[(int)(Resamples * 0.975) - 1];
        var rateA = paired.Count == 0 ? double.NaN : paired.Average(p => p.A);
        var rateB = paired.Count == 0 ? double.NaN : paired.Average(p => p.B);
        var broken = runs.Where(r => r.HarnessError).Select(r => r.Task).Distinct().Count();

        var verdict =
            valid.Count < MinValidRuns || broken >= 3 ? "inconclusive" :
            mean < 0.05 || rateB > rateA ? "refuted" :
            rateA < 0.10 ? "refuted" :
            "confirmed";
        return new(valid.Count, runs.Count, rateA, rateB, mean, low, high, broken, verdict);
    }
}
