using System.Collections;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Proofmark.Tests;

/// <summary>
/// 재현 토큰: 실패 하나를 한 줄로 담고, 그 토큰으로 다시 돌리면 같은 반례가 나온다(`crit:det.replay-token`, `ADR 0022`).
/// 토큰은 셸, 환경 변수, 특성 인자에 그대로 붙여 넣을 수 있는 문자만 쓴다. 망가진 토큰과 다른 property의 토큰은 사례를 돌리기 전에 거부하고,
/// 생성기가 바뀌어 맞지 않는 토큰은 실패로 멈추지 않고 seed로 다시 찾는다.
/// 환경 변수를 바꾸는 테스트가 있으므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class ReplayTokenTests
{
    const string ReplayVariable = "PROOFMARK_REPLAY";

    /// <summary>토큰의 문자: 영문자, 숫자, 점, 밑줄, 하이픈. 셸(sh, PowerShell, cmd)이 따옴표 없이 그대로 넘기고, C# 문자열에서 이스케이프가 필요 없다.</summary>
    static readonly Regex SafeToken = new("^[A-Za-z0-9._-]+$", RegexOptions.CultureInvariant);

    /// <summary>
    /// 사례마다 뽑은 값을 실패 메시지의 반례와 같은 글자로 담는다. 축소(#54)가 실패한 뒤에도 후보를 돌리므로 마지막 사례가 반례라는 보장은 없다.
    /// 반례는 실패 메시지에서 읽는다(<see cref="FailureText.Counterexample(PropertyFailedException)"/>).
    /// </summary>
    sealed class Cases
    {
        public List<List<string>> All { get; } = [];

        public List<string> Last => All[^1];

        public List<string> Start()
        {
            List<string> values = [];
            All.Add(values);
            return values;
        }
    }

    /// <summary>
    /// 반례를 찾기까지 여러 사례를 돌리는 property. 정수, 64비트 양 끝까지 걸친 정수 리스트, 불리언을 뽑는다.
    /// 판정은 뽑은 값에만 달려 있다(사례 번호나 실행 이력에 기대면 재생이 다른 사례를 볼 수 있다).
    /// </summary>
    static Action<Drawer> Several(Cases cases) => d =>
    {
        var values = cases.Start();
        var count = d.Draw(Gen.Int(0, 5));
        values.Add(count.ToString(CultureInfo.InvariantCulture));
        values.Add(ValueText.Of(d.Draw(Gen.List(Gen.Long(long.MinValue, long.MaxValue), 0, 4))));
        var flag = d.Draw(Gen.Bool());
        values.Add(flag ? "true" : "false");
        if (count == 5 && flag) throw new InvalidOperationException("count 5 with the flag");
    };

    /// <summary>값 하나를 뽑고, 크면 실패한다.</summary>
    static Action<Drawer> OneDraw(Cases cases, int max, int failFrom) => d =>
    {
        var values = cases.Start();
        var x = d.Draw(Gen.Int(0, max));
        values.Add(x.ToString(CultureInfo.InvariantCulture));
        if (x >= failFrom) throw new InvalidOperationException("too big");
    };

    static PropertyFailedException Fail(string id, Action<Drawer> body, PropertyOptions? options = null) =>
        Assert.ThrowsExactly<PropertyFailedException>(() => Prop.Check(id, body, options));

    /// <summary>실패를 하나 만들어 그 토큰과 보인 반례를 돌려준다.</summary>
    static (string Token, List<string> Values, PropertyFailedException Failure) Original(string id, PropertyOptions? options = null)
    {
        var cases = new Cases();
        var failure = Fail(id, Several(cases), options);
        var token = failure.ReplayToken;
        Assert.IsNotNull(token);
        return (token, FailureText.Counterexample(failure), failure);
    }

    static void WithVariable(string name, string? value, Action action)
    {
        var saved = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
        try
        {
            action();
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, saved);
        }
    }

    // ---- 같은 반례를 다시 만든다 ----

    [TestMethod]
    public void Replaying_the_token_draws_the_same_values_and_fails_the_same_way()
    {
        var cases = new Cases();
        var original = Fail("Sample.Replay.Several", Several(cases));
        Assert.IsGreaterThan(0, original.Case, "Precondition: the failure must come after the first case, so replaying it differs from rerunning the default seed.");
        var token = original.ReplayToken;
        Assert.IsNotNull(token);

        var again = new Cases();
        var replayed = Fail("Sample.Replay.Several", Several(again), new PropertyOptions { Replay = token });

        var counterexample = FailureText.Counterexample(original);
        Assert.IsTrue(cases.All.Any(values => values.SequenceEqual(counterexample)), "Precondition: the counterexample is a case the run drew.");
        CollectionAssert.AreEqual(counterexample, again.All[0], "The replay must draw the failing case first.");
        CollectionAssert.AreEqual(counterexample, again.Last, "The replay must fail on the same values.");
        Assert.AreEqual(original.InnerException!.GetType(), replayed.InnerException!.GetType());
        Assert.AreEqual(token, replayed.ReplayToken);
        Assert.AreEqual(original.Signature, replayed.Signature);
        Assert.AreEqual(original.PropertyId, replayed.PropertyId);
    }

    [TestMethod]
    public void Same_failure_gives_the_same_token_and_signature_every_time()
    {
        var first = Original("Sample.Replay.Stable");
        var second = Original("Sample.Replay.Stable");

        Assert.AreEqual(first.Token, second.Token);
        Assert.IsFalse(string.IsNullOrEmpty(first.Failure.Signature));
        Assert.AreEqual(first.Failure.Signature, second.Failure.Signature);
    }

    /// <summary>토큰과 서명은 문화권에 따라 달라지지 않는다. tr-TR은 대소문자 변환이, ar-SA와 de-DE는 숫자 형식이 다르다.</summary>
    [TestMethod]
    public void Culture_does_not_change_the_token_or_the_signature()
    {
        static (string Token, string? Signature) Under(string culture)
        {
            var (savedCulture, savedUi) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(culture);
                var (token, _, failure) = Original("Sample.Replay.Culture");
                return (token, failure.Signature);
            }
            finally
            {
                (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (savedCulture, savedUi);
            }
        }

        var expected = Under("en-US");
        foreach (var culture in (string[])["de-DE", "tr-TR", "ar-SA", "ko-KR", ""]) Assert.AreEqual(expected, Under(culture), culture);
    }

    [TestMethod]
    public void Token_of_an_explored_failure_replays_without_exploring()
    {
        var cases = new Cases();
        var failure = Fail("Sample.Replay.Explored", Several(cases), new PropertyOptions { Explore = true, Examples = 1000 });
        var token = failure.ReplayToken;
        Assert.IsNotNull(token);

        var again = new Cases();
        Fail("Sample.Replay.Explored", Several(again), new PropertyOptions { Replay = token });

        CollectionAssert.AreEqual(FailureText.Counterexample(failure), again.All[0]);
    }

    [TestMethod]
    public void Token_of_a_failure_under_an_explicit_seed_replays()
    {
        foreach (var seed in (ulong[])[0, 1, ulong.MaxValue, 0x8000_0000_0000_0000])
        {
            var cases = new Cases();
            var failure = Fail("Sample.Replay.Seeded", Several(cases), new PropertyOptions { Seed = seed, Examples = 1000 });
            var token = failure.ReplayToken;
            Assert.IsNotNull(token, $"seed {seed}");

            var again = new Cases();
            Fail("Sample.Replay.Seeded", Several(again), new PropertyOptions { Replay = token });

            CollectionAssert.AreEqual(FailureText.Counterexample(failure), again.All[0], $"seed {seed}");
        }
    }

    /// <summary>값을 하나도 뽑지 않고 실패한 property도 토큰이 있다. 빈 선택 기록이 경계다.</summary>
    [TestMethod]
    public void Failure_that_draws_nothing_has_a_token_that_replays()
    {
        var runs = 0;
        var failure = Fail("Sample.Replay.NoDraw", _ =>
        {
            runs++;
            throw new InvalidOperationException("always");
        });
        var token = failure.ReplayToken;
        Assert.IsNotNull(token);
        Assert.IsTrue(SafeToken.IsMatch(token), token);

        runs = 0;
        var replayed = Fail("Sample.Replay.NoDraw", _ =>
        {
            runs++;
            throw new InvalidOperationException("always");
        }, new PropertyOptions { Replay = token });

        Assert.AreEqual(2, runs, "Replaying a failing token runs the recorded case and its repeat, and stops there.");
        Assert.AreEqual(token, replayed.ReplayToken);
    }

    /// <summary>검사한 사례가 없어 실패하면 다시 만들 반례가 없으므로 토큰도 없다.</summary>
    [TestMethod]
    public void Failure_without_a_checked_case_has_no_token()
    {
        var failure = Fail("Sample.Replay.NothingChecked", d => d.Draw(Gen.Int(0, 10).Where(_ => false)));

        Assert.AreEqual(-1, failure.Case);
        Assert.IsNull(failure.ReplayToken);
    }

    [TestMethod]
    public void Replay_of_a_fixed_bug_passes()
    {
        var (token, _, _) = Original("Sample.Replay.Fixed");
        var again = new Cases();

        Prop.Check("Sample.Replay.Fixed", d =>
        {
            var values = again.Start();
            var count = d.Draw(Gen.Int(0, 5));
            values.Add(count.ToString(CultureInfo.InvariantCulture));
            d.Draw(Gen.List(Gen.Long(long.MinValue, long.MaxValue), 0, 4));
            d.Draw(Gen.Bool());
        }, new PropertyOptions { Replay = token });

        Assert.AreEqual("5", again.All[0][0], "The replay must still draw the recorded case first.");
    }

    [TestMethod]
    public async Task Async_replay_draws_the_same_values()
    {
        var (token, values, _) = Original("Sample.Replay.Async");
        var again = new Cases();
        var sync = Several(again);

        await Assert.ThrowsExactlyAsync<PropertyFailedException>(() => Prop.CheckAsync("Sample.Replay.Async", async (d, _) =>
        {
            await Task.Yield();
            sync(d);
        }, new PropertyOptions { Replay = token }));

        CollectionAssert.AreEqual(values, again.All[0]);
    }

    /// <summary>재생 문맥도 실행 하나에 묶인다. 같은 토큰을 여러 스레드에서 동시에 재생해도 값이 섞이지 않는다.</summary>
    [TestMethod]
    public void Concurrent_replays_do_not_share_state()
    {
        var (token, values, _) = Original("Sample.Replay.Concurrent");
        var replays = new Cases[16];

        Parallel.For(0, replays.Length, new ParallelOptions { MaxDegreeOfParallelism = 16 }, i =>
        {
            replays[i] = new Cases();
            Fail("Sample.Replay.Concurrent", Several(replays[i]), new PropertyOptions { Replay = token });
        });

        foreach (var replay in replays) CollectionAssert.AreEqual(values, replay.All[0]);
    }

    /// <summary>
    /// 생성기가 바뀌어 기록이 맞지 않으면(여기서는 값을 하나 더 뽑아 기록이 모자란다) 실패로 멈추지 않고 토큰의 seed로 다시 찾는다.
    /// 다시 찾은 실패는 새 토큰을 받고, 그 토큰은 바뀐 생성기에서 재생된다. 낡았다는 보고는 리포트가 맡는다(CLI 테스트).
    /// </summary>
    [TestMethod]
    public void Stale_token_falls_back_to_its_seed_and_reports_a_new_token()
    {
        var old = new Cases();
        var staleToken = Fail("Sample.Replay.Stale", OneDraw(old, 9, 5)).ReplayToken;
        Assert.IsNotNull(staleToken);

        static Action<Drawer> TwoDraws(Cases cases) => d =>
        {
            var values = cases.Start();
            var x = d.Draw(Gen.Int(0, 9));
            var y = d.Draw(Gen.Int(0, 9));
            values.Add(x.ToString(CultureInfo.InvariantCulture));
            values.Add(y.ToString(CultureInfo.InvariantCulture));
            if (x >= 5) throw new InvalidOperationException("too big");
        };

        var searched = new Cases();
        var failure = Fail("Sample.Replay.Stale", TwoDraws(searched), new PropertyOptions { Replay = staleToken });
        var fresh = failure.ReplayToken;

        Assert.IsNotNull(fresh);
        Assert.AreNotEqual(staleToken, fresh);
        var again = new Cases();
        Fail("Sample.Replay.Stale", TwoDraws(again), new PropertyOptions { Replay = fresh });
        CollectionAssert.AreEqual(FailureText.Counterexample(failure), again.All[0]);
    }

    // ---- 토큰의 글자 ----

    /// <summary>한 줄, 안전한 문자만, 형식 버전으로 시작한다(`pm1.`). 64비트 양 끝의 값과 긴 기록도 줄바꿈 없이 담는다.</summary>
    [TestMethod]
    public void Token_is_one_line_of_shell_safe_characters_with_a_format_version()
    {
        List<string> tokens =
        [
            Original("Sample.Replay.Chars").Token,
            Fail("Sample.Replay.Extremes", d =>
            {
                d.Draw(Gen.Long(long.MinValue, long.MaxValue));
                if (d.Draw(Gen.List(Gen.Long(long.MinValue, long.MaxValue), 32, 32)).Count == 32) throw new InvalidOperationException("long record");
            }, new PropertyOptions { Seed = ulong.MaxValue }).ReplayToken!,
        ];

        foreach (var token in tokens)
        {
            Assert.IsTrue(SafeToken.IsMatch(token), token);
            StringAssert.StartsWith(token, "pm1.");
            Assert.IsFalse(token.EndsWith('.') || token.EndsWith('-'), token);
        }
    }

    /// <summary>실제 셸에 따옴표 없이 넘겨도 바뀌지 않는다. Windows는 cmd와 (있으면) PowerShell, 그 밖은 sh.</summary>
    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void Token_survives_a_shell_unquoted()
    {
        var token = Original("Sample.Replay.Shell").Token;

        List<(string Shell, string Arguments)> shells = [];
        if (OperatingSystem.IsWindows()) shells.Add(("cmd.exe", $"/d /c echo {token}"));
        else shells.Add(("/bin/sh", $"-c \"printf '%s\\n' {token}\""));
        if (OnPath("pwsh")) shells.Add(("pwsh", $"-NoProfile -NonInteractive -Command Write-Output {token}"));

        foreach (var (shell, arguments) in shells)
        {
            var (exitCode, output) = Run(shell, arguments);
            Assert.AreEqual(0, exitCode, $"{shell}: {output}");
            Assert.AreEqual(token, output.Trim(), shell);
        }
    }

    /// <summary>C# 문자열 리터럴과 특성 인자에 그대로 넣을 수 있다. 이스케이프가 없어 값이 글자 그대로다.</summary>
    [TestMethod]
    public void Token_is_a_valid_attribute_argument_as_is()
    {
        var token = Original("Sample.Replay.Attribute").Token;

        var tree = CSharpSyntaxTree.ParseText($$"""[System.ComponentModel.Description("{{token}}")] class C { }""");

        Assert.IsEmpty(tree.GetDiagnostics().ToList());
        var literal = tree.GetRoot().DescendantNodes().OfType<LiteralExpressionSyntax>().Single();
        Assert.AreEqual(token, literal.Token.ValueText);
        Assert.AreEqual($"\"{token}\"", literal.Token.Text);
    }

    // ---- 망가진 토큰, 다른 property의 토큰 ----

    /// <summary>망가진 토큰은 사례를 돌리기 전에 거부한다. 조용히 보통 탐색으로 넘어가면 재현했다고 착각한다.</summary>
    [TestMethod]
    public void Malformed_tokens_are_rejected_before_any_case_runs()
    {
        var token = Original("Sample.Replay.Malformed").Token;
        List<string> malformed =
        [
            "", " ", "pm1", "pm1.", "pm.", "x", "pm1..", token.ToUpperInvariant(), "PM1." + token[4..],
            token[..(token.Length / 2)] + " " + token[(token.Length / 2)..],
            token[..(token.Length / 2)] + "\n" + token[(token.Length / 2)..],
            token.Replace('p', 'ｐ'), // 전각 p
            token + "A", token + ".", token + "-", token + token,
            "\"" + token + "\"",
        ];

        foreach (var text in malformed) AssertRejected("Sample.Replay.Malformed", text);
    }

    /// <summary>잘린 토큰(터미널 줄바꿈, 복사 실수)은 더 짧은 다른 기록으로 읽히지 않고 거부된다.</summary>
    [TestMethod]
    public void Every_truncation_of_a_token_is_rejected()
    {
        var token = Original("Sample.Replay.Truncated").Token;

        for (var length = 0; length < token.Length; length++) AssertRejected("Sample.Replay.Truncated", token[..length]);
    }

    /// <summary>
    /// 글자 하나를 잘못 옮긴 토큰은 다른 기록으로 읽히지 않고 거부된다. base64의 마지막 글자처럼 버려지는 비트가 있는 인코딩도
    /// 글자가 다르면 다른 토큰이다.
    /// </summary>
    [TestMethod]
    public void Every_single_character_typo_is_rejected()
    {
        var token = Original("Sample.Replay.Typo").Token;

        for (var i = 0; i < token.Length; i++)
        {
            foreach (var substitute in Substitutes(token[i]))
            {
                var typo = string.Concat(token.AsSpan(0, i), [substitute], token.AsSpan(i + 1));
                AssertRejected("Sample.Replay.Typo", typo);
            }
        }
    }

    static IEnumerable<char> Substitutes(char c)
    {
        if (char.IsAsciiLetterLower(c)) yield return char.ToUpperInvariant(c);
        if (char.IsAsciiLetterUpper(c)) yield return char.ToLowerInvariant(c);
        if (char.IsAsciiDigit(c)) yield return (char)('0' + ((c - '0' + 1) % 10));
        yield return c switch { '.' => '_', '_' => '-', '-' => '.', 'A' => 'B', _ => 'A' };
        yield return c == 'Q' ? 'R' : 'Q';
    }

    /// <summary>새 형식 버전의 토큰은 망가진 것이 아니라 이 엔진이 읽지 못하는 버전이라고 알린다.</summary>
    [TestMethod]
    public void Token_of_an_unknown_format_version_names_the_version()
    {
        var token = Original("Sample.Replay.Version").Token;

        var error = AssertRejected("Sample.Replay.Version", "pm2." + token[4..]);

        StringAssert.Contains(error.Message, "version");
    }

    /// <summary>터미널에서 복사할 때 따라오는 앞뒤 공백과 줄바꿈은 토큰이 아니다.</summary>
    [TestMethod]
    public void Surrounding_white_space_is_ignored()
    {
        var (token, values, _) = Original("Sample.Replay.Spaces");

        foreach (var text in (string[])[token + "\n", token + "\r\n", "  " + token + " ", "\t" + token])
        {
            var again = new Cases();
            Fail("Sample.Replay.Spaces", Several(again), new PropertyOptions { Replay = text });
            CollectionAssert.AreEqual(values, again.All[0], $"[{text}]");
        }
    }

    /// <summary>다른 property의 토큰을 코드로 주면 사례를 돌리기 전에 거부한다. 다른 property의 기록이 우연히 맞아 엉뚱한 반례가 나오지 않는다.</summary>
    [TestMethod]
    public void Token_of_another_property_is_rejected_in_options()
    {
        var token = Original("Sample.Replay.Owner").Token;

        AssertRejected("Sample.Replay.Other", token);
    }

    /// <summary>같은 seed와 같은 본문이라도 property가 다르면 토큰과 서명이 다르다.</summary>
    [TestMethod]
    public void Different_properties_never_share_a_token_or_a_signature()
    {
        var options = new PropertyOptions { Seed = 42 };
        var a = Original("Sample.Replay.TwinA", options);
        var b = Original("Sample.Replay.TwinB", options);

        CollectionAssert.AreEqual(a.Values, b.Values, "Precondition: the same seed and body draw the same values.");
        Assert.AreNotEqual(a.Token, b.Token);
        Assert.AreNotEqual(a.Failure.Signature, b.Failure.Signature);
    }

    [TestMethod]
    public void Replay_cannot_be_combined_with_a_seed_or_exploration()
    {
        var token = Original("Sample.Replay.Options").Token;

        Assert.ThrowsExactly<ArgumentException>(() => Prop.Check("Sample.Replay.Options", _ => { }, new PropertyOptions { Replay = token, Seed = 1 }));
        Assert.ThrowsExactly<ArgumentException>(() => Prop.Check("Sample.Replay.Options", _ => { }, new PropertyOptions { Replay = token, Explore = true }));
    }

    static ArgumentException AssertRejected(string id, string text)
    {
        var ran = false;
        var error = Assert.Throws<ArgumentException>(() => Prop.Check(id, _ => ran = true, new PropertyOptions { Replay = text }), $"[{text}]");
        Assert.IsFalse(ran, $"[{text}] ran a case before it was rejected.");
        return error;
    }

    // ---- 환경 변수로 주기 ----

    [TestMethod]
    public void Token_in_the_environment_replays_its_property()
    {
        var (token, values, _) = Original("Sample.Replay.Environment");
        var again = new Cases();

        WithVariable(ReplayVariable, token, () => Fail("Sample.Replay.Environment", Several(again)));

        CollectionAssert.AreEqual(values, again.All[0]);
    }

    /// <summary>
    /// 환경 변수는 실행 전체에 걸리고, 필터가 여러 property를 고를 수 있다. 토큰의 주인이 아닌 property는 토큰 없이 평소대로 돈다.
    /// </summary>
    [TestMethod]
    public void Token_in_the_environment_leaves_other_properties_alone()
    {
        var token = Original("Sample.Replay.EnvironmentOwner").Token;
        static Action<Drawer> Passing(List<int> drawn) => d => drawn.Add(d.Draw(Gen.Int(0, 1_000_000)));
        List<int> alone = [];
        Prop.Check("Sample.Replay.EnvironmentBystander", Passing(alone));

        List<int> withToken = [];
        WithVariable(ReplayVariable, token, () => Prop.Check("Sample.Replay.EnvironmentBystander", Passing(withToken)));

        CollectionAssert.AreEqual(alone, withToken);
    }

    /// <summary>환경 변수의 토큰이 망가졌으면 조용히 평소대로 돌지 않고, 그 변수 이름을 알리며 멈춘다. property의 실패로 세지 않는다.</summary>
    [TestMethod]
    public void Malformed_token_in_the_environment_stops_the_run_and_names_the_variable()
    {
        var ran = false;
        Exception? error = null;

        WithVariable(ReplayVariable, "pm1.not-a-token", () =>
        {
            try
            {
                Prop.Check("Sample.Replay.EnvironmentMalformed", _ => ran = true);
            }
            catch (Exception thrown)
            {
                error = thrown;
            }
        });

        Assert.IsNotNull(error, "A malformed PROOFMARK_REPLAY must not let the property run as usual.");
        Assert.IsNotInstanceOfType<PropertyFailedException>(error);
        StringAssert.Contains(error.Message, ReplayVariable);
        Assert.IsFalse(ran);
    }

    // ---- 실패 메시지 ----

    /// <summary>
    /// 실패 메시지는 property ID, 최소 반례, 예외, 재현 토큰, 그대로 붙여 넣을 재현 방법 한 줄 순서다(`ADR 0025`).
    /// 반례의 값은 문화권과 관계없이 같은 글자로 쓴다. 재현 방법은 마지막 줄의 `dotnet test -e PROOFMARK_REPLAY=<토큰>`이다(Q386). `VAR=값 명령` 형태는 sh에서만 돌고,
    /// `-e`는 어느 셸에서나 같다.
    /// </summary>
    [TestMethod]
    public void Failure_message_lists_ID_counterexample_exception_token_and_replay_line_in_order()
    {
        var (savedCulture, savedUi) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("de-DE");
            // 늘 실패하므로 축소(#54)는 두 값을 가장 작은 값(1000000, 1.5)까지 줄인다. 메시지는 그 사례를 보인다.
            var drawn = (Big: 1_000_000, Price: 1.5m);
            var failure = Fail("Sample.Replay.Message", d =>
            {
                d.Draw(Gen.Int(1_000_000, 1_999_999));
                d.Draw(Gen.Int(1, 99).Select(c => c + 0.5m));
                throw new InvalidOperationException("message marker");
            });
            var message = failure.Message;
            var token = failure.ReplayToken!;
            var big = drawn.Big.ToString(CultureInfo.InvariantCulture);
            var price = drawn.Price.ToString(CultureInfo.InvariantCulture);

            int[] positions =
            [
                message.IndexOf("Sample.Replay.Message", StringComparison.Ordinal),
                message.IndexOf(big, StringComparison.Ordinal),
                message.IndexOf(price, StringComparison.Ordinal),
                message.IndexOf(typeof(InvalidOperationException).FullName!, StringComparison.Ordinal),
                message.IndexOf("message marker", StringComparison.Ordinal),
                message.IndexOf(token, StringComparison.Ordinal),
                message.LastIndexOf(ReplayVariable + "=" + token, StringComparison.Ordinal),
            ];

            Assert.IsTrue(positions.All(p => p >= 0), $"{string.Join(", ", positions)}\n{message}");
            CollectionAssert.AreEqual(positions.Order().ToList(), positions.ToList(), message);
            Assert.IsFalse(message.Contains(drawn.Price.ToString(CultureInfo.CurrentCulture), StringComparison.Ordinal), message);
            // 재현 명령은 사람이 읽는 마지막 줄이다. 실행기가 안쪽 예외를 같은 줄에 잇지 않도록 메시지가 줄바꿈으로 끝나는 것은 허용한다.
            var replayLine = message.TrimEnd('\n').Split('\n')[^1];
            StringAssert.Contains(replayLine, $"dotnet test -e {ReplayVariable}={token}");
            Assert.IsFalse(replayLine.TrimStart().StartsWith(ReplayVariable + "=", StringComparison.Ordinal), $"Not every shell accepts a leading assignment: {replayLine}");
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (savedCulture, savedUi);
        }
    }

    /// <summary>
    /// 실행기가 보이는 실패에서도 재현 줄은 그대로 붙여 넣을 수 있는 명령이다(Q386). 실행기는 Message만 보이지 않고 안쪽 예외를 잇는다.
    /// exception.ToString()은 이 런타임에서 " ---> 안쪽 예외"를 다음 줄에 쓰지만, MSTest는 예외 사슬을 "형식: 메시지"끼리 " ---> "로
    /// 같은 줄에 잇는다(실제 MSTest 소비자 프로젝트의 출력). 그러면 Message의 마지막 줄인 재현 명령 뒤에 꼬리가 붙는다.
    /// 두 모양 모두, 동기와 async 본문, 어설션 예외와 일반 예외 모두에서 토큰이 든 줄은 명령으로 끝나야 한다.
    /// </summary>
    [TestMethod]
    [DataRow(false, DisplayName = "assertion in a synchronous body")]
    [DataRow(true, DisplayName = "exception in an async body")]
    public void Replay_line_stays_a_bare_command_when_the_runner_prints_the_exception(bool async)
    {
        static IEnumerable<Exception> Chain(Exception? e)
        {
            for (; e is not null; e = e.InnerException) yield return e;
        }

        var failure = async
            ? Assert.ThrowsExactly<PropertyFailedException>(() => Prop.CheckAsync("Sample.Replay.Rendered", (d, _) =>
            {
                d.Draw(Gen.Int(0, 9));
                throw new InvalidOperationException("always");
            }).GetAwaiter().GetResult())
            : Fail("Sample.Replay.Rendered", d =>
            {
                d.Draw(Gen.Int(0, 9));
                Assert.Fail("always");
            });
        var command = $"dotnet test -e {ReplayVariable}={failure.ReplayToken}";

        string[] renderings =
        [
            failure.ToString(),
            string.Join(" ---> ", Chain(failure).Select(e => e.GetType().FullName + ": " + e.Message)),
        ];

        foreach (var rendered in renderings)
        {
            var lines = rendered.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Contains(ReplayVariable + "=", StringComparison.Ordinal)).ToList();
            Assert.IsNotEmpty(lines, rendered);
            foreach (var line in lines)
                Assert.IsTrue(line.TrimEnd().EndsWith(command, StringComparison.Ordinal), $"The replay line has text after the command:\n{line}");
        }
    }

    // ---- 도움 ----

    static bool OnPath(string program) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Any(dir => File.Exists(Path.Combine(dir, program)) || File.Exists(Path.Combine(dir, program + ".exe")));

    static (int ExitCode, string Output) Run(string fileName, string arguments)
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(fileName, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
            UseShellExecute = false,
        })!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        return (process.ExitCode, output.Result + error.Result);
    }

    /// <summary>
    /// 반례를 글자로 만드는 일이 뽑은 값을 건드리지 않는다. 엔진은 본문이 뽑은 값을 뽑는 순간 글자로 만드는데, 열거형이면 끝까지
    /// 열거한다. 한 번만 열거할 수 있는 시퀀스는 본문에 오기 전에 소비되고, 무한 시퀀스(무작위 흐름 같은 생성기)는 통과할 사례에서도
    /// 끝나지 않는다. 그 값을 한 번 쓰는 본문은 통과해야 한다.
    /// </summary>
    [TestMethod]
    public void Showing_a_drawn_sequence_does_not_consume_it()
    {
        Prop.Check("Sample.Replay.OneShotSequence", d =>
        {
            var items = d.Draw(Gen.Int(1, 3).Select(n => (IEnumerable<int>)new OneShot(n)));
            Assert.IsGreaterThan(0, items.Count());
        });
    }

    /// <summary>
    /// Q393: 열거하지 않는 시퀀스는 형식 이름 없이 "&lt;sequence, not enumerated&gt;"로 보인다. 지연 시퀀스의 형식은 런타임 내부의 반복기라
    /// 이름이 런타임 버전마다 달라질 수 있고, 그러면 같은 실패의 리포트 바이트가 달라진다.
    /// </summary>
    [TestMethod]
    public void Sequence_that_is_not_enumerated_is_shown_without_a_type_name()
    {
        var failure = Assert.ThrowsExactly<PropertyFailedException>(() => Prop.Check("Sample.Replay.LazySequence", d =>
        {
            d.Draw(Gen.Int(1, 3).Select(n => Enumerable.Range(0, n).Select(i => i * 2)));
            throw new InvalidOperationException("always");
        }));

        StringAssert.Contains(failure.Message, "Counterexample:\n  <sequence, not enumerated>\n");
    }

    /// <summary>한 번만 열거할 수 있는 시퀀스. 두 번째 열거는 던진다.</summary>
    sealed class OneShot(int count) : IEnumerable<int>
    {
        bool used;

        public IEnumerator<int> GetEnumerator()
        {
            if (used) throw new InvalidOperationException("This sequence can be enumerated only once.");
            used = true;
            return Enumerable.Range(1, count).GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
