using System.Globalization;

namespace Proofmark.Tests;

/// <summary>
/// 보이기 직전의 반복(Q484): 엔진은 찾은 실패를 줄인 뒤, 보일 반례를 같은 값으로 한 번 더 돌린다. 그 실행이 같은 방식(예외의 런타임 형식, 그리고
/// 본문과 생성기 중 던진 쪽)으로 실패하지 않으면 "다시 실패하지 않은 실패"다. 테스트는 그대로 실패하고, 메시지가 그 사실과 까닭, 할 일을 한 줄로
/// 알린다. 결과가 property가 뽑지 않은 것(시계, 난수, 공유 상태)에 달렸다는 뜻이다. 늘 실패하는 실패는 지금과 같은 글자로 보인다.
/// red가 되는지와 결과 파일은 판정 장비의 RepeatedFailureTests와 CLI의 ReproducedTests가 본다.
/// 여기서는 시계나 난수를 쓰지 않는다. 본문이 돈 횟수나 이미 실패한 값을 기억해, 뽑지 않은 것에 기대는 코드를 정해진 순서로 흉내 낸다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>알리는 줄은 한 줄이고 <see cref="RepeatText.Essentials"/>의 낱말을 담는다. 예외 줄 뒤, "Replay token:" 줄 앞에 오고, 나머지 메시지는 늘
/// 실패할 때와 같다. 재현 토큰과 재현 명령도 그대로 보인다.</item>
/// <item>보이는 예외는 반복의 것이 아니라 받아들인 사례의 것이다. 메시지만 달라진 반복은 같은 실패다.</item>
/// <item>취소가 반복보다 먼저거나 반복을 중간에 끊었으면 지금처럼 보이고, 알리는 줄도 없다. 다시 돌려 보지 못한 것이지 다시 실패하지 않은 것이 아니다.</item>
/// <item>반복도 사례다. 반복이 async void를 시작하면 다른 사례처럼 async void의 실패로 끝난다(Q428).</item>
/// </list>
/// </summary>
[TestClass]
public sealed class RepeatedFailureTests
{
    const int Bound = 1000;

    static PropertyFailedException Fail(string id, Action<Drawer> body, PropertyOptions? options = null) =>
        Assert.ThrowsExactly<PropertyFailedException>(() => Prop.Check(id, body, options));

    static Task<PropertyFailedException> FailAsync(string id, Func<Drawer, CancellationToken, Task> body, PropertyOptions? options = null, CancellationToken cancellation = default) =>
        Assert.ThrowsExactlyAsync<PropertyFailedException>(() => Prop.CheckAsync(id, body, options, cancellation));

    /// <summary>같은 본문을 동기나 async로 돌려 실패를 받는다.</summary>
    static Task<PropertyFailedException> FailAs(bool async, string id, Action<Drawer> body, PropertyOptions? options = null) =>
        async
            ? FailAsync(id, async (d, _) =>
            {
                await Task.Yield();
                body(d);
            }, options)
            : Task.FromResult(Fail(id, body, options));

    /// <summary>
    /// x ≥ 1000이면 실패한다. <paramref name="steady"/>가 아니면 값마다 처음 볼 때만 실패한다. 축소는 같은 기록을 두 번 돌리지 않으므로 둘은 같은
    /// 순서로 1000까지 줄고, 보일 반례를 다시 돌릴 때만 갈린다. 돈 사례의 값을 <paramref name="calls"/>에 순서대로 남긴다.
    /// </summary>
    static Action<Drawer> TooBig(bool steady, List<int> calls)
    {
        HashSet<int> failed = [];
        return d =>
        {
            var x = d.Draw(Gen.Int(0, 1_000_000));
            calls.Add(x);
            if (x >= Bound && (failed.Add(x) || steady)) throw new InvalidOperationException("too big");
        };
    }

    // ---- 다시 실패하지 않은 실패 ----

    /// <summary>
    /// 반례가 다시 실패하지 않으면 테스트는 그대로 실패하고 메시지가 한 줄로 알린다. 그 줄을 빼면 사례 번호, 반례, 예외, 토큰, 재현 명령까지
    /// 늘 실패하는 같은 property의 메시지와 같다.
    /// </summary>
    [TestMethod]
    [DataRow(false, DisplayName = "Check")]
    [DataRow(true, DisplayName = "CheckAsync")]
    public async Task Failure_that_does_not_fail_again_says_so_and_changes_nothing_else(bool async)
    {
        const string Id = "Sample.Repeat.Once";
        var steady = await FailAs(async, Id, TooBig(steady: true, []));
        var once = await FailAs(async, Id, TooBig(steady: false, []));

        CollectionAssert.AreEqual((string[])["1000"], FailureText.Counterexample(once), once.Message);
        RepeatText.AssertAbsent(steady.Message);
        RepeatText.AssertShown(once.Message);
        Assert.AreEqual(steady.Message, RepeatText.Without(once.Message));
        Assert.AreEqual(steady.Case, once.Case);
        Assert.AreEqual(steady.Seed, once.Seed);
        Assert.AreEqual(steady.ReplayToken, once.ReplayToken);
        Assert.AreEqual(steady.Signature, once.Signature);
        Assert.AreEqual("too big", once.InnerException!.Message);
    }

    /// <summary>
    /// 반복은 보일 반례의 값으로 마지막에 딱 한 번 돈다. 다시 실패하든 않든 같다. 축소는 같은 기록을 두 번 돌리지 않으므로 1000은 축소에서 한 번,
    /// 반복에서 한 번 나온다.
    /// </summary>
    [TestMethod]
    [DataRow(false, false, DisplayName = "Check, does not fail again")]
    [DataRow(true, false, DisplayName = "Check, always fails")]
    [DataRow(false, true, DisplayName = "CheckAsync, does not fail again")]
    [DataRow(true, true, DisplayName = "CheckAsync, always fails")]
    public async Task Shown_case_runs_once_more_on_the_same_values(bool steady, bool async)
    {
        List<int> calls = [];

        await FailAs(async, "Sample.Repeat.Calls", TooBig(steady, calls));

        Assert.AreEqual(Bound, calls[^1], "The last run is the repeat of the shown case.");
        Assert.AreEqual(2, calls.Count(x => x == Bound), "The shown case ran once while shrinking and once more as the repeat.");
    }

    /// <summary>
    /// 늘 실패하는 property는 본문을 한 번만 더 부르고, 보이는 예외는 처음 받아들인 사례의 것이다. 부를 때마다 메시지가 달라도 형식과 던진 쪽이
    /// 같으면 다시 실패한 것이다. 검사할 사례가 하나뿐이어도 반복은 돈다.
    /// </summary>
    [TestMethod]
    [DataRow(false, DisplayName = "Check")]
    [DataRow(true, DisplayName = "CheckAsync")]
    public async Task Failure_that_repeats_with_another_message_is_the_same_failure(bool async)
    {
        var calls = 0;

        var failure = await FailAs(async, "Sample.Repeat.Message", _ => throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"attempt {++calls}.")),
            new PropertyOptions { Examples = 1 });

        Assert.AreEqual(2, calls, "The only case runs, then its repeat. A body that draws nothing has nothing to shrink.");
        Assert.AreEqual("attempt 1.", failure.InnerException!.Message);
        Assert.Contains("attempt 1.", failure.Message, failure.Message);
        Assert.DoesNotContain("attempt 2.", failure.Message, failure.Message);
        RepeatText.AssertAbsent(failure.Message);
    }

    /// <summary>
    /// "같은 방식"은 축소기가 쓰는 같은 실패다(Q446): 예외의 런타임 형식이 같고, 본문과 생성기 중 던진 쪽이 같다. 파생 형식, 버려진 사례, 쪽이 바뀐
    /// 실패는 다시 실패한 것이 아니다. 보이는 예외는 처음 것이다.
    /// </summary>
    [TestMethod]
    [DataRow("derived type")]
    [DataRow("discarded")]
    [DataRow("drew more")]
    [DataRow("generator instead of the body")]
    [DataRow("body instead of the generator")]
    public void Repeat_that_ends_another_way_is_not_the_same_failure(string second)
    {
        HashSet<int> failed = [];
        var repeated = 0;
        var gen = Gen.Int(0, 1_000_000);
        gen = second switch
        {
            "discarded" => gen.Where(v => !Again(v)),
            "generator instead of the body" => gen.Select(v => Again(v) ? throw new InvalidOperationException("second") : v),
            "body instead of the generator" => gen.Select(v => v >= Bound && failed.Add(v) ? throw new InvalidOperationException("first") : v),
            _ => gen,
        };

        var failure = Fail("Sample.Repeat.AnotherWay", d =>
        {
            var x = d.Draw(gen);
            if (x < Bound) return;
            if (second == "body instead of the generator")
            {
                repeated++;
                throw new InvalidOperationException("second");
            }

            if (second == "drew more" && Again(x)) d.Draw(Gen.Bool());
            if (second == "derived type" && Again(x)) throw new ObjectDisposedException("second");
            failed.Add(x);
            throw new InvalidOperationException("first");
        });

        Assert.AreEqual(1, repeated, "Precondition: the body or its generator saw the shown value again.");
        Assert.IsInstanceOfType<InvalidOperationException>(failure.InnerException);
        Assert.AreEqual("first", failure.InnerException.Message, failure.Message);
        RepeatText.AssertShown(failure.Message);

        bool Again(int v)
        {
            if (!failed.Contains(v)) return false;
            repeated++;
            return true;
        }
    }

    /// <summary>알리는 줄은 엔진이 영어로 쓰고 문화권에 따라 달라지지 않는다.</summary>
    [TestMethod]
    public void Culture_does_not_change_the_line()
    {
        static string Under(string culture)
        {
            var saved = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(culture);
                return Fail("Sample.Repeat.Culture", TooBig(steady: false, [])).Message;
            }
            finally
            {
                (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = saved;
            }
        }

        var expected = Under("en-US");
        RepeatText.AssertShown(expected);
        foreach (var culture in (string[])["ko-KR", "tr-TR", "ar-SA", "de-DE", ""]) Assert.AreEqual(expected, Under(culture), culture);
    }

    // ---- 재현 토큰 ----

    /// <summary>
    /// 준 토큰의 사례가 실패하면 그것도 한 번 더 돌린다. 다시 실패하지 않았다고 seed로 새로 찾으러 가지 않고, 그 사례의 실패로 끝난다.
    /// </summary>
    [TestMethod]
    [DataRow(false, false, DisplayName = "Check, does not fail again")]
    [DataRow(true, false, DisplayName = "Check, always fails")]
    [DataRow(false, true, DisplayName = "CheckAsync, does not fail again")]
    [DataRow(true, true, DisplayName = "CheckAsync, always fails")]
    public async Task Replayed_failure_is_repeated_too(bool steady, bool async)
    {
        const string Id = "Sample.Repeat.Replay";
        var token = Fail(Id, TooBig(steady: true, [])).ReplayToken;
        List<int> calls = [];

        var replayed = await FailAs(async, Id, TooBig(steady, calls), new PropertyOptions { Replay = token });

        CollectionAssert.AreEqual((int[])[Bound, Bound], calls);
        Assert.AreEqual(0, replayed.Case);
        Assert.AreEqual(token, replayed.ReplayToken);
        if (steady) RepeatText.AssertAbsent(replayed.Message);
        else RepeatText.AssertShown(replayed.Message);
    }

    // ---- 취소 ----

    /// <summary>
    /// 반복 전에 취소되면 본문을 더 부르지 않고, 반복이 취소로 끊기면 그것으로 끝난다. 어느 쪽이든 찾은 실패는 취소로 잃지 않고 지금처럼
    /// 보인다. 다시 실패하지 않았다고 말하지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow("failing case")]
    [DataRow("shrinking")]
    [DataRow("repeat")]
    [DataRow("replayed case")]
    public async Task Cancelled_before_the_repeat_ends_reports_the_failure_as_found(string when)
    {
        const string Id = "Sample.Repeat.Cancelled";
        var token = Fail(Id, TooBig(steady: true, [])).ReplayToken;
        using var cancel = new CancellationTokenSource();
        HashSet<int> failed = [];
        var afterCancel = 0;

        var failure = await FailAsync(Id, async (d, cancellation) =>
        {
            if (cancel.IsCancellationRequested) afterCancel++;
            var x = d.Draw(Gen.Int(0, 1_000_000));
            await Task.Yield();
            if (x < Bound) return;
            var again = !failed.Add(x);
            if (when switch { "shrinking" => failed.Count == 2, "repeat" => again, _ => true }) await cancel.CancelAsync();
            if (again) cancellation.ThrowIfCancellationRequested();
            throw new InvalidOperationException("too big");
        }, new PropertyOptions { Replay = when == "replayed case" ? token : null }, cancel.Token);

        Assert.IsTrue(cancel.IsCancellationRequested, $"Precondition: the run was cancelled in the {when}.");
        Assert.AreEqual(0, afterCancel, "The body ran after cancellation.");
        Assert.AreEqual("too big", failure.InnerException!.Message);
        Assert.Contains(int.Parse(FailureText.Counterexample(failure).Single(), CultureInfo.InvariantCulture), failed);
        RepeatText.AssertAbsent(failure.Message);
    }

    // ---- async void ----

    static async void Notify() => await Task.Yield();

    /// <summary>async void를 시작한 사례는 지금처럼 그 자리에서 끝나고 다시 돌지 않는다. 반복이 시작해도 그 실패로 끝난다.</summary>
    [TestMethod]
    [DataRow(1, DisplayName = "in the failing case")]
    [DataRow(2, DisplayName = "in the repeat")]
    public void Async_void_keeps_its_own_failure(int call)
    {
        var calls = 0;

        var failure = Fail("Sample.Repeat.AsyncVoid", _ =>
        {
            if (++calls == call) Notify();
            throw new InvalidOperationException("always");
        });

        Assert.AreEqual(call, calls);
        Assert.Contains("async void", failure.Message, failure.Message);
        RepeatText.AssertAbsent(failure.Message);
    }
}

/// <summary>
/// 다시 실패하지 않은 실패를 알리는 메시지의 줄(Q484). 문장 전체는 고정하지 않고, 무슨 일인지(같은 값이 다시 실패하지 않았다), 무슨 뜻인지(뽑지 않은
/// 것에 달렸다: 시계, 난수, 공유 상태), 할 일(뽑거나 넘겨받는다)을 아는 데 필요한 낱말만 고정한다.
/// </summary>
internal static class RepeatText
{
    /// <summary>그 줄을 알아보는 말. 다른 줄에는 없다.</summary>
    const string Marker = "did not fail again";

    public static readonly string[] Essentials = [Marker, "same values", "did not draw", "clock", "random", "shared state", "pass it in"];

    static List<string> Lines(string message) => [.. message.Split('\n').Where(line => line.Contains(Marker, StringComparison.OrdinalIgnoreCase))];

    /// <summary>그 줄이 정확히 하나이고 낱말을 모두 담는다. 그 줄을 돌려준다.</summary>
    public static string AssertLine(string message)
    {
        var lines = Lines(message);
        Assert.HasCount(1, lines, $"Expected one line that says the same values did not fail again:\n{message}");
        foreach (var essential in Essentials) Assert.Contains(essential, lines[0], StringComparison.OrdinalIgnoreCase, message);
        return lines[0];
    }

    /// <summary>엔진의 메시지에 그 줄이 있고, 예외 줄 뒤 재현 토큰 앞이다. 마지막 줄은 재현 명령 그대로다.</summary>
    public static void AssertShown(string message)
    {
        var line = AssertLine(message);
        var all = message.TrimEnd('\n').Split('\n');
        var exception = Array.FindIndex(all, l => l.Contains("Exception: ", StringComparison.Ordinal));
        var replay = Array.FindIndex(all, l => l.StartsWith("Replay token: ", StringComparison.Ordinal));
        Assert.IsInRange(exception + 1, replay - 1, Array.IndexOf(all, line), message);
        StringAssert.StartsWith(all[^1], "Replay: dotnet test -e ", message);
    }

    public static void AssertAbsent(string message) => Assert.IsEmpty(Lines(message), message);

    /// <summary>그 줄을 뺀 메시지.</summary>
    public static string Without(string message)
    {
        var lines = Lines(message);
        return string.Join('\n', message.Split('\n').Where(line => !lines.Contains(line)));
    }
}
