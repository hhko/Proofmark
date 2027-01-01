namespace Proofmark.Cli;

/// <summary>거부하지 못한 stub 하나와 그 까닭. Reason은 리포트에 싣는 이름이고, Detail은 새 프로세스가 준 글 그대로다.</summary>
internal sealed record UnrejectedStub(string Stub, string Reason, string Detail);

/// <summary>틀린 코드로 돌리지 않은 까닭.</summary>
internal sealed record NotTried(string Reason, string Detail);

/// <summary>
/// 원래 코드에서 통과한 property 하나가 틀린 코드에서 낸 답(#226). 리포트의 stubs, notRejected, notTried, alwaysBlank가 된다. Lacks는 규칙 1이나 2(<see cref="Rejections"/>)를 채우지 못했는가다. 거짓이면 NotRejected에 남은 것은 이웃이 거부했으므로 고칠 것이 아니다.
/// </summary>
internal sealed record Rejection(int Rejected, int Total, IReadOnlyList<UnrejectedStub> NotRejected, NotTried? NotTried, IReadOnlyList<string> AlwaysBlank, bool Lacks)
{
    /// <summary>엔진 stub을 하나도 거부하지 못해 엉뚱한 답으로 한 번 더 돌렸는가(#368). 수와 NotRejected에는 이미 들어 있다.</summary>
    public bool AskedMore { get; init; }

    public bool IsProven => NotTried is null && !Lacks && AlwaysBlank.Count == 0;

    /// <summary>증명을 막은 까닭의 이름. 표준 오류는 이것만 설명한다.</summary>
    public IEnumerable<string> Obstacles =>
    [
        .. NotTried is { } untried ? [untried.Reason] : Lacks ? NotRejected.Select(s => s.Reason) : [],
        .. NotTried is null && Lacks && AskedMore && NotRejected.Any(static s => s.Reason == Rejections.Passed) ? [ScrambledAnswers.Name] : (string[])[],
        .. AlwaysBlank.Count > 0 ? [Rejections.AlwaysBlank] : (string[])[],
    ];

    /// <summary>똑같이 나쁜 답의 순서. 리포트에 보이는 값으로만 정하므로 받은 차례에 달리지 않는다.</summary>
    public string Content => string.Join('\0', [NotTried?.Reason, NotTried?.Detail, .. NotRejected.SelectMany(s => (string[])[s.Stub, s.Reason, s.Detail]), "", .. AlwaysBlank]);
}

/// <summary>
/// 증명됨의 규칙(Q537). 앱 하나(<see cref="JudgedBuild"/>)의 결과 안에서만 보고, 이번 세션의 빌드마다 따로 본다. 요구사항도 그 빌드의 것이다: #if로 다를 수 있다.
/// <list type="number">
/// <item>property마다 엔진 stub을 하나 이상 단언으로 거부한다. 하나도 거부하지 못한 것은 받은 값에서 셈한 엉뚱한 답(<see cref="ScrambledAnswers"/>)을 거부해도 된다. 이것이 없으면 약한 property가 이웃의 거부로 증명된다.</item>
/// <item>요구사항마다 그것을 검사하는 property가 합쳐 stub을 모두 거부한다. 요구사항이 없는 property는 혼자 모두 거부한다. 이 빌드에서 돌아 원래 코드를 통과한 이웃만 센다.</item>
/// <item>property가 직접 부른 제품 메서드마다, 이 빌드에서 돈 property 가운데 누군가 빈 값이 아닌 답을 보았다. 이것이 없으면 아직 쓰지 않은 메서드를 부른 property가 증명된다.</item>
/// </list>
/// </summary>
internal sealed class Rejections(Evidence evidence, IReadOnlyList<JudgedBuild> judged)
{
    public const string AlwaysBlank = "alwaysBlank", Passed = "passed";

    static readonly Rejection NoResult = new(0, 0, [], new("no-result", "the run gave no result of this property on wrong code"), [], Lacks: true);

    readonly ILookup<Guid, App> apps = judged.Select(one => new App(one, evidence)).ToLookup(app => app.Build);

    /// <summary>
    /// 이번 세션에서 통과한 property의 답. 빌드나 앱이 여럿이면 하나를 통째로 준다: 증명되지 않은 것이 먼저고, 그 가운데 거부한 수가 적은 것이 먼저다. 결과가 없는 빌드가 있으면 그것도 답이다.
    /// </summary>
    public Rejection Of(string id) => evidence.BuildsOf(id).SelectMany(build => apps[build].SelectMany(app => app.Of(id)).DefaultIfEmpty(NoResult))
        .DefaultIfEmpty(NoResult).OrderBy(answer => answer.IsProven).ThenBy(answer => answer.Rejected).ThenBy(answer => answer.Content, StringComparer.Ordinal).First();

    /// <summary>
    /// 증명을 막은 까닭마다 뜻과 할 일. 까닭의 이름은 리포트의 것이고, 이번 실행에 나온 것만 준다. "이 판이 다루지 않는다"와 "약하다"를 섞어 말하지 않는다(Q666).
    /// </summary>
    public static IEnumerable<string> Explain(IEnumerable<Rejection> answers)
    {
        HashSet<string> found = [with(StringComparer.Ordinal), .. answers.SelectMany(answer => answer.Obstacles)];
        return Meanings.Where(meaning => found.Contains(meaning.Reason)).Select(meaning => meaning.Text);
    }

    static readonly (string Reason, string Text)[] Meanings =
    [
        (Passed, "\"passed\" means that the property also holds on wrong code: \"default\" makes the methods of your product give a blank value (0, false, null, \"\", an empty list), and \"negative\" makes them give -1. Assert something that such an answer breaks. Once the property rejects at least one of them itself, a property with the same [Requirement] can reject the rest."),
        (ScrambledAnswers.Name, "\"scrambled\" is wrong code that runs only when a property rejected neither of those: it makes the methods of your product give an answer computed from what they receive, but not the right one, and a method without an answer changes the arrays and lists it receives in the same way. It never makes or changes an object of your product, so a method that gives one still gives a blank value. To reject it is enough for the property itself. The properties with its [Requirement], or the property alone without one, still have to reject \"default\" and \"negative\"."),
        ("not-called", "\"not-called\" means that the property ran no method of your product that can be made wrong: constructors and auto-properties stay as they are. Assert something that a method of your product gives. A project that uses a test framework or Proofmark is not part of the product."),
        ("threw", "\"threw\" means that the property ended with an exception on wrong code, not with a failed assertion. Assert on the answer before you use it, for example its count before its first item."),
        ("no-answer", "\"no-answer\" means that the property failed on wrong code after Proofmark gave null for an answer, because it cannot make an object of that type. Its detail names the type. A failure on null says nothing about the property. Let the method give a value or a type of your product that holds what you assert."),
        ("endless", "\"endless\" means that the property did not end in time on wrong code and was stopped. Bound the loop that waits for an answer of your product."),
        ("out-of-memory", "\"out-of-memory\" means that the property reached the memory limit on wrong code. Bound what grows with an answer of your product."),
        ("crashed", "\"crashed\" means that wrong code ended the process or used up the stack before the property gave a result, for example by a recursion without an end. Assert on the answer before you use it."),
        ("unsupported", "a property with notTried \"unsupported\" was not run on wrong code, because it may do more than compute and this version cannot check that. The property is not wrong. Its detail names what stands in the way."),
        ("fails-alone", "a property with notTried \"fails-alone\" does not pass when only its method is called on your code, so it depends on another test or on set-up code. Let it make what it needs."),
        ("no-stub", "a property with notTried \"no-stub\" was not run on wrong code, because its test project has no product code that can be made wrong. Its detail names why."),
        ("no-result", "a property with notTried \"no-result\" passed, but the run has no result of it on wrong code. Run proofmark test again."),
        (AlwaysBlank, AlwaysBlank + " names the methods of your product that the property calls and that gave only a blank value in this whole run (0, false, null, \"\", an empty list). Implement them, or draw values for which they give something else."),
    ];

    static string ReasonOf(StubResult stub) => !stub.WrongCodeRan ? "not-called" : stub.Why switch
    {
        Unrejected.Passed => Passed,
        Unrejected.NotByAssertion => "threw",
        Unrejected.NoAnswer => "no-answer",
        Unrejected.Stopped => "endless",
        Unrejected.OutOfMemory => "out-of-memory",
        Unrejected.Ended => "crashed",
        _ => throw new InvalidOperationException($"No name for {stub.Why}."),
    };

    static string ReasonOf(Unasked why) => why switch
    {
        Unasked.LeftOut => "unsupported",
        Unasked.FailsAlone => "fails-alone",
        Unasked.NoWrongCode => "no-stub",
        _ => throw new InvalidOperationException($"No name for {why}."),
    };

    /// <summary>앱 하나의 결과. 요구사항마다 거부한 stub과, 빈 값이 아닌 답을 낸 메서드를 먼저 모은다.</summary>
    sealed class App
    {
        readonly Evidence evidence;
        readonly ILookup<string, FreshVerdict> verdicts;
        readonly HashSet<(string Requirement, string Stub)> rejected = [];
        readonly HashSet<string> gaveValue = [with(StringComparer.Ordinal)];

        public App(JudgedBuild judged, Evidence evidence)
        {
            (Build, this.evidence, verdicts) = (judged.Build, evidence, judged.Verdicts.ToLookup(v => v.Id, StringComparer.Ordinal));
            foreach (var verdict in judged.Verdicts)
            {
                if (evidence.In(Build, verdict.Id).Count > 0) gaveValue.UnionWith(verdict.Called.Where(c => c.GaveNonBlank).Select(c => c.Name));
                if (!evidence.HasPassed(Build, verdict.Id)) continue;
                foreach (var stub in verdict.Stubs.Where(s => s.IsRejected)) rejected.UnionWith(evidence.CoversIn(Build, verdict.Id).Select(requirement => (requirement, stub.Stub)));
            }
        }

        public Guid Build { get; }

        public IEnumerable<Rejection> Of(string id) => verdicts[id].Select(Answer).DefaultIfEmpty(NoResult);

        Rejection Answer(FreshVerdict verdict)
        {
            List<string> blank = [.. verdict.Called.Select(c => c.Name).Where(name => !gaveValue.Contains(name)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
            // stub이 하나도 없으면 "모두 거부했다"가 저절로 참이다. 물어본 것이 아니다.
            if (verdict.Why is not null || verdict.Stubs.Count == 0)
                return new(0, 0, [], new(ReasonOf(verdict.Why ?? Unasked.NoWrongCode), verdict.Text), blank, Lacks: true);
            var requirements = evidence.CoversIn(Build, verdict.Id);
            var isComplete = verdict.Stubs.All(stub => requirements.Count == 0 ? stub.IsRejected : requirements.All(requirement => rejected.Contains((requirement, stub.Stub))));
            // 더 돌린 틀린 코드(#368)의 거부는 이 property 자신의 몫만 채운다. 요구사항에 모으지 않으므로 isComplete에는 들지 않는다.
            StubResult[] all = [.. verdict.Stubs, .. verdict.More];
            var own = all.Count(static s => s.IsRejected);
            return new(own, all.Length, [.. all.Where(static s => !s.IsRejected).Select(static s => new UnrejectedStub(s.Stub, ReasonOf(s), s.Text))], null, blank, Lacks: own == 0 || !isComplete) { AskedMore = verdict.More.Count > 0 };
        }
    }
}
