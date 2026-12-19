using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Proofmark.Benchmarks.ShrinkChallenge;

/// <summary>
/// 축소 과제 측정 장비의 진입점. 명령은 하나다.
/// <list type="bullet">
/// <item><c>run [--commit &lt;sha&gt;]</c>: 13과제를 Proofmark(제품 기본 설정)와 CsCheck(iter 1e5)로 seed 100개씩 돌려, 과제마다 알려진 최소에
/// 도달한 seed 수를 세고 그 비율이 95% 이상인 과제 수를 두 라이브러리에서 비교한다. 기본 설정의 실행이 반례를 찾지 못한 seed는 도달하지 못한 것이다.
/// 사례 수를 10000으로 늘린 Proofmark 실행도 돌리지만 참고 줄(proofmark-10000)로만 쓰고 판정에 쓰지 않는다(Q445).
/// 표준 출력에 과제별 수, 참고 줄(도달한 수, 반례를 찾은 수, 평균 반례 크기, property 호출 수), shrink.minimal의 결과 한 줄을 쓴다. 표준 출력은 결과 줄의 날짜를 빼면 같은 커밋에서 언제나 같다. 걸린 시간은 표준 오류에 쓴다.</item>
/// </list>
/// shrink.vs-cscheck와 shrink.cost는 이 마일스톤의 범위 밖이라(0.2.0) 판정 줄을 쓰지 않고, 그 재료(평균 크기, 호출 수)를 참고 줄로만 쓴다.
/// 종료 코드: 0 판정 통과, 1 판정 실패, 64 사용법 오류, 65 원본의 문턱이나 기준선, CsCheck 버전이 장비와 맞지 않음, 70 알려진 최소보다 작은 반례가 나옴(과제 정의 오류).
/// </summary>
public static class Program
{
    /// <summary>과제마다의 seed: 0부터 99까지(`crit:shrink.minimal`의 정의). 두 라이브러리가 같은 수를 쓴다.</summary>
    static readonly ulong[] Seeds = [.. Enumerable.Range(0, 100).Select(s => (ulong)s)];

    /// <summary>알려진 최소에 도달했다고 보는 seed의 비율(백분율, `crit:shrink.minimal`의 정의).</summary>
    const int ReachedPercent = 95;

    /// <summary>CsCheck의 iter(`crit:shrink.minimal`의 기준선 "iter 1e5").</summary>
    const long CsCheckIter = 100_000;

    /// <summary>
    /// 참고 줄에만 쓰는 Proofmark 실행의 사례 수: 실험 하니스의 탐색 한도(max-examples 10000). 판정은 사용자가 받는 제품 기본 설정으로 낸다(Q445).
    /// 이 실행은 탐색을 넓혔을 때 축소가 어디까지 가는지 보여 줄 뿐, 제품을 잰 것이 아니다.
    /// </summary>
    const int WideExamples = 10_000;

    public static int Main(string[] args)
    {
        try
        {
            return args switch
            {
                ["run", .. var rest] => RunCommand(Options(rest, "--commit")),
                _ => throw new UsageException("give the command run"),
            };
        }
        catch (UsageException usage)
        {
            Console.Error.WriteLine("shrink-challenge: " + usage.Message + ".");
            return 64;
        }
    }

    static int RunCommand(Dictionary<string, string> options)
    {
        var root = Verdicts.Root();
        if ((Verdicts.ThresholdProblem(root) ?? CsCheckRun.VersionProblem()) is { } problem)
        {
            Console.Error.WriteLine("shrink-challenge: " + problem + ".");
            return 65;
        }

        // CsCheck는 이 환경 변수들로 seed, iter, 스레드 수의 기본값을 바꾼다. 장비가 인자로 모두 주지만, 섞이지 않게 아예 받지 않는다.
        if (Environment.GetEnvironmentVariables().Keys.Cast<object>().Select(k => k.ToString()!).FirstOrDefault(k => k.StartsWith("CsCheck_", StringComparison.OrdinalIgnoreCase)) is { } setting)
            throw new UsageException($"unset the environment variable {setting}; the instrument sets CsCheck's seed, iter and threads itself");

        var commit = Verdicts.Commit(options.GetValueOrDefault("--commit"), root);
        var challenges = Challenges.All;
        var proofmark = new Outcome[challenges.Count, Seeds.Length];
        var wide = new Outcome[challenges.Count, Seeds.Length];
        var cscheck = new Outcome[challenges.Count, Seeds.Length];
        var scratch = Path.Combine(Path.GetTempPath(), "proofmark-shrink-challenge-" + Guid.NewGuid().ToString("N")[..12]);
        var clock = Stopwatch.StartNew();
        Environment.SetEnvironmentVariable("PROOFMARK_REPLAY", null);
        Environment.SetEnvironmentVariable("PROOFMARK_RESULTS", scratch);
        try
        {
            // 결과 폴더가 프로세스 전체에 걸리므로, 같은 property는 한 스레드에서 seed 순으로 돈다. CsCheck 실행은 서로 독립이다.
            // 실행마다 자기 seed에서 시작하므로 도는 순서와 병렬성은 결과에 영향을 주지 않는다. 결과는 과제 순, seed 순으로 쓴다.
            List<Action> work = [];
            for (var c = 0; c < challenges.Count; c++)
            {
                var index = c;
                work.Add(() =>
                {
                    for (var s = 0; s < Seeds.Length; s++)
                    {
                        proofmark[index, s] = challenges[index].RunProofmark(Seeds[s], examples: null);
                        wide[index, s] = challenges[index].RunProofmark(Seeds[s], WideExamples);
                    }
                });
                for (var s = 0; s < Seeds.Length; s++)
                {
                    var seed = s;
                    work.Add(() => cscheck[index, seed] = challenges[index].RunCsCheck(Seeds[seed], CsCheckIter));
                }
            }

            Parallel.ForEach(work, item => item());
        }
        finally
        {
            Environment.SetEnvironmentVariable("PROOFMARK_RESULTS", null);
            Delete(scratch);
        }

        Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture, $"shrink-challenge: {challenges.Count} tasks x {Seeds.Length} seeds x 3 runs (Proofmark default, Proofmark {WideExamples} cases, CsCheck) in {clock.Elapsed.TotalSeconds:F1} s"));

        List<string> below = [];
        var text = new StringBuilder("proofmark-shrink-challenge 1\n").Append(CultureInfo.InvariantCulture,
            $"seeds {Seeds.Length} reached-rate {ReachedPercent}% proofmark-examples default {PropertyOptions.DefaultExamples} proofmark-10000 info-only cscheck {typeof(CsCheck.Gen).Assembly.GetName().Version!.ToString(3)} iter {CsCheckIter}\n");
        int proofmarkTasks = 0, cscheckTasks = 0;
        for (var c = 0; c < challenges.Count; c++)
        {
            var (ours, theirs) = (Reached(proofmark, c), Reached(cscheck, c));
            if (ours * 100 >= ReachedPercent * Seeds.Length) proofmarkTasks++;
            if (theirs * 100 >= ReachedPercent * Seeds.Length) cscheckTasks++;
            text.Append(CultureInfo.InvariantCulture,
                $"task {challenges[c].Id} minimal [{string.Join(", ", challenges[c].Minimal)}] proofmark {ours}/{Seeds.Length} cscheck {theirs}/{Seeds.Length}\n");
            below.AddRange(Below(proofmark, c, challenges[c].Id, "proofmark"));
            below.AddRange(Below(wide, c, challenges[c].Id, "proofmark-10000"));
            below.AddRange(Below(cscheck, c, challenges[c].Id, "cscheck"));
        }

        text.Append(CultureInfo.InvariantCulture, $"minimal-tasks proofmark {proofmarkTasks} cscheck {cscheckTasks} of {challenges.Count}\n");
        for (var c = 0; c < challenges.Count; c++)
        {
            text.Append(Info(proofmark, c, challenges[c].Id, "proofmark"))
                .Append(Info(wide, c, challenges[c].Id, "proofmark-10000"))
                .Append(Info(cscheck, c, challenges[c].Id, "cscheck"));
        }

        Console.Write(text.ToString());
        if (below.Count > 0)
        {
            foreach (var line in below) Console.Error.WriteLine("shrink-challenge: " + line);
            Console.Error.WriteLine("shrink-challenge: a counterexample is smaller than its task's known minimum, so the task definition is wrong; no verdict.");
            return 70;
        }

        // shrink.minimal: 제품 기본 설정의 Proofmark가 알려진 최소에 도달한 과제 수가 기준선(CsCheck) 이상이면 통과.
        var pass = proofmarkTasks >= cscheckTasks;
        Console.WriteLine(Verdicts.Line(Verdicts.Minimal, pass, commit));
        return pass ? 0 : 1;
    }

    static int Reached(Outcome[,] outcomes, int challenge) => Enumerable.Range(0, Seeds.Length).Count(s => outcomes[challenge, s].Reached);

    static IEnumerable<string> Below(Outcome[,] outcomes, int challenge, string id, string library) =>
        Enumerable.Range(0, Seeds.Length).Where(s => outcomes[challenge, s].BelowMinimal)
            .Select(s => string.Create(CultureInfo.InvariantCulture, $"{library} {id} seed {Seeds[s]}: {outcomes[challenge, s].Shown}"));

    /// <summary>
    /// 참고 줄 하나(판정에 쓰지 않는다): 알려진 최소에 도달한 seed 수, 반례를 찾은 seed 수, 찾은 반례의 평균 크기(크기의 성분마다), 실행마다 property를 부른 평균 횟수,
    /// 처음 실패한 뒤 부른 평균 횟수(축소 비용의 재료). 평균은 소수 둘째 자리까지 고정 문화권으로 쓴다.
    /// </summary>
    static string Info(Outcome[,] outcomes, int challenge, string id, string library)
    {
        var all = Enumerable.Range(0, Seeds.Length).Select(s => outcomes[challenge, s]).ToList();
        var found = all.Where(o => o.Found).ToList();
        var size = found.Count == 0
            ? "-"
            : string.Join(",", Enumerable.Range(0, found[0].Size!.Length).Select(i => Mean(found.Select(o => (double)o.Size![i]))));
        var afterFirst = found.Count == 0 ? "-" : Mean(found.Select(o => (double)(o.Calls - o.FirstFailure)));
        return string.Create(CultureInfo.InvariantCulture,
            $"info {id} {library} reached {all.Count(o => o.Reached)}/{all.Count} found {found.Count}/{all.Count} mean-size {size} mean-calls {Mean(all.Select(o => (double)o.Calls))} mean-calls-after-first-failure {afterFirst}\n");
    }

    static string Mean(IEnumerable<double> values) => values.Average().ToString("0.00", CultureInfo.InvariantCulture);

    static void Delete(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    static Dictionary<string, string> Options(string[] args, params string[] allowed)
    {
        Dictionary<string, string> options = [with(StringComparer.Ordinal)];
        for (var i = 0; i < args.Length; i += 2)
        {
            if (!allowed.Contains(args[i]) || i + 1 >= args.Length || options.ContainsKey(args[i]))
                throw new UsageException($"unexpected argument '{args[i]}' (options: {string.Join(", ", allowed)}, each with one value)");
            options[args[i]] = args[i + 1];
        }

        return options;
    }

    sealed class UsageException(string message) : Exception(message);
}
