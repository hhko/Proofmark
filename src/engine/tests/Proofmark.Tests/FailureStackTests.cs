using System.Globalization;
using System.Text.RegularExpressions;

namespace Proofmark.Tests;

/// <summary>
/// 실패 메시지의 스택은 사용자 코드에서 시작한다(`ADR draft-engine-entry`, #116, Q451). 테스트 프레임워크가 보이는 텍스트(예외의 ToString과
/// StackTrace, 안쪽 예외의 StackTrace)에 남는 Proofmark 프레임은 본문을 부른 엔진 프레임 하나뿐이다. 본문은 같은 스레드에서 직접 부르므로
/// 런타임은 예외를 잡은 그 프레임을 남긴다(Q451이 받아들임). 동기 본문은 안쪽 스택의 맨 끝에 하나, async 본문은 안쪽 스택의 맨 끝과 바깥 스택의
/// 테스트 메서드 바로 앞에 같은 메서드가 하나씩이다. 그 밖의 엔진 프레임(PropertyRun, PropertyEntry, Gen, Drawer)과 생성된
/// Proofmark.Generated 프레임은 없다. 사용자 본문과 테스트 메서드의 프레임은 파일과 줄과 함께 남는다.
/// 샘플은 튜토리얼처럼 사용자 네임스페이스(Shop.Tests)에 두고 생성기와 함께 컴파일해 PDB와 함께 불러온다. 샘플은 Debug로 컴파일되어 JIT가
/// 사용자 프레임을 인라인하지 않는다. 엔진 프레임은 계층 JIT의 인라인으로 사라질 수 있으므로 상한(하나)과 자리만 보고, 있어야 한다고 하지 않는다.
/// 초안 밖 가정: Proofmark 프레임은 메서드 이름이 "Proofmark."로 시작하는 프레임이다. 이 작업대(Proofmark.Tests)가 await한 작업을 다시
/// 던질 때 붙는 프레임은 사용자 프로젝트에서는 테스트 프레임워크의 자리이므로 뺀다. System과 테스트 프레임워크의 프레임은 보지 않는다(이슈의
/// 범위 밖). 본문을 부른 프레임은 이름이 아니라 자리(본문 프레임 바로 뒤, 스택의 끝)로 알아본다.
/// </summary>
[TestClass]
public sealed class FailureStackTests
{
    const string File = Sample.DefaultPath;

    const string Type = "Shop.Tests.OrderTotalProperties";

    /// <summary>튜토리얼의 red 단계와 같은 모양: [TestMethod, Proposition] 메서드의 람다 본문이 MSTest 단언으로 실패한다.</summary>
    const string Tutorial = """
        using Microsoft.VisualStudio.TestTools.UnitTesting;

        namespace Shop.Tests;

        [TestClass]
        public sealed class OrderTotalProperties
        {
            public static string? Replay;

            [TestMethod, Proposition]
            public void Total_is_at_least_five() =>
                Prop.Check(d => // test method line
                {
                    var count = d.Draw(Gen.Int(0, 20));
                    Assert.IsGreaterThanOrEqualTo(5, count); // body line
                }, new PropertyOptions { Replay = Replay });

            [TestMethod, Proposition]
            public async Task Total_is_at_least_five_async() =>
                await Prop.CheckAsync(async (d, cancellationToken) =>
                {
                    var count = d.Draw(Gen.Int(0, 20));
                    await Task.Yield();
                    Assert.IsGreaterThanOrEqualTo(5, count);
                });

            [TestMethod, Proposition]
            public void Nothing_checked() =>
                Prop.Check(d => d.Draw(Gen.Int(0, 10).Where(_ => false)));

            [TestMethod, Proposition]
            public void Price_from_cents() =>
                Prop.Check(d =>
                {
                    var price = d.Draw(Gen.Int(0, 100).Select(cents => Price(cents)));
                    Assert.IsGreaterThanOrEqualTo(0m, price);
                });

            static decimal Price(int cents) => cents >= 0 ? throw new ArgumentOutOfRangeException(nameof(cents), "no price") : cents;

            [TestMethod, Proposition]
            public void Reversed_range() =>
                Prop.Check(d => d.Draw(Gen.Int(5, 1)));

            [TestMethod, Proposition]
            public void Missing_selector() =>
                Prop.Check(d => d.Draw(Gen.Int(0, 9).Select<int>(null!)));

            [TestMethod, Proposition]
            public void No_values() =>
                Prop.Check(d => d.Draw(Gen.Element<int>()));
        }
        """;

    static readonly Regex FramePattern = new(@"^\s*at (?<method>.+?)(?: in (?<file>.+):line (?<line>\d+))?\s*$", RegexOptions.CultureInvariant);

    [TestMethod]
    public void Tutorial_red_failure_shows_only_the_engine_frame_that_ran_the_body()
    {
        AssertOnlyBodyCaller(Fail("Total_is_at_least_five"), $"{Type}.Total_is_at_least_five(", async: false);
    }

    [TestMethod]
    public void Tutorial_red_failure_keeps_the_body_and_test_method_frames_with_their_lines()
    {
        var shown = Fail("Total_is_at_least_five");

        var body = UserFrame(shown.Inner, "<Total_is_at_least_five>b__", "user body");
        Assert.AreEqual(LineOf("// body line"), body.Line, body.ToString());
        var test = UserFrame(shown.Outer, $"{Type}.Total_is_at_least_five(", "test method");
        Assert.AreEqual(LineOf("// test method line"), test.Line, test.ToString());

        StringAssert.Contains(shown.All, body.ToString());
        StringAssert.Contains(shown.All, test.ToString());
    }

    [TestMethod]
    public void Async_red_failure_shows_only_the_engine_frame_that_ran_the_body()
    {
        var shown = Fail("Total_is_at_least_five_async");

        AssertOnlyBodyCaller(shown, $"{Type}.Total_is_at_least_five_async(", async: true);
        UserFrame(shown.Inner, "<Total_is_at_least_five_async>b__", "user body");
        UserFrame(shown.Outer, $"{Type}.Total_is_at_least_five_async(", "test method");
    }

    /// <summary>검사한 사례가 없어 실패하면 안쪽 예외가 없다. 본문이 던진 것이 아니므로 바깥 스택에 엔진 프레임이 없다.</summary>
    [TestMethod]
    public void Failure_with_no_case_checked_shows_no_Proofmark_frame()
    {
        var shown = Fail("Nothing_checked");

        Assert.IsNull(shown.Failure.InnerException);
        AssertOnlyBodyCaller(shown, $"{Type}.Nothing_checked(", async: false);
        UserFrame(shown.Outer, $"{Type}.Nothing_checked(", "test method");
    }

    /// <summary>재현 토큰으로 다시 만든 실패는 축소를 거치지 않고 그 사례에서 바로 던진다. 그 길에도 본문을 부른 프레임만 남는다.</summary>
    [TestMethod]
    public void Replayed_failure_shows_only_the_engine_frame_that_ran_the_body()
    {
        using var sample = Load();
        var token = sample.Failure("Total_is_at_least_five").ReplayToken;
        sample.Assembly.GetType(Type)!.GetField("Replay")!.SetValue(null, token);

        var shown = Show(sample.Failure("Total_is_at_least_five"));

        Assert.AreEqual(token, shown.Failure.ReplayToken);
        AssertOnlyBodyCaller(shown, $"{Type}.Total_is_at_least_five(", async: false);
        UserFrame(shown.Inner, "<Total_is_at_least_five>b__", "user body");
        UserFrame(shown.Outer, $"{Type}.Total_is_at_least_five(", "test method");
    }

    /// <summary>사용자 함수가 생성기 안(Select)에서 던지면 엔진의 Draw와 Select가 사용자 프레임 사이에 있다. 그것은 보이지 않는다.</summary>
    [TestMethod]
    public void Failure_inside_a_generator_shows_no_engine_frame_between_user_frames()
    {
        var shown = Fail("Price_from_cents");

        Assert.IsInstanceOfType<ArgumentOutOfRangeException>(shown.Failure.InnerException);
        AssertOnlyBodyCaller(shown, $"{Type}.Price_from_cents(", async: false);
        UserFrame(shown.Inner, $"{Type}.Price(", "user function");
        UserFrame(shown.Inner, "<Price_from_cents>b__", "user body");
    }

    /// <summary>
    /// 본문이 생성기를 잘못 만들면(범위가 뒤집힘, 선택 함수가 null, 값이 없음) 엔진의 인자 검사가 던진다. 잘못은 그것을 부른 사용자 줄에 있으므로
    /// 스택은 그 줄에서 시작하고, 인자를 검사한 Gen 프레임은 보이지 않는다(Q451: 본문을 부른 프레임 밖의 Gen 프레임은 없다).
    /// </summary>
    [TestMethod]
    [DataRow("Reversed_range")]
    [DataRow("Missing_selector")]
    [DataRow("No_values")]
    public void Argument_error_from_a_generator_starts_at_the_users_call(string member)
    {
        var shown = Fail(member);

        Assert.IsInstanceOfType<ArgumentException>(shown.Failure.InnerException);
        AssertOnlyBodyCaller(shown, $"{Type}.{member}(", async: false);
        UserFrame(shown.Inner, $"<{member}>b__", "user body");
    }

    static LoadedSample Load() => Sample.Compile(Tutorial).Load(symbols: true);

    /// <summary>샘플을 불러 둔 채로 실패의 텍스트를 읽는다. 내린 뒤에는 샘플 프레임의 줄을 찾지 못할 수 있다.</summary>
    static Shown Fail(string member)
    {
        using var sample = Load();
        return Show(sample.Failure(member));
    }

    /// <summary>"at", "in", "line"은 런타임이 UI 문화권으로 쓴다. 고정 문화권에서 읽는다.</summary>
    static Shown Show(PropertyFailedException failure)
    {
        var saved = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        try
        {
            return new(failure, failure.ToString(), failure.StackTrace ?? string.Empty, failure.InnerException?.StackTrace ?? string.Empty);
        }
        finally
        {
            CultureInfo.CurrentUICulture = saved;
        }
    }

    /// <summary>
    /// Q451의 기대를 테스트 프레임워크가 보일 수 있는 텍스트 셋 모두에서 본다.
    /// 안쪽 스택: 엔진 프레임은 많아야 하나이고, 있으면 마지막 프레임이며 바로 앞이 사용자 프레임(본문)이다. 곧 본문을 부른 프레임이고, 사용자
    /// 프레임은 모두 그 앞에 있다.
    /// 바깥 스택: 동기 본문이면 엔진 프레임이 없다. async 본문이면 많아야 하나이고, 있으면 맨 위에서 테스트 메서드 프레임 바로 앞이며 안쪽 스택에
    /// 엔진 프레임이 있으면 그것과 같은 메서드다(본문을 부른 async 메서드가 다시 던진 자리).
    /// ToString(): 보이는 엔진 프레임은 안쪽 스택의 것과 바깥 스택의 것뿐이다.
    /// </summary>
    static void AssertOnlyBodyCaller(Shown shown, string testMethod, bool async)
    {
        var inner = Frames(shown.Inner);
        var outer = Frames(shown.Outer);
        var innerEngine = inner.Where(IsEngine).ToList();
        var outerEngine = outer.Where(IsEngine).ToList();
        var context = $"\n\nInner stack:\n{shown.Inner}\n\nOuter stack:\n{shown.Outer}";

        Assert.IsLessThanOrEqualTo(1, innerEngine.Count, $"The inner stack shows more than the engine frame that ran the body:\n{string.Join("\n", innerEngine)}{context}");
        if (innerEngine.Count == 1)
        {
            var at = inner.IndexOf(innerEngine[0]);
            Assert.AreEqual(inner.Count - 1, at, $"The engine frame is not the last frame of the inner stack: {innerEngine[0]}{context}");
            Assert.IsTrue(at > 0 && IsUser(inner[at - 1]), $"The engine frame does not directly follow the user's body frame: {innerEngine[0]}{context}");
        }

        if (!async)
        {
            Assert.IsEmpty(outerEngine, $"The outer stack of a synchronous body shows engine frames:\n{string.Join("\n", outerEngine)}{context}");
        }
        else
        {
            Assert.IsLessThanOrEqualTo(1, outerEngine.Count, $"The outer stack shows more than the async engine frame that ran the body:\n{string.Join("\n", outerEngine)}{context}");
            if (outerEngine.Count == 1)
            {
                Assert.AreEqual(0, outer.IndexOf(outerEngine[0]), $"The engine frame is not the top of the outer stack: {outerEngine[0]}{context}");
                Assert.IsTrue(outer.Count > 1 && outer[1].Method.StartsWith(testMethod, StringComparison.Ordinal), $"The engine frame is not directly above the test method frame: {outerEngine[0]}{context}");
                if (innerEngine.Count == 1) Assert.AreEqual(innerEngine[0].Method, outerEngine[0].Method, $"The inner and outer engine frames are different methods.{context}");
            }
        }

        CollectionAssert.AreEqual(
            (string[])[.. innerEngine.Concat(outerEngine).Select(f => f.Method)],
            (string[])[.. Frames(shown.All).Where(IsEngine).Select(f => f.Method)],
            $"ToString() shows other engine frames than the two stacks.\n\nFull text:\n{shown.All}");
    }

    /// <summary>엔진과 생성된 코드의 프레임. 이 작업대(Proofmark.Tests)가 다시 던질 때 붙는 프레임은 사용자 프로젝트에서는 테스트 프레임워크의 자리다.</summary>
    static bool IsEngine(Frame frame) => frame.Method.StartsWith("Proofmark.", StringComparison.Ordinal) && !frame.Method.StartsWith("Proofmark.Tests.", StringComparison.Ordinal);

    static bool IsUser(Frame frame) => frame.Method.StartsWith("Shop.Tests.", StringComparison.Ordinal);

    /// <summary>이름에 <paramref name="method"/>가 든 첫 프레임. 샘플의 파일과 줄이 있어야 한다.</summary>
    static Frame UserFrame(string text, string method, string what)
    {
        var frame = Frames(text).FirstOrDefault(f => f.Method.Contains(method, StringComparison.Ordinal));
        Assert.IsNotNull(frame, $"No {what} frame ({method}) in:\n{text}");
        Assert.AreEqual(File, frame.File, $"The {what} frame has no file: {frame}");
        Assert.IsGreaterThan(0, frame.Line ?? 0, $"The {what} frame has no line: {frame}");
        return frame;
    }

    static List<Frame> Frames(string text) =>
    [
        .. text.ReplaceLineEndings("\n").Split('\n')
            .Select(line => FramePattern.Match(line))
            .Where(m => m.Success)
            .Select(m => new Frame(
                m.Groups["method"].Value,
                m.Groups["file"].Success ? m.Groups["file"].Value : null,
                m.Groups["line"].Success ? int.Parse(m.Groups["line"].Value, CultureInfo.InvariantCulture) : null)),
    ];

    /// <summary>샘플 소스에서 표시가 있는 줄의 번호. 작업대가 앞에 붙이는 using 줄만큼 밀린다.</summary>
    static int LineOf(string marker)
    {
        var lines = (Sample.Usings + Tutorial).ReplaceLineEndings("\n").Split('\n');
        return Array.FindIndex(lines, l => l.Contains(marker, StringComparison.Ordinal)) + 1;
    }

    sealed record Shown(PropertyFailedException Failure, string All, string Outer, string Inner);

    sealed record Frame(string Method, string? File, int? Line)
    {
        public override string ToString() => File is null ? Method : $"{Method} in {File}:line {Line}";
    }
}
