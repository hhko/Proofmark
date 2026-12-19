using System.Globalization;

namespace Proofmark.Tests;

/// <summary>
/// 축소(`ADR 0003`): 실패한 property는 처음 찾은 사례가 아니라 선택 기록을 줄여 다시 만든 가장 작은 반례를 보인다. 반례, 실패 메시지의 예외,
/// 재현 토큰은 모두 줄인 사례의 것이고, 같은 seed면 축소의 과정과 결과가 같다(`crit:shrink.minimal`, `crit:det.replay-token`).
/// 여기의 기대값은 선택 기록의 shortlex 순서(짧은 쪽, 같으면 앞에서 처음 다른 값이 작은 쪽)로 가장 작은 실패이고, 사례마다 그 근거를 적는다.
/// 초안 밖 가정(테스트 에이전트, #54):
/// <list type="bullet">
/// <item>"같은 실패"는 처음 찾은 실패와 예외의 형식(런타임 형식)이 같은 실패다. 형식이 다른 실패, 통과, 버려진 사례는 받아들이지 않는다.</item>
/// <item>실패 메시지의 "failed on case N"은 처음 실패한 탐색 사례의 번호 그대로다. 축소한 사례에 번호를 새로 매기지 않는다.</item>
/// <item>재현 토큰이 기록과 맞고 실패하면 그 사례 하나만 돌고 끝난다(다시 줄이지 않는다). 토큰의 사례는 이미 줄인 것이다.</item>
/// <item>CheckAsync가 취소되면 다음 축소 후보를 돌리지 않는다. 이미 찾은 실패는 잃지 않고 그때까지 줄인 반례로 보인다.</item>
/// <item>축소 시도의 상한은 ADR이 정하지 않았으므로 수를 두지 않는다. 끝나는지만 본다.</item>
/// </list>
/// </summary>
[TestClass]
public sealed class ShrinkTests
{
    /// <summary>운에 기대지 않도록 같은 property를 여러 seed로 돌린다. 기대값은 어느 seed에서나 같다.</summary>
    static readonly ulong[] Seeds = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9];

    static PropertyFailedException Fail(string id, Action<Drawer> body, PropertyOptions? options = null) =>
        Assert.ThrowsExactly<PropertyFailedException>(() => Prop.Check(id, body, options));

    /// <summary>seed마다 실패하고, 실패 메시지의 반례가 <paramref name="expected"/>다.</summary>
    static void ShrinksTo(string id, Action<Drawer> body, params string[] expected)
    {
        foreach (var seed in Seeds)
        {
            var failure = Fail(id, body, new PropertyOptions { Seed = seed });
            CollectionAssert.AreEqual(expected, FailureText.Counterexample(failure), $"seed {seed}\n{failure.Message}");
        }
    }

    // ---- 잘 알려진 최소 반례 ----

    /// <summary>x ≥ 1000이면 실패. 0에 가까울수록 작은 선택이므로 가장 작은 실패는 경계 1000이다.</summary>
    [TestMethod]
    public void Int_above_a_bound_shrinks_to_the_bound()
    {
        ShrinksTo("Sample.Shrink.IntAbove", d =>
        {
            if (d.Draw(Gen.Int(0, 1_000_000)) >= 1000) throw new InvalidOperationException("too big");
        }, "1000");
    }

    /// <summary>x ≤ -1000이면 실패. 음수 쪽은 크기를 줄이면 0에 가까워지므로 가장 작은 실패는 -1000이다.</summary>
    [TestMethod]
    public void Int_below_a_negative_bound_shrinks_to_the_bound()
    {
        ShrinksTo("Sample.Shrink.IntBelow", d =>
        {
            if (d.Draw(Gen.Int(-1_000_000, 1_000_000)) <= -1000) throw new InvalidOperationException("too small");
        }, "-1000");
    }

    /// <summary>64비트 전체 범위(부호와 크기를 따로 고르는 경계)에서도 경계까지 줄인다.</summary>
    [TestMethod]
    public void Long_over_the_whole_range_shrinks_to_the_bound()
    {
        ShrinksTo("Sample.Shrink.LongAbove", d =>
        {
            if (d.Draw(Gen.Long(long.MinValue, long.MaxValue)) >= 1L << 40) throw new InvalidOperationException("too big");
        }, (1L << 40).ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// 합이 1000을 넘으면 실패. 원소 하나로 실패하는 리스트([1001])가 원소 둘 이상인 어떤 리스트보다 선택이 적고, 원소 하나면 1001이 가장 작다.
    /// 원소마다 구간이 있으므로 축소는 다른 원소를 통째로 지운다.
    /// </summary>
    [TestMethod]
    public void List_whose_sum_exceeds_a_bound_shrinks_to_one_element()
    {
        ShrinksTo("Sample.Shrink.ListSum", d =>
        {
            if (d.Draw(Gen.List(Gen.Int(0, 1_000_000))).Sum(x => (long)x) > 1000) throw new InvalidOperationException("sum too big");
        }, "[1001]");
    }

    /// <summary>
    /// 앞의 값이 뒤의 범위를 정하는 의존 뽑기(SelectMany). m ≥ 10이면 실패하고 m ≤ n이므로 가장 작은 실패는 n = 10, m = 10이다.
    /// bind 뒤에서도 축소가 유지된다는 것이 `ADR 0003`의 이유 하나다.
    /// </summary>
    [TestMethod]
    public void Dependent_draw_through_SelectMany_shrinks_both_values()
    {
        var pair = Gen.Int(0, 1000).SelectMany(n => Gen.Int(0, n), (n, m) => (n, m));

        ShrinksTo("Sample.Shrink.Dependent", d =>
        {
            if (d.Draw(pair).m >= 10) throw new InvalidOperationException("m too big");
        }, "(10, 10)");
    }

    /// <summary>
    /// 개수를 먼저 뽑고 그만큼 원소를 뽑는 명령형 본문(튜토리얼의 모양). 원소 하나라도 500 이상이면 실패한다.
    /// 가장 작은 실패는 개수 1, 원소 500이다. 실패한 원소 앞의 원소를 지우려면 개수도 함께 줄여야 한다.
    /// </summary>
    [TestMethod]
    public void Count_then_items_shrinks_to_one_failing_item()
    {
        ShrinksTo("Sample.Shrink.CountThenItems", d =>
        {
            var count = d.Draw(Gen.Int(0, 20));
            for (var i = 0; i < count; i++)
            {
                if (d.Draw(Gen.Int(0, 1000)) >= 500) throw new InvalidOperationException("item too big");
            }
        }, "1", "500");
    }

    /// <summary>Where가 거른 후보는 버려진 사례이지 실패가 아니다. 100 미만은 걸러지므로 가장 작은 실패는 1000이다.</summary>
    [TestMethod]
    public void Candidate_discarded_by_Where_is_not_a_failure()
    {
        ShrinksTo("Sample.Shrink.Where", d =>
        {
            if (d.Draw(Gen.Int(0, 1_000_000).Where(x => x >= 100)) >= 1000) throw new InvalidOperationException("too big");
        }, "1000");
    }

    /// <summary>
    /// 모든 사례가 실패해 모든 후보를 받아들이는 property도 축소가 끝나고, 가장 단순한 값(빈 리스트)에 닿는다. 시간 한도는 끝나지 않는 축소를
    /// 실패로 바꾸는 장치이고 축소 예산이 아니다(예산은 ADR이 정하지 않았다).
    /// </summary>
    [TestMethod]
    public void Shrinking_ends_when_every_case_fails()
    {
        var run = Task.Run(() => Fail("Sample.Shrink.Always", d =>
        {
            d.Draw(Gen.List(Gen.List(Gen.Long(long.MinValue, long.MaxValue))));
            throw new InvalidOperationException("always");
        }));

        Assert.IsTrue(run.Wait(TimeSpan.FromMinutes(1)), "Shrinking did not end.");
        CollectionAssert.AreEqual((string[])["[]"], FailureText.Counterexample(run.Result), run.Result.Message);
    }

    // ---- 반례, 예외, 토큰이 줄인 사례를 가리킨다 ----

    /// <summary>
    /// 실패 메시지의 반례와 예외, PropertyFailedException.InnerException, 재현 토큰이 모두 줄인 사례의 것이다. 토큰으로 다시 돌리면 그 사례
    /// 하나만 돌고 같은 반례, 같은 토큰으로 실패한다.
    /// </summary>
    [TestMethod]
    public void Message_exception_and_token_describe_the_shrunk_case()
    {
        const string Id = "Sample.Shrink.Described";
        List<int> drawn = [];
        Action<Drawer> body = d =>
        {
            var x = d.Draw(Gen.Int(0, 1_000_000));
            drawn.Add(x);
            if (x >= 1000) throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"x={x}"));
        };

        var failure = Fail(Id, body);

        CollectionAssert.AreEqual((string[])["1000"], FailureText.Counterexample(failure), failure.Message);
        Assert.AreEqual("x=1000", failure.InnerException!.Message);
        StringAssert.Contains(failure.Message, $"{typeof(InvalidOperationException).FullName}: x=1000\n");

        drawn.Clear();
        var replayed = Fail(Id, body, new PropertyOptions { Replay = failure.ReplayToken });

        CollectionAssert.AreEqual((int[])[1000], drawn, "Replaying the token runs the shrunk case alone.");
        Assert.AreEqual(failure.ReplayToken, replayed.ReplayToken);
        CollectionAssert.AreEqual(FailureText.Counterexample(failure), FailureText.Counterexample(replayed));
        Assert.AreEqual("x=1000", replayed.InnerException!.Message);
    }

    /// <summary>환경 변수로 준 토큰도 줄인 반례를 다시 만든다(튜토리얼의 재현 명령).</summary>
    [TestMethod]
    [DoNotParallelize]
    public void Token_in_the_environment_replays_the_shrunk_case()
    {
        const string Id = "Sample.Shrink.Environment";
        List<int> drawn = [];
        Action<Drawer> body = d =>
        {
            var x = d.Draw(Gen.Int(0, 1_000_000));
            drawn.Add(x);
            if (x >= 1000) throw new InvalidOperationException("too big");
        };
        var token = Fail(Id, body).ReplayToken;
        drawn.Clear();

        var saved = Environment.GetEnvironmentVariable(ReplayTokens.Variable);
        Environment.SetEnvironmentVariable(ReplayTokens.Variable, token);
        try
        {
            Fail(Id, body);
        }
        finally
        {
            Environment.SetEnvironmentVariable(ReplayTokens.Variable, saved);
        }

        CollectionAssert.AreEqual((int[])[1000], drawn);
    }

    /// <summary>생성기가 바뀌어 토큰이 낡으면 seed로 다시 찾는다. 다시 찾은 실패도 줄인다. x ≥ 5면 실패하고 y는 판정에 쓰이지 않는다.</summary>
    [TestMethod]
    public void Failure_found_again_after_a_stale_token_is_shrunk()
    {
        const string Id = "Sample.Shrink.Stale";
        var stale = Fail(Id, d =>
        {
            if (d.Draw(Gen.Int(0, 9)) >= 5) throw new InvalidOperationException("too big");
        }).ReplayToken;

        var failure = Fail(Id, d =>
        {
            var x = d.Draw(Gen.Int(0, 9));
            d.Draw(Gen.Int(0, 9));
            if (x >= 5) throw new InvalidOperationException("too big");
        }, new PropertyOptions { Replay = stale });

        CollectionAssert.AreEqual((string[])["5", "0"], FailureText.Counterexample(failure), failure.Message);
    }

    /// <summary>무작위 탐색(Explore)으로 찾은 실패도 줄인다.</summary>
    [TestMethod]
    public void Explored_failure_is_shrunk()
    {
        var failure = Fail("Sample.Shrink.Explored", d =>
        {
            if (d.Draw(Gen.Int(0, 1_000_000)) >= 1000) throw new InvalidOperationException("too big");
        }, new PropertyOptions { Explore = true });

        CollectionAssert.AreEqual((string[])["1000"], FailureText.Counterexample(failure), failure.Message);
    }

    /// <summary>async 본문도 같은 반례로 줄인다.</summary>
    [TestMethod]
    public async Task Async_body_shrinks_like_a_synchronous_one()
    {
        const string Id = "Sample.Shrink.Async";
        var sync = Fail(Id, d => CountThenItems(d, []));

        var failure = await Assert.ThrowsExactlyAsync<PropertyFailedException>(() => Prop.CheckAsync(Id, async (d, _) =>
        {
            await Task.Yield();
            CountThenItems(d, []);
        }));

        CollectionAssert.AreEqual((string[])["1", "500"], FailureText.Counterexample(failure), failure.Message);
        Assert.AreEqual(sync.Message, failure.Message);
        Assert.AreEqual(sync.ReplayToken, failure.ReplayToken);
    }

    // ---- 결정성 ----

    /// <summary>개수와 원소를 뽑고, 원소 하나라도 500 이상이면 실패한다. 돈 사례마다 뽑은 값을 <paramref name="calls"/>에 남긴다.</summary>
    static void CountThenItems(Drawer d, List<string> calls)
    {
        var count = d.Draw(Gen.Int(0, 20));
        List<int> items = [];
        for (var i = 0; i < count; i++) items.Add(d.Draw(Gen.Int(0, 1000)));
        lock (calls) calls.Add(string.Join(",", items.Prepend(count).Select(v => v.ToString(CultureInfo.InvariantCulture))));
        if (items.Any(x => x >= 500)) throw new InvalidOperationException("item too big");
    }

    static (string Message, string? Token, List<string> Calls) Run(string id)
    {
        List<string> calls = [];
        var failure = Fail(id, d => CountThenItems(d, calls));
        return (failure.Message, failure.ReplayToken, calls);
    }

    /// <summary>같은 seed면 축소가 돈 사례의 순서까지 같고, 결과(메시지와 토큰)가 같다. 시각, 해시 순서, 스레드는 결과를 바꾸지 않는다.</summary>
    [TestMethod]
    public void Same_seed_shrinks_the_same_way()
    {
        var first = Run("Sample.Shrink.Deterministic");
        var second = Run("Sample.Shrink.Deterministic");

        Assert.AreEqual(first.Message, second.Message);
        Assert.AreEqual(first.Token, second.Token);
        CollectionAssert.AreEqual(first.Calls, second.Calls);
        CollectionAssert.AreEqual((string[])["1", "500"], FailureText.Counterexample(Fail("Sample.Shrink.Deterministic", d => CountThenItems(d, []))));
    }

    /// <summary>동시에 줄이는 property들이 서로의 축소를 섞지 않는다.</summary>
    [TestMethod]
    public void Concurrent_shrinks_do_not_share_state()
    {
        var alone = Enumerable.Range(0, 8).Select(i => Run($"Sample.Shrink.Concurrent{i}")).ToList();

        var together = new (string Message, string? Token, List<string> Calls)[8];
        Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => together[i] = Run($"Sample.Shrink.Concurrent{i}"));

        for (var i = 0; i < 8; i++)
        {
            Assert.AreEqual(alone[i].Message, together[i].Message, $"property {i}");
            Assert.AreEqual(alone[i].Token, together[i].Token, $"property {i}");
            CollectionAssert.AreEqual(alone[i].Calls, together[i].Calls, $"property {i}");
        }
    }

    // ---- 통과하거나 다르게 실패하는 사례는 반례가 되지 않는다 ----

    /// <summary>
    /// 한 번만 실패하는 본문(흔들리는 실패). 처음 실패한 뒤로는 모든 후보가 통과하므로 어떤 후보도 받아들이면 안 되고, 반례와 예외는
    /// 처음 실패한 사례의 것이다.
    /// </summary>
    [TestMethod]
    public void Flaky_failure_is_reported_as_the_case_that_failed()
    {
        var failed = false;
        var firstFailing = -1;

        var failure = Fail("Sample.Shrink.Flaky", d =>
        {
            var x = d.Draw(Gen.Int(0, 1_000_000));
            if (failed || x < 1000) return;
            failed = true;
            firstFailing = x;
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"x={x}"));
        });

        Assert.IsGreaterThan(1000, firstFailing, "Precondition: the first failure is above the bound, so a passing smaller case exists.");
        CollectionAssert.AreEqual((string[])[firstFailing.ToString(CultureInfo.InvariantCulture)], FailureText.Counterexample(failure), failure.Message);
        Assert.AreEqual(string.Create(CultureInfo.InvariantCulture, $"x={firstFailing}"), failure.InnerException!.Message);
    }

    /// <summary>
    /// 반례는 실제로 실패한 사례다. x ≥ 1000이고 7로 나눈 나머지가 3일 때만 실패하는(단조가 아닌) property에서, 보인 반례는 본문이
    /// 던진 값 가운데 하나이고 그 조건을 만족한다.
    /// </summary>
    [TestMethod]
    public void Reported_counterexample_is_a_case_that_failed()
    {
        HashSet<int> threw = [];

        foreach (var seed in Seeds)
        {
            var failure = Fail("Sample.Shrink.NonMonotone", d =>
            {
                var x = d.Draw(Gen.Int(0, 1_000_000));
                if (x < 1000 || x % 7 != 3) return;
                threw.Add(x);
                throw new InvalidOperationException("fails");
            }, new PropertyOptions { Seed = seed });

            var shown = int.Parse(FailureText.Counterexample(failure).Single(), CultureInfo.InvariantCulture);
            Assert.Contains(shown, threw, $"seed {seed}: the counterexample {shown} never failed.");
        }
    }

    /// <summary>
    /// 다른 형식의 예외로 실패한 후보는 받아들이지 않는다. 1000 이상은 InvalidOperationException, 1부터 999는 ArgumentException으로 실패한다.
    /// 처음 실패가 InvalidOperationException이면 반례는 1000이고(1이 아니다), 안쪽 예외도 그 형식이다.
    /// </summary>
    [TestMethod]
    public void Failure_with_another_exception_type_is_not_adopted()
    {
        Type? first = null;

        var failure = Fail("Sample.Shrink.OtherException", d =>
        {
            var x = d.Draw(Gen.Int(0, 1_000_000));
            Exception? error = x >= 1000 ? new InvalidOperationException("big") : x >= 1 ? new ArgumentException("small") : null;
            if (error is null) return;
            first ??= error.GetType();
            throw error;
        });

        Assert.AreEqual(typeof(InvalidOperationException), first, "Precondition: the first failure found is the big one.");
        CollectionAssert.AreEqual((string[])["1000"], FailureText.Counterexample(failure), failure.Message);
        Assert.IsInstanceOfType<InvalidOperationException>(failure.InnerException);
    }

    // ---- 취소 ----

    /// <summary>
    /// 실패를 찾은 사례에서 취소되면 축소 후보를 더 돌리지 않는다. 찾은 실패는 잃지 않는다(실패한 사례의 반례로 보인다).
    /// </summary>
    [TestMethod]
    public async Task Cancelling_stops_shrinking_and_keeps_the_failure()
    {
        using var cancel = new CancellationTokenSource();
        var afterCancel = 0;
        HashSet<int> threw = [];

        var failure = await Assert.ThrowsExactlyAsync<PropertyFailedException>(() => Prop.CheckAsync("Sample.Shrink.Cancelled", (d, _) =>
        {
            if (cancel.IsCancellationRequested) afterCancel++;
            var x = d.Draw(Gen.Int(0, 1_000_000));
            if (x < 1000) return Task.CompletedTask;
            threw.Add(x);
            cancel.Cancel();
            throw new InvalidOperationException("too big");
        }, cancellationToken: cancel.Token));

        Assert.AreEqual(0, afterCancel, "A shrink candidate ran after cancellation.");
        Assert.Contains(int.Parse(FailureText.Counterexample(failure).Single(), CultureInfo.InvariantCulture), threw);
    }

    // ---- 튜토리얼의 red 실행(Q417) ----

    /// <summary>
    /// tutorials/requirement-to-green의 property를 같은 ID(곧 같은 seed)와 같은 뽑기로 옮기고, 금액을 stub(RedStub=zero)처럼 0으로 둔다.
    /// 가장 작은 실패는 줄 1개, 단가 1센트, 수량 1이다. 튜토리얼 README가 보이는 실패 메시지의 머리 줄과 반례가 엔진의 것과 같다.
    /// </summary>
    [TestMethod]
    public void Tutorial_requirement_to_green_red_run_shows_the_minimal_counterexample()
    {
        const string Id = "OrderService.Tests.OrderTotalProperties.Total_is_the_sum_of_price_times_quantity";
        var failure = Fail(Id, d =>
        {
            var count = d.Draw(Gen.Int(0, 20));
            List<(decimal UnitPrice, int Quantity)> lines = [];
            for (var i = 0; i < count; i++)
            {
                var unitPrice = d.Draw(Gen.Int(0, 1_000_000)) / 100m;
                var quantity = d.Draw(Gen.Int(1, 100));
                lines.Add((unitPrice, quantity));
            }

            var stubTotal = 0m;
            Assert.AreEqual(lines.Sum(line => line.UnitPrice * line.Quantity), stubTotal);
        });

        CollectionAssert.AreEqual((string[])["1", "1", "1"], FailureText.Counterexample(failure), failure.Message);

        var readme = File.ReadAllText(Path.Combine(RepositoryRoot(), "tutorials", "requirement-to-green", "README.md")).ReplaceLineEndings("\n");
        var shown = readme.Split('\n').SkipWhile(line => !line.StartsWith($"Property {Id} failed", StringComparison.Ordinal)).ToList();
        Assert.IsNotEmpty(shown, "The tutorial README shows no failure message of the property.");
        Assert.AreEqual(failure.Message.Split('\n')[0], shown[0], "The README's first line differs from the engine's.");
        CollectionAssert.AreEqual(FailureText.Counterexample(failure), FailureText.Counterexample(string.Join('\n', shown)), "The README shows another counterexample.");
    }

    /// <summary>
    /// tutorials/red-proof의 property를 같은 ID와 같은 뽑기로 옮기고, 금액을 property를 어기는 stub(RedStub=negative)처럼 -1로 둔다.
    /// 어느 입력에서나 실패하므로 가장 작은 실패는 줄이 없는 주문이다.
    /// </summary>
    [TestMethod]
    public void Tutorial_red_proof_red_run_shows_the_minimal_counterexample()
    {
        var failure = Fail("OrderService.Tests.OrderTotalProperties.Total_is_never_negative", d =>
        {
            var count = d.Draw(Gen.Int(0, 20));
            List<(decimal UnitPrice, int Quantity)> lines = [];
            for (var i = 0; i < count; i++)
            {
                lines.Add((d.Draw(Gen.Int(0, 1_000_000)) / 100m, d.Draw(Gen.Int(1, 100))));
            }

            var stubTotal = -1m;
            Assert.IsGreaterThanOrEqualTo(0m, stubTotal);
        });

        CollectionAssert.AreEqual((string[])["0"], FailureText.Counterexample(failure), failure.Message);
    }

    static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Proofmark.slnx")))
                return dir.FullName;
        throw new InvalidOperationException("Proofmark.slnx was not found above " + AppContext.BaseDirectory);
    }
}

/// <summary>실패 메시지에서 반례를 읽는다. 반례는 "Counterexample:" 다음 줄부터 두 칸 들여 쓴 줄마다 하나다.</summary>
internal static class FailureText
{
    public static List<string> Counterexample(PropertyFailedException failure) => Counterexample(failure.Message);

    public static List<string> Counterexample(string message)
    {
        var lines = message.Split('\n');
        if (lines.Contains("Counterexample: nothing drawn")) return [];
        var start = Array.IndexOf(lines, "Counterexample:");
        Assert.IsGreaterThanOrEqualTo(0, start, "No counterexample in the message:\n" + message);
        return [.. lines.Skip(start + 1).TakeWhile(line => line.StartsWith("  ", StringComparison.Ordinal)).Select(line => line[2..])];
    }
}
