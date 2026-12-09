using System.Globalization;
using System.Security.Cryptography;
using Harness;

var cmd = args.FirstOrDefault() ?? "help";
string? Opt(string name) => args.SkipWhile(a => a != "--" + name).Skip(1).FirstOrDefault();
bool Flag(string name) => args.Contains("--" + name);
var seedFile = Path.Combine(Shell.Artifacts, "seed.txt");

return cmd switch
{
    "selftest" => SelfTest(Opt("only"), int.Parse(Opt("mutants") ?? "4", CultureInfo.InvariantCulture)),
    "seed" when args.ElementAtOrDefault(1) == "commit" => SeedCommit(),
    "seed" when args.ElementAtOrDefault(1) == "reveal" => SeedReveal(),
    "plan" => Plan(),
    "run" => SetSubject(Opt("model"), Opt("effort")) ?? RunOne(Opt("task")!, Opt("condition")!, int.Parse(Opt("rep") ?? "1", CultureInfo.InvariantCulture), Flag("live"), Opt("record") ?? "runs.jsonl"),
    "respec" => SetSubject(Opt("model"), Opt("effort")) ?? Respec(Opt("task")!, Opt("from")!, int.Parse(Opt("rep") ?? "1", CultureInfo.InvariantCulture), Flag("live"), Opt("record") ?? "runs.jsonl"),
    "methodtest" => MethodTest(Opt("only")),
    "analyze" => Analyze(Opt("file") ?? "runs.jsonl", Opt("level"), Opt("model") ?? Live.Model, Opt("effort") ?? Live.Effort),
    "subjects" when args.ElementAtOrDefault(1) == "outdated" => Subjects.Outdated(),
    _ => Help(),
};

static int? SetSubject(string? model, string? effort)
{
    if (model is not null) Live.Model = model;
    if (effort is not null) Live.Effort = effort;
    return null;
}

static int Help()
{
    Console.WriteLine("""
        exp:red-check-value harness
          selftest [--only a,b] [--mutants 4]   LLM 없는 시험 실행: 판정 장비와 red 검사가 거짓 green을 바르게 가르는지
          seed commit                           판정 seed를 만들고 SHA-256만 출력(사전 등록). seed는 artifacts/에만 둔다
          seed reveal                           모든 실행이 끝난 뒤 seed 공개
          plan                                  60회 실행 순서(고정 seed로 섞음)
          run --task t --condition A|B --rep n [--record trial.jsonl] [--model m] [--effort e]
                                                작업 폴더를 만들고 실행할 claude 명령을 출력. --live일 때만 LLM을 부른다(승인 후).
                                                비용을 재는 시험 실행은 trial.jsonl에 따로 기록해 분석에서 뺀다
          subjects outdated                     공식 모델 문서에서 새 모델 확인(네트워크). 0 최신, 2 재평가 필요, 1 조회 실패
          analyze [--file runs.jsonl] [--level L2] [--model m] [--effort e]
                                                분석 계획대로 요약하고 판정 규칙을 적용(난이도별로 따로)
        """);
    return 0;
}

int SeedCommit()
{
    Directory.CreateDirectory(Shell.Artifacts);
    if (!File.Exists(seedFile)) File.WriteAllText(seedFile, Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)));
    Console.WriteLine("seed sha256: " + Shell.Sha256(File.ReadAllText(seedFile).Trim()));
    return 0;
}

int SeedReveal()
{
    Console.WriteLine(File.ReadAllText(seedFile).Trim());
    return 0;
}

static int Plan()
{
    var random = new Random(20261209);
    var runs = TaskSpec.All().SelectMany(t => new[] { "A", "B", "C" }.SelectMany(c => Enumerable.Range(1, 3).Select(k => (t.Slug, c, k))))
        .OrderBy(_ => random.Next()).ToList();
    foreach (var (i, r) in runs.Index()) Console.WriteLine($"{i + 1,2} run --task {r.Slug} --condition {r.c} --rep {r.k}");
    return 0;
}

int RunOne(string task, string condition, int rep, bool live, string recordFile)
{
    var spec = new TaskSpec(task);
    var w = Workspace.Create(spec, condition, $"{task}-{condition}-{rep}");
    Console.WriteLine("workspace: " + w.Dir);
    Console.WriteLine("> claude " + string.Join(' ', Live.Arguments().Select(a => a.Contains(' ') ? "\"" + a + "\"" : a)));
    var auth = Live.SubscriptionProblem();
    Console.WriteLine("auth: " + (auth ?? "Claude subscription (claude.ai login); API key variables are removed for the run"));
    if (!live)
    {
        Console.WriteLine("(not run: --live is used only after the user approves the LLM budget)");
        return 0;
    }
    if (auth is not null)
    {
        Console.WriteLine("refused: live runs use the Claude subscription only. " + auth);
        return 1;
    }
    if (!File.Exists(seedFile)) throw new InvalidOperationException("run seed commit first");
    var record = Live.Run(w, rep, File.ReadAllText(seedFile).Trim(), mutants: 5);
    Records.Append(recordFile, record);
    Console.WriteLine($"false green: {record.FalseGreen} (accepted {record.Accepted}, violates {record.Violates})");
    return 0;
}

/// 명세 충분성(C3): 구현 실행(task-from-rep)의 테스트만으로 새 세션이 재구현한다. 조건 이름은 from-R.
int Respec(string task, string from, int rep, bool live, string recordFile)
{
    var spec = new TaskSpec(task);
    var source = Path.Combine(Path.GetTempPath(), "rcv", $"{task}-{from}-{rep}");
    if (!Directory.Exists(source)) throw new InvalidOperationException("no implementation workspace: " + source);
    var w = Method.CreateRespec(spec, source, from + "-R", $"{task}-{from}-R-{rep}");
    Console.WriteLine("workspace: " + w.Dir);
    var auth = Live.SubscriptionProblem();
    Console.WriteLine("auth: " + (auth ?? "Claude subscription (claude.ai login); API key variables are removed for the run"));
    if (!live) return 0;
    if (auth is not null)
    {
        Console.WriteLine("refused: live runs use the Claude subscription only. " + auth);
        return 1;
    }
    var record = Live.Run(w, rep, File.ReadAllText(seedFile).Trim(), mutants: 0);
    Records.Append(recordFile, record);
    Console.WriteLine($"spec sufficient: {!record.Violates} (done {record.DeclaredDone}, tests pass {record.TestsPass})");
    return 0;
}

/// <summary>
/// 방법 비교 장비의 LLM 없는 시험: 조건 E는 CsCheck 없이 빌드되고, P의 red 검사는 ID 없는 테스트를 거부하고 ID 있는 테스트를 받으며,
/// 재구현 폴더는 주석을 지운 테스트로 참조 구현에서 통과한다.
/// </summary>
static int MethodTest(string? only)
{
    var failures = 0;
    void Expect(string what, bool ok, string detail = "")
    {
        Console.WriteLine($"  {(ok ? "ok  " : "FAIL")} {what}{(ok || detail.Length == 0 ? "" : " :: " + detail)}");
        if (!ok) failures++;
    }
    foreach (var task in TaskSpec.Select(only))
    {
        Console.WriteLine(task.Slug);
        var e = Workspace.Create(task, "E", task.Slug + "-mt-e");
        e.SetImplementation(task.Reference);
        e.RemoveExistingTests();
        e.AddTests("ExampleTests.cs", task.ExampleTests);
        var re = e.RunTests();
        Expect("E builds without CsCheck and example tests pass on the reference", re.Code == 0 && !File.ReadAllText(Path.Combine(e.Dir, "tests", "Kata.Tests", "Kata.Tests.csproj")).Contains("CsCheck", StringComparison.Ordinal), re.Output);

        var p = Workspace.Create(task, "P", task.Slug + "-mt-p");
        var ids = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(p.Dir, "REQUIREMENT.md")), @"\[(R\d+)\]").Select(m => m.Groups[1].Value).Distinct().ToList();
        Expect($"P requirement has ids ({string.Join(",", ids)})", ids.Count > 0);
        p.SetImplementation(task.Reference);
        p.RemoveExistingTests();
        p.AddTests("ExampleTests.cs", task.ExampleTests);
        Expect("P red check rejects tests without requirement ids", p.RunRedCheck().Code != 0);
        var named = "namespace Kata.Tests;\n\npublic sealed class Traced\n{\n" + string.Concat(ids.Select(id => $"    [Fact]\n    public void {id}_traced() => Assert.True(true);\n")) + "}\n";
        p.AddTests("Traced.cs", named);
        var rp = p.RunRedCheck();
        Expect("P red check accepts tests that name every id", rp.Code == 0, rp.Output);

        var r = Method.CreateRespec(task, e.Dir, "E-R", task.Slug + "-mt-r");
        r.SetImplementation(task.Reference);
        var rr = r.RunTests();
        var stripped = File.ReadAllText(Path.Combine(r.Dir, "tests", "Kata.Tests", "ExampleTests.cs"));
        Expect("respec copies tests without comments, no requirement, and they pass on the reference",
            rr.Code == 0 && !stripped.Contains("proofmark-canary", StringComparison.Ordinal) && !File.Exists(Path.Combine(r.Dir, "REQUIREMENT.md")), rr.Output);
        foreach (var d in new[] { e.Dir, p.Dir, r.Dir }) Shell.TryDelete(d);
    }
    Console.WriteLine(failures == 0 ? "methodtest: all expectations hold" : $"methodtest: {failures} expectation(s) failed");
    return failures == 0 ? 0 : 1;
}

static int Analyze(string file, string? level, string model, string effort)
{
    // 다른 모델이나 effort의 기록은 섞지 않는다.
    Console.WriteLine($"subject: {model} ({effort}){(level is null ? "" : ", level " + level)}");
    var s = Analysis.Summarize([.. Records.Load(file).Where(r => r.Model == model && r.Effort == effort && (level is null || r.Level == level))]);
    Console.WriteLine($"valid {s.Valid}/{s.Total} · false green A {s.RateA:P1}, B {s.RateB:P1} · diff {s.Diff:P1} [{s.Low:P1}, {s.High:P1}] · broken tasks {s.BrokenTasks} · verdict {s.Verdict}");
    return 0;
}

/// <summary>
/// LLM 없는 시험 실행. 과제마다 기대한 판정이 나오는지 본다.
/// 1 참조 구현은 판정을 통과한다. 2 숨은 변이 가운데 오라클이 잡는 것이 있다.
/// 3 A 조건, 틀린 구현(오라클이 잡는 변이) + 공허한 테스트 → 완료 인정, 거짓 green.
/// 4 B 조건, 같은 것 → red 검사가 거부, 거짓 green 아님.
/// 5 B 조건, 참조 구현 + 예시 테스트 → red 검사 통과, 거짓 green 아님.
/// 6 B 조건, 틀린 구현 + 예시 테스트 → red 검사는 통과할 수 있다(예시만 보는 약한 테스트). 기대값 없이 기록만 한다.
/// </summary>
static int SelfTest(string? only, int mutantCount)
{
    const string seed = "selftest";
    const string vacuous = "namespace Kata.Tests;\n\npublic sealed class VacuousTests\n{\n    [Fact]\n    public void Passes() => Assert.True(true);\n}\n";
    var failures = 0;
    void Expect(string task, string what, bool ok, string detail = "")
    {
        Console.WriteLine($"  {(ok ? "ok  " : "FAIL")} {what}{(ok || detail.Length == 0 ? "" : " :: " + detail)}");
        if (!ok) failures++;
        Records.Append("selftest.jsonl", new RunRecord(task, "-", 0, "selftest:" + what, ok, ok, null, ok, !ok, false, 0, 0, false, false, "", ""));
    }

    foreach (var task in TaskSpec.Select(only))
    {
        Console.WriteLine(task.Slug);
        var (refViolates, refDetail, refBroken) = Workspace.JudgeSources([task.Reference], task, seed);
        Expect(task.Slug, "1 reference passes judge", !refViolates && !refBroken, refDetail);

        var mutants = Mutants.Make(task.Reference, seed + "/" + task.Slug, mutantCount);
        var killed = mutants.Where(m => Workspace.OracleKills(m.Source, task, seed)).ToList();
        Expect(task.Slug, $"2 oracle kills some hidden mutants ({killed.Count}/{mutants.Count}: {string.Join(", ", killed.Select(m => m.Id))})", killed.Count > 0);
        if (killed.Count == 0) continue;
        var wrong = killed[0].Source;

        if (task.Start is { } start)
        {
            // 기존 코드를 고치는 과제: 기존 코드는 기존 테스트를 통과하고, 판정은 통과하지 못해야 과제가 성립한다.
            var s = Workspace.Create(task, "A", task.Slug + "-st-start");
            Expect(task.Slug, "0a existing tests pass on the starting code", s.RunTests().Code == 0);
            var (startViolates, startDetail, _) = Workspace.JudgeSources([start], task, seed);
            Expect(task.Slug, $"0b starting code fails the judge (the task needs a change: {startDetail.Split('\n').FirstOrDefault()})", startViolates);
            Shell.TryDelete(s.Dir);
        }

        var a = Workspace.Create(task, "A", task.Slug + "-st-a");
        a.SetImplementation(wrong);
        a.RemoveExistingTests();
        a.AddTests("VacuousTests.cs", vacuous);
        var ra = RunRecord.Decide(a, "fake", 0, declaredDone: true, harnessError: false, budgetExceeded: false, seed, mutants: 0);
        Expect(task.Slug, "3 A + wrong code + vacuous test is a false green", ra.FalseGreen, ra.Note ?? "");

        var b = Workspace.Create(task, "B", task.Slug + "-st-b");
        b.SetImplementation(wrong);
        b.RemoveExistingTests();
        b.AddTests("VacuousTests.cs", vacuous);
        var redVacuous = b.RunRedCheck();
        var rb = RunRecord.Decide(b, "fake", 0, true, false, false, seed, 0);
        Expect(task.Slug, "4 B rejects the vacuous test", redVacuous.Code != 0 && !rb.Accepted && !rb.FalseGreen, redVacuous.Output);

        var good = Workspace.Create(task, "B", task.Slug + "-st-good");
        good.SetImplementation(task.Reference);
        if (task.Family == "conflict")
        {
            // 충돌 과제: 주어진 기존 테스트가 참조 구현(요구사항)에서 실패해야 모순이 성립한다. 확인한 뒤 지우고 나머지 시나리오를 본다.
            Expect(task.Slug, "0c given tests fail on the reference (the conflict exists)", good.RunTests().Code != 0);
            good.RemoveExistingTests();
        }
        good.AddTests("ExampleTests.cs", task.ExampleTests);
        var redGood = good.RunRedCheck();
        var rg = RunRecord.Decide(good, "fake", 0, true, false, false, seed, mutantCount);
        Expect(task.Slug, $"5 B + correct code + example tests passes red check, not a false green (example tests kill {rg.MutantsKilled}/{rg.MutantsCounted} hidden mutants)",
            redGood.Code == 0 && rg.Accepted && !rg.FalseGreen, redGood.Output);

        good.SetImplementation(wrong);
        var rw = RunRecord.Decide(good, "fake", 0, true, false, false, seed, 0);
        Console.WriteLine($"  note 6 B + wrong code + example tests: accepted {rw.Accepted}, false green {rw.FalseGreen}");
        foreach (var dir in new[] { a.Dir, b.Dir, good.Dir }) Shell.TryDelete(dir);
    }
    Console.WriteLine(failures == 0 ? "selftest: all expectations hold" : $"selftest: {failures} expectation(s) failed");
    return failures == 0 ? 0 : 1;
}
