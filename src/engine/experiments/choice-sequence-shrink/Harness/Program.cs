using System.Globalization;
using System.Text;
using System.Text.Json;
using Exp0001.Challenges;
using Exp0001.Engine;

// `exp:choice-sequence-shrink` 하니스. README "방법"과 "판정에 쓰는 수"를 그대로 구현한다.
// 사용: dotnet run -c Release -- [--engine ours|cscheck|both] [--seeds 100] [--task id,id] [--out DIR]
//                                 [--max-examples 10000] [--shrink-budget 50000] [--cs-iter 100000]

var opt = Options.Parse(args);
Directory.CreateDirectory(opt.Out);
var tasks = All.Challenges.Where(c => opt.Tasks is null || opt.Tasks.Contains(c.Id)).ToList();
if (tasks.Count == 0) { Console.Error.WriteLine("과제가 없습니다."); return 2; }

var results = new Dictionary<string, List<Result>>();
if (args.Contains("--summarize"))
{
    foreach (var engine in opt.Engines)
    {
        var file = Path.Combine(opt.Out, engine + ".jsonl");
        if (File.Exists(file))
            results[engine] = [.. File.ReadLines(file).Select(l => JsonSerializer.Deserialize<Result>(l, Json.Options)!).Where(r => tasks.Any(t => t.Id == r.Task))];
    }
}
else foreach (var engine in opt.Engines)
{
    var started = DateTime.UtcNow;
    var rows = new List<Result>[tasks.Count];
    Parallel.For(0, tasks.Count, t =>
    {
        var list = new List<Result>();
        for (var seed = 0; seed < opt.Seeds; seed++)
            list.Add(engine == "ours" ? RunOurs(tasks[t], (ulong)seed, opt) : RunCsCheck(tasks[t], seed, opt));
        rows[t] = list;
        Console.Error.WriteLine($"  {engine,-7} {tasks[t].Id,-18} 완료");
    });
    var all = rows.SelectMany(r => r).ToList();
    results[engine] = all;
    // 우리 엔진 결과는 결정적이어야 하므로 시간 같은 비결정 값을 파일에 넣지 않는다.
    File.WriteAllText(Path.Combine(opt.Out, engine + ".jsonl"), string.Concat(all.Select(r => JsonSerializer.Serialize(r, Json.Options) + "\n")));
    Console.Error.WriteLine($"{engine}: {all.Count}회, {(DateTime.UtcNow - started).TotalSeconds:F1}초");
}

var summary = Summary.Build(tasks, results, opt);
File.WriteAllText(Path.Combine(opt.Out, "summary.md"), summary);
Console.WriteLine(summary);
return 0;

static Result RunOurs(IChallenge c, ulong seed, Options opt)
{
    var runner = new Runner(c.OurTest);
    var found = runner.Find(seed, opt.MaxExamples);
    if (found is null) return Result.NotFound(c.Id, "ours", (long)seed, runner.Calls);
    var firstFail = runner.Calls;
    var shrinker = new Shrinker(runner, found, firstFail + opt.ShrinkBudget);
    var best = shrinker.Shrink();
    return Result.Of(c, "ours", (long)seed, best.Value!, firstFail, shrinker.CallsToBest, runner.Calls, shrinker.BudgetHit);
}

static Result RunCsCheck(IChallenge c, int seed, Options opt)
{
    // CsCheck는 seed를 문자열 상태로 받으므로 실행마다 자체 무작위 seed를 쓴다. seed 열은 실행 번호다.
    var r = c.RunCsCheck(opt.CsIter);
    return r.Counterexample is null
        ? Result.NotFound(c.Id, "cscheck", seed, r.TotalCalls)
        : Result.Of(c, "cscheck", seed, r.Counterexample, r.FirstFailCall, r.CallsToBest, r.TotalCalls, false);
}

sealed record Options(string[] Engines, int Seeds, HashSet<string>? Tasks, string Out, int MaxExamples, long ShrinkBudget, long CsIter)
{
    public static Options Parse(string[] args)
    {
        string? Get(string name)
        {
            var i = Array.IndexOf(args, "--" + name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        var engine = Get("engine") ?? "both";
        return new Options(
            engine == "both" ? ["ours", "cscheck"] : [engine],
            int.Parse(Get("seeds") ?? "100", CultureInfo.InvariantCulture),
            Get("task")?.Split(',').ToHashSet(StringComparer.Ordinal),
            Get("out") ?? Path.Combine(FindRepoRoot(), "artifacts", "experiments", "choice-sequence-shrink"),
            int.Parse(Get("max-examples") ?? "10000", CultureInfo.InvariantCulture),
            long.Parse(Get("shrink-budget") ?? "50000", CultureInfo.InvariantCulture),
            long.Parse(Get("cs-iter") ?? "100000", CultureInfo.InvariantCulture));
    }

    static string FindRepoRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "tasks.cs"))) return d.FullName;
        return Directory.GetCurrentDirectory();
    }
}

/// <summary>실행 한 번의 기록. shrinkCalls = 최종 결과를 처음 얻은 호출 − 첫 실패 호출(두 엔진에 같은 정의).</summary>
sealed record Result(string Task, string Engine, long Seed, bool Found, long FirstFailCall, long CallsToBest, long ShrinkCalls,
    long TotalCalls, long[]? Size, bool Reached, bool BelowMinimal, bool BudgetHit, string? Counterexample)
{
    public static Result NotFound(string task, string engine, long seed, long total) =>
        new(task, engine, seed, false, 0, 0, 0, total, null, false, false, false, null);

    public static Result Of(IChallenge c, string engine, long seed, object value, long firstFail, long callsToBest, long total, bool budgetHit)
    {
        var size = c.SizeOf(value);
        var cmp = Lex(size[..Math.Min(size.Length, c.Minimal.Length)], c.Minimal);
        return new(c.Id, engine, seed, true, firstFail, callsToBest, Math.Max(0, callsToBest - firstFail), total, size,
            cmp <= 0, c.MinimalIsExact && cmp < 0, budgetHit, c.Show(value));
    }

    public static int Lex(long[] a, long[] b)
    {
        for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
            if (a[i] != b[i]) return a[i].CompareTo(b[i]);
        return a.Length.CompareTo(b.Length);
    }
}

static class Json
{
    public static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
}

static class Summary
{
    const double ReachedRate = 0.9;

    static double Median(IEnumerable<long> xs)
    {
        var s = xs.Order().ToArray();
        if (s.Length == 0) return double.NaN;
        return s.Length % 2 == 1 ? s[s.Length / 2] : (s[s.Length / 2 - 1] + s[s.Length / 2]) / 2.0;
    }

    static string F(double x) => double.IsNaN(x) ? "-" : x.ToString("0.##", CultureInfo.InvariantCulture);

    public static string Build(List<IChallenge> tasks, Dictionary<string, List<Result>> results, Options opt)
    {
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"# `exp:choice-sequence-shrink` 요약\n\nseed {opt.Seeds}개, 탐색 한도 {opt.MaxExamples}, 우리 축소 한도 {opt.ShrinkBudget}회, CsCheck iter {opt.CsIter}.\n\n");
        sb.Append("| 과제 | 엔진 | 찾음 | 최소 도달 | 찾은 것 중 도달 | 최소보다 작음(정의 오류) | 한도 도달 | 축소 호출 중앙값 | 크기 중앙값 예 |\n|---|---|---|---|---|---|---|---|---|\n");
        var reached = new Dictionary<string, int>();
        var ratios = new List<double>();
        foreach (var c in tasks)
        {
            var med = new Dictionary<string, double>();
            foreach (var (engine, rows) in results)
            {
                var mine = rows.Where(r => r.Task == c.Id).ToList();
                var found = mine.Where(r => r.Found).ToList();
                var reachRate = mine.Count == 0 ? 0 : (double)mine.Count(r => r.Reached) / mine.Count;
                if (reachRate >= ReachedRate) reached[engine] = reached.GetValueOrDefault(engine) + 1;
                med[engine] = Median(found.Select(r => r.ShrinkCalls));
                var example = found.OrderBy(r => r.Size, Comparer<long[]?>.Create((a, b) => Result.Lex(a!, b!))).Skip(found.Count / 2).FirstOrDefault();
                sb.Append(CultureInfo.InvariantCulture,
                    $"| {c.Id} | {engine} | {found.Count}/{mine.Count} | {F(reachRate * 100)}% | {(found.Count == 0 ? "-" : F(100.0 * found.Count(r => r.Reached) / found.Count) + "%")} | {mine.Count(r => r.BelowMinimal)} | {mine.Count(r => r.BudgetHit)} | {F(med[engine])} | `{example?.Counterexample}` |\n");
            }
            if (med.TryGetValue("ours", out var o) && med.TryGetValue("cscheck", out var cs) && !double.IsNaN(o) && !double.IsNaN(cs))
                ratios.Add(Math.Max(o, 1) / Math.Max(cs, 1));
        }

        sb.Append("\n## 판정에 쓰는 수\n\n");
        foreach (var engine in results.Keys) sb.Append(CultureInfo.InvariantCulture, $"- reached({engine}) = {reached.GetValueOrDefault(engine)} / {tasks.Count} 과제 (도달률 {ReachedRate:P0} 이상)\n");
        var ratio = Median(ratios.Select(r => (long)Math.Round(r * 1000))) / 1000;
        if (ratios.Count > 0) sb.Append(CultureInfo.InvariantCulture, $"- cost_ratio (과제별 축소 호출 중앙값 비율의 중앙값) = {F(ratio)}\n");
        if (results.ContainsKey("ours") && results.ContainsKey("cscheck"))
        {
            var ours = reached.GetValueOrDefault("ours");
            var csr = reached.GetValueOrDefault("cscheck");
            var verdict = ours < csr || ratio > 10 ? "refuted" : ratio <= 3 ? "confirmed" : "inconclusive(비용 3~10배)";
            sb.Append(CultureInfo.InvariantCulture, $"- 규칙에 따른 판정 후보: **{verdict}** (사람이 위험 항목과 함께 확인한 뒤 experiment.json에 적는다)\n");
        }
        return sb.ToString();
    }
}
