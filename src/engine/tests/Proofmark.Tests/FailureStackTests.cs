using System.Globalization;
using System.Text.RegularExpressions;

namespace Proofmark.Tests;

/// <summary>
/// 실패 메시지의 스택은 사용자 코드 줄만 남긴다(`ADR draft-engine-entry`, #116). 테스트 프레임워크가 보이는 텍스트(예외의 ToString과
/// StackTrace, 안쪽 예외의 StackTrace)에 Proofmark 네임스페이스의 프레임(엔진과 생성된 Proofmark.Generated)이 없고, 사용자 본문과 테스트
/// 메서드의 프레임은 파일과 줄과 함께 남는다. 샘플은 튜토리얼처럼 사용자 네임스페이스(Shop.Tests)에 두고 생성기와 함께 컴파일해 PDB와 함께 불러온다.
/// 샘플은 Debug로 컴파일되어 JIT가 사용자 프레임을 인라인하지 않는다. 엔진 프레임은 계층 JIT의 인라인으로 사라질 수 있으므로 없음만 보고,
/// 프레임 수는 세지 않는다.
/// 초안 밖 가정: Proofmark 프레임은 메서드 이름이 "Proofmark."로 시작하는 프레임이다. 이 작업대(Proofmark.Tests)가 await한 작업을 다시
/// 던질 때 붙는 프레임은 사용자 프로젝트에서는 테스트 프레임워크의 자리이므로 뺀다. System과 테스트 프레임워크의 프레임은 보지 않는다(이슈의
/// 범위 밖). 사용자 함수가 생성기 안(Select)에서 던진 실패도 엔진 프레임이 사용자 프레임 사이에 보이지 않는다.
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
        }
        """;

    static readonly Regex FramePattern = new(@"^\s*at (?<method>.+?)(?: in (?<file>.+):line (?<line>\d+))?\s*$", RegexOptions.CultureInvariant);

    [TestMethod]
    public void Tutorial_red_failure_shows_no_Proofmark_frame()
    {
        AssertNoProofmarkFrame(Fail("Total_is_at_least_five"));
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
    public void Async_red_failure_shows_no_Proofmark_frame_and_keeps_the_user_frames()
    {
        var shown = Fail("Total_is_at_least_five_async");

        AssertNoProofmarkFrame(shown);
        UserFrame(shown.Inner, "<Total_is_at_least_five_async>b__", "user body");
        UserFrame(shown.Outer, $"{Type}.Total_is_at_least_five_async(", "test method");
    }

    /// <summary>검사한 사례가 없어 실패하면 안쪽 예외가 없다. 바깥 예외에도 엔진 프레임이 없고 테스트 메서드의 프레임은 남는다.</summary>
    [TestMethod]
    public void Failure_with_no_case_checked_shows_no_Proofmark_frame()
    {
        var shown = Fail("Nothing_checked");

        Assert.IsNull(shown.Failure.InnerException);
        AssertNoProofmarkFrame(shown);
        UserFrame(shown.Outer, $"{Type}.Nothing_checked(", "test method");
    }

    /// <summary>재현 토큰으로 다시 만든 실패는 축소를 거치지 않고 그 사례에서 바로 던진다. 그 길에도 엔진 프레임이 없다.</summary>
    [TestMethod]
    public void Replayed_failure_shows_no_Proofmark_frame()
    {
        using var sample = Load();
        var token = sample.Failure("Total_is_at_least_five").ReplayToken;
        sample.Assembly.GetType(Type)!.GetField("Replay")!.SetValue(null, token);

        var shown = Show(sample.Failure("Total_is_at_least_five"));

        Assert.AreEqual(token, shown.Failure.ReplayToken);
        AssertNoProofmarkFrame(shown);
        UserFrame(shown.Inner, "<Total_is_at_least_five>b__", "user body");
        UserFrame(shown.Outer, $"{Type}.Total_is_at_least_five(", "test method");
    }

    /// <summary>사용자 함수가 생성기 안(Select)에서 던지면 엔진의 Draw와 Select가 사용자 프레임 사이에 있다. 그것도 보이지 않는다.</summary>
    [TestMethod]
    public void Failure_inside_a_generator_shows_no_Proofmark_frame_between_user_frames()
    {
        var shown = Fail("Price_from_cents");

        Assert.IsInstanceOfType<ArgumentOutOfRangeException>(shown.Failure.InnerException);
        AssertNoProofmarkFrame(shown);
        UserFrame(shown.Inner, $"{Type}.Price(", "user function");
        UserFrame(shown.Inner, "<Price_from_cents>b__", "user body");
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

    /// <summary>테스트 프레임워크가 보일 수 있는 텍스트 셋 모두: 예외 전체(안쪽 예외 포함), 바깥 예외의 스택, 안쪽 예외의 스택.</summary>
    static void AssertNoProofmarkFrame(Shown shown)
    {
        foreach (var (what, text) in new[] { ("ToString()", shown.All), ("StackTrace", shown.Outer), ("InnerException.StackTrace", shown.Inner) })
        {
            List<Frame> engine = [.. Frames(text).Where(f => f.Method.StartsWith("Proofmark.", StringComparison.Ordinal) && !f.Method.StartsWith("Proofmark.Tests.", StringComparison.Ordinal))];
            Assert.IsEmpty(engine, $"{what} shows Proofmark frames:\n{string.Join("\n", engine)}\n\nFull text:\n{text}");
        }
    }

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
