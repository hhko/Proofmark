using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;

namespace Proofmark.Tests;

/// <summary>
/// 정적 검사(PMG009)가 보지 못한 async void(Q428). 본문이 도우미, 대리자, 리플렉션을 거쳐 async void 메서드를 시작하면 그 메서드의
/// 끝과 실패를 property가 보지 못한다. Prop.Check와 CheckAsync는 사례마다 async void의 시작을 세고, 하나라도 시작했으면 그 property를
/// 단언이 아닌 실패로 끝낸다(red로 세지 않는다). async void가 던지든, 끝나든, 한 번도 기다리지 않든, 끝나지 않든 같다.
/// 초안 밖 가정(테스트 에이전트, #77):
/// <list type="bullet">
/// <item>async void를 시작한 첫 사례에서 property가 끝난다. 실패의 Case는 그 사례 번호이고, 남은 사례는 돌지 않는다. 그 사례가 통과했거나
/// 버려졌거나 단언으로 실패했어도 같다.</item>
/// <item>실패는 평소의 사례 실패와 같은 PropertyFailedException이다. 메시지 첫 줄은 평소와 같고, 메시지에 "async void"가 들어가며, 재현
/// 토큰이 있다. 그 토큰으로 다시 돌리면 같은 이유로 실패한다. 안쪽 예외(InnerException)는 있고 단언이 아니다.</item>
/// <item>실행 전에 있던 SynchronizationContext(xUnit처럼 async void를 세는 것 포함)는 Check가 돌아온 뒤, CheckAsync는 그 동기 부분이
/// 돌아온 뒤 그대로다. 본문이 문맥을 바꿔도 같다.</item>
/// <item>CheckAsync 본문이 await한 뒤(ConfigureAwait(false) 없이) 시작한 async void도 센다. ConfigureAwait(false)나 다른 스레드에서
/// 시작한 것은 세지 못해도 된다.</item>
/// <item>사례가 끝난 뒤 async void가 던진 예외는 테스트 호스트를 죽이지 않는다.</item>
/// </list>
/// async void가 던지는 경우는 엔진이 잡기 전에는 스레드 풀에서 프로세스를 죽인다. 그래서 그 테스트들은 던지지 않는 async void로 먼저 검출을
/// 확인하거나(구현 전에는 거기서 실패한다), 예외를 잡는 바깥 문맥(xUnit처럼) 아래에서 돈다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class AsyncVoidBodyTests
{
    static readonly Gen<int> Small = Gen.Int(0, 1_000_000);

    /// <summary>끝나지 않는 실행을 실패로 바꾸는 한도. 값은 가설이다.</summary>
    static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    static readonly TaskCompletionSource Never = new();

#pragma warning disable CS1998 // 한 번도 기다리지 않는 async void를 일부러 둔다.
    static async void CompletesAtOnce() { }

    static async void ThrowsAtOnce() => throw new InvalidOperationException("lost at once");
#pragma warning restore CS1998

    static async void CompletesLater() => await Task.Yield();

    static async void ThrowsLater()
    {
        await Task.Delay(20);
        throw new InvalidOperationException("lost later");
    }

    static async void NeverEnds() => await Never.Task;

    static async void Body(Drawer d)
    {
        d.Draw(Small);
        await Task.Yield();
    }

    /// <summary>대리자 뒤에 숨긴 async void. 정적 검사는 Action으로 바뀌는 메서드 그룹을 보지 않는다.</summary>
    static readonly Action Hidden = CompletesLater;

    /// <summary>도우미 두 겹 뒤의 async void.</summary>
    static void Notify() => Relay();

    static void Relay() => Hidden();

    /// <summary>async void가 아닌 일: 기다리지 않은 Task. 정적 검사를 피하려고 도우미 안에 둔다.</summary>
    static void StartTask() => _ = Task.Run(() => { });

    static async Task YieldingAsync() => await Task.Yield();

    static async Task DelayingAsync() => await Task.Delay(1);

    public static IEnumerable<object[]> Starts() =>
    [
        ["completes later", (Action)CompletesLater],
        ["never awaits", (Action)CompletesAtOnce],
        ["never ends", (Action)NeverEnds],
        ["behind a delegate", Hidden],
        ["behind two helpers", (Action)Notify],
    ];

    /// <summary>던지는 async void. 바깥 문맥이 없으면 구현 전에는 프로세스를 죽이므로 따로 다룬다.</summary>
    public static IEnumerable<object[]> Throws() =>
    [
        ["throws at once", (Action)ThrowsAtOnce],
        ["throws later", (Action)ThrowsLater],
    ];

    /// <summary>끝나지 않으면 실패로 바꿔 돌린다. 스레드 풀 스레드에서 돌므로 부른 쪽의 SynchronizationContext는 없다.</summary>
    static PropertyFailedException FailsWithin(Action check)
    {
        var run = Task.Run(() => Assert.ThrowsExactly<PropertyFailedException>(check));
        Assert.IsTrue(run.Wait(Limit), "The property did not end in time.");
        return run.Result;
    }

    static async Task<PropertyFailedException> FailsWithinAsync(Func<Task> check)
    {
        var run = Assert.ThrowsExactlyAsync<PropertyFailedException>(check);
        Assert.AreSame(run, await Task.WhenAny(run, Task.Delay(Limit)), "The property did not end in time.");
        return await run;
    }

    /// <summary>async void 때문에 끝난 실패: 메시지가 그 까닭을 말하고, 재현 토큰이 있고, 안쪽 예외는 단언이 아니다.</summary>
    static void AssertAsyncVoid(PropertyFailedException failure, string id, int @case, string shape = "")
    {
        Assert.AreEqual(id, failure.PropertyId, shape);
        Assert.Contains("async void", failure.Message, $"{shape}: {failure.Message}");
        StringAssert.StartsWith(failure.Message, $"Property {id} failed on case {@case.ToString(CultureInfo.InvariantCulture)} (seed ", shape);
        Assert.AreEqual(@case, failure.Case, shape);
        Assert.IsNotNull(failure.ReplayToken, shape);
        Assert.IsNotNull(failure.InnerException, shape);
        Assert.IsFalse(Refutations.ByAssertion(failure.InnerException, null), $"{shape}: an async void failure must not count as red: {failure.InnerException}");
    }

    /// <summary>
    /// 던지지 않는 async void로 검출을 먼저 확인한다. 검출하지 못하는 엔진에서 던지는 async void를 바깥 문맥 없이 돌리면 테스트 호스트가 죽어
    /// 다른 테스트의 결과까지 잃는다.
    /// </summary>
    static void RequireDetection()
    {
        Exception? probe = null;
        var run = Task.Run(() =>
        {
            try
            {
                Prop.Check("Sample.AsyncVoid.Probe", d => CompletesLater());
            }
            catch (Exception error)
            {
                probe = error;
            }
        });
        Assert.IsTrue(run.Wait(Limit), "Precondition: the probe ended.");
        if (probe is not PropertyFailedException failure || !failure.Message.Contains("async void", StringComparison.Ordinal))
            Assert.Fail($"Precondition: a started async void method is detected, so a throwing one cannot reach the thread pool. Got: {probe?.ToString() ?? "a pass"}");
    }

    static T Under<T>(SynchronizationContext? context, Func<T> action)
    {
        var saved = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            return action();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(saved);
        }
    }

    // ---- 동기 진입점 ----

    [TestMethod]
    [DynamicData(nameof(Starts))]
    public void Check_fails_when_the_body_starts_an_async_void_method(string shape, Action start)
    {
        var failure = FailsWithin(() => Prop.Check("Sample.AsyncVoid.Start", d =>
        {
            d.Draw(Small);
            start();
        }));

        AssertAsyncVoid(failure, "Sample.AsyncVoid.Start", 0, shape);
    }

    [TestMethod]
    [DynamicData(nameof(Throws))]
    public void Check_fails_when_the_body_starts_a_throwing_async_void_method(string shape, Action start)
    {
        RequireDetection();

        var failure = FailsWithin(() => Prop.Check("Sample.AsyncVoid.Throw", d => start()));

        AssertAsyncVoid(failure, "Sample.AsyncVoid.Throw", 0, shape);
    }

    /// <summary>xUnit처럼 async void를 세고 그 예외를 잡는 문맥 아래에서도 엔진이 먼저 센다. 던지는 async void도 같다.</summary>
    [TestMethod]
    [DynamicData(nameof(Starts))]
    [DynamicData(nameof(Throws))]
    public void Check_fails_under_a_context_that_tracks_async_void_like_xUnit(string shape, Action start)
    {
        var outer = new TrackingContext();

        var failure = Under(outer, () => Assert.ThrowsExactly<PropertyFailedException>(() => Prop.Check("Sample.AsyncVoid.Tracked", d => start())));

        AssertAsyncVoid(failure, "Sample.AsyncVoid.Tracked", 0, shape);
    }

    /// <summary>정적 검사가 막는 async void 본문을 리플렉션으로 만든 대리자로 넘긴다. 본문 자체가 async void여도 센다.</summary>
    [TestMethod]
    public void Check_fails_when_the_body_itself_is_async_void()
    {
        var body = (Action<Drawer>)Delegate.CreateDelegate(typeof(Action<Drawer>),
            typeof(AsyncVoidBodyTests).GetMethod(nameof(Body), BindingFlags.NonPublic | BindingFlags.Static)!);

        var failure = FailsWithin(() => Prop.Check("Sample.AsyncVoid.Body", body));

        AssertAsyncVoid(failure, "Sample.AsyncVoid.Body", 0);
    }

    /// <summary>async void를 시작한 첫 사례에서 끝난다. 그 앞의 사례는 평소대로 돌고, 뒤의 사례는 돌지 않는다.</summary>
    [TestMethod]
    public void Check_ends_at_the_first_case_that_starts_an_async_void_method()
    {
        var calls = 0;

        var failure = FailsWithin(() => Prop.Check("Sample.AsyncVoid.Third", d =>
        {
            d.Draw(Small);
            if (++calls == 3) Notify();
        }));

        AssertAsyncVoid(failure, "Sample.AsyncVoid.Third", 2);
        Assert.AreEqual(3, calls);
    }

    /// <summary>
    /// 축소(#54)가 돌린 후보도 사례다. 후보가 async void를 시작하면 그 property의 판정을 믿을 수 없으므로, 축소를 이어 가지 않고 그 후보에서
    /// async void 때문에 끝난다(단언이 아닌 실패). 여기서는 1000 미만의 모든 사례가 async void를 시작하므로, 1000 이상에서 실패한 뒤 더 작은
    /// 후보를 하나라도 돌리면 거기서 끝난다.
    /// 초안 밖 가정(테스트 에이전트, #54): 메시지 머리 줄의 사례 번호는 축소 후보에 대해 정하지 않으므로 보지 않는다.
    /// </summary>
    [TestMethod]
    public void Shrink_candidate_that_starts_an_async_void_method_ends_the_property()
    {
        List<int> drawn = [];

        var failure = FailsWithin(() => Prop.Check("Sample.AsyncVoid.WhileShrinking", d =>
        {
            var x = d.Draw(Small);
            drawn.Add(x);
            if (x < 1000) Notify();
            else throw new InvalidOperationException("too big");
        }));

        Assert.IsGreaterThanOrEqualTo(1000, drawn[0], "Precondition: the first case fails in the body before any case starts an async void method.");
        Assert.IsGreaterThan(1, drawn.Count, "Shrinking ran no candidate after the failure.");
        Assert.IsLessThan(1000, drawn[^1], $"The run did not end at the candidate that started an async void method: {string.Join(", ", drawn)}");
        Assert.Contains("async void", failure.Message, failure.Message);
        Assert.IsNotNull(failure.InnerException);
        Assert.IsFalse(Refutations.ByAssertion(failure.InnerException, null), $"An async void failure must not count as red: {failure.InnerException}");
    }

    /// <summary>단언이 실패한 사례도 async void를 시작했으면 red가 아니다. 단언의 반증이 async void의 실패를 가리지 않는다.</summary>
    [TestMethod]
    public void Assertion_in_the_same_case_does_not_make_it_red()
    {
        var failure = FailsWithin(() => Prop.Check("Sample.AsyncVoid.Asserted", d =>
        {
            Notify();
            Assert.Fail("refuted");
        }));

        AssertAsyncVoid(failure, "Sample.AsyncVoid.Asserted", 0);
    }

    /// <summary>버려진 사례도 async void를 시작했으면 실패다. 검사한 사례가 없다는 거부보다 앞선다.</summary>
    [TestMethod]
    public void Discarded_case_that_starts_an_async_void_method_fails()
    {
        var failure = FailsWithin(() => Prop.Check("Sample.AsyncVoid.Discarded", d =>
        {
            Notify();
            d.Draw(Gen.Int(0, 9).Where(_ => false));
        }));

        AssertAsyncVoid(failure, "Sample.AsyncVoid.Discarded", 0);
    }

    /// <summary>재현 토큰으로 다시 돌리면 그 사례가 다시 async void를 시작하고 같은 이유로 실패한다.</summary>
    [TestMethod]
    public void Replay_of_the_failure_fails_again_for_the_same_reason()
    {
        static void SevenNotifies(Drawer d)
        {
            if (d.Draw(Gen.Int(0, 9)) == 7) Notify();
        }

        var failure = FailsWithin(() => Prop.Check("Sample.AsyncVoid.Replay", SevenNotifies));
        Assert.Contains("async void", failure.Message);

        var replayed = FailsWithin(() => Prop.Check("Sample.AsyncVoid.Replay", SevenNotifies, new PropertyOptions { Replay = failure.ReplayToken }));

        AssertAsyncVoid(replayed, "Sample.AsyncVoid.Replay", 0);
        Assert.AreEqual(failure.ReplayToken, replayed.ReplayToken);
    }

    /// <summary>
    /// 안쪽 property의 실행이 바깥 사례의 셈을 끝내지 않는다. 안쪽이 async void 없이 통과한 뒤 바깥 본문이 시작한 async void도 센다.
    /// 안쪽이 시작한 async void는 안쪽 property가 실패로 알린다.
    /// </summary>
    [TestMethod]
    public void Nested_check_keeps_counting_for_the_outer_case()
    {
        var outer = FailsWithin(() => Prop.Check("Sample.AsyncVoid.Outer", d =>
        {
            Prop.Check("Sample.AsyncVoid.InnerPassing", e => e.Draw(Small), new PropertyOptions { Examples = 3 });
            Notify();
        }));
        AssertAsyncVoid(outer, "Sample.AsyncVoid.Outer", 0);

        var inner = FailsWithin(() => Prop.Check("Sample.AsyncVoid.OuterOfFailing", d =>
            Prop.Check("Sample.AsyncVoid.InnerFailing", e => Notify(), new PropertyOptions { Examples = 3 })));
        var cause = inner.InnerException as PropertyFailedException
            ?? throw new AssertFailedException($"The inner property's failure is the cause: {inner}");
        AssertAsyncVoid(cause, "Sample.AsyncVoid.InnerFailing", 0);
    }

    /// <summary>동시에 도는 property는 서로의 async void를 세지 않는다. async void가 없는 property는 혼자 돈 것과 같은 값을 뽑고 통과한다.</summary>
    [TestMethod]
    public void Concurrent_properties_count_only_their_own_async_void()
    {
        static List<int> Drawn(int i)
        {
            List<int> values = [];
            Prop.Check($"Sample.AsyncVoid.Concurrent{i}", d => values.Add(d.Draw(Small)));
            return values;
        }

        var alone = Enumerable.Range(0, 8).Select(i => i % 2 == 1 ? Drawn(i) : null).ToList();
        ConcurrentDictionary<int, Exception?> outcomes = [];
        var together = new List<int>?[8];
        var run = Task.Run(() => Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            try
            {
                if (i % 2 == 0) Prop.Check($"Sample.AsyncVoid.Concurrent{i}", d => { d.Draw(Small); Notify(); });
                else together[i] = Drawn(i);
                outcomes[i] = null;
            }
            catch (Exception error)
            {
                outcomes[i] = error;
            }
        }));
        Assert.IsTrue(run.Wait(Limit), "The properties did not end in time.");

        for (var i = 0; i < 8; i++)
        {
            if (i % 2 == 0)
            {
                var failure = outcomes[i] as PropertyFailedException ?? throw new AssertFailedException($"property {i}: expected an async void failure, got {outcomes[i]?.ToString() ?? "a pass"}");
                AssertAsyncVoid(failure, $"Sample.AsyncVoid.Concurrent{i}", 0, $"property {i}");
            }
            else
            {
                Assert.IsNull(outcomes[i], $"property {i}");
                CollectionAssert.AreEqual(alone[i], together[i], $"property {i}");
            }
        }
    }

    /// <summary>문화권은 async void 실패의 첫 줄과 사례를 바꾸지 않는다(`crit:det.no-ambient`).</summary>
    [TestMethod]
    public void Culture_does_not_change_the_async_void_failure()
    {
        static (string Header, int Case, bool Named) FailureUnder(string culture)
        {
            var saved = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(culture);
                var failure = Assert.ThrowsExactly<PropertyFailedException>(() => Prop.Check("Sample.AsyncVoid.Culture", d =>
                {
                    if (d.Draw(Gen.Int(0, 9)) == 7) Notify();
                }));
                return (failure.Message.Split('\n')[0], failure.Case, failure.Message.Contains("async void", StringComparison.Ordinal));
            }
            finally
            {
                (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = saved;
            }
        }

        var english = FailureUnder("en-US");
        Assert.IsTrue(english.Named, "The failure names async void.");
        Assert.AreEqual(english, FailureUnder("tr-TR"));
        Assert.AreEqual(english, FailureUnder("ko-KR"));
    }

    // ---- 실행 문맥을 되돌림 ----

    public static IEnumerable<object[]> Outcomes() =>
    [
        ["pass", (Action<Drawer>)(d => d.Draw(Small)), false],
        ["assertion failure", (Action<Drawer>)(d => Assert.Fail("refuted")), true],
        ["async void", (Action<Drawer>)(d => Notify()), true],
        ["body that clears the context", (Action<Drawer>)(d => SynchronizationContext.SetSynchronizationContext(null)), false],
        ["body that installs another context", (Action<Drawer>)(d => SynchronizationContext.SetSynchronizationContext(new SynchronizationContext())), false],
    ];

    /// <summary>Check가 돌아오면 부른 쪽의 SynchronizationContext가 그대로다. 없었으면 없고, xUnit 같은 문맥이었으면 그 문맥이다.</summary>
    [TestMethod]
    [DynamicData(nameof(Outcomes))]
    public void Check_restores_the_previous_context(string outcome, Action<Drawer> body, bool fails)
    {
        foreach (var previous in (SynchronizationContext?[])[null, new TrackingContext()])
        {
            var after = Under(previous, () =>
            {
                try
                {
                    Prop.Check("Sample.AsyncVoid.Restore", body, new PropertyOptions { Examples = 5 });
                    Assert.IsFalse(fails, $"{outcome}: expected a failure");
                }
                catch (PropertyFailedException)
                {
                    Assert.IsTrue(fails, $"{outcome}: unexpected failure");
                }

                return SynchronizationContext.Current;
            });

            Assert.AreSame(previous, after, $"{outcome} under {previous?.GetType().Name ?? "no context"}");
        }
    }

    // ---- async 진입점 ----

    public static IEnumerable<object[]> AsyncStarts() =>
    [
        ["before the first await", (Func<Drawer, CancellationToken, Task>)(async (d, _) => { Notify(); await Task.Yield(); })],
        ["after Task.Yield", (Func<Drawer, CancellationToken, Task>)(async (d, _) => { await Task.Yield(); Notify(); })],
        ["after Task.Delay", (Func<Drawer, CancellationToken, Task>)(async (d, cancellationToken) => { await Task.Delay(1, cancellationToken); Notify(); })],
        ["without any await", (Func<Drawer, CancellationToken, Task>)((d, _) => { Notify(); return Task.CompletedTask; })],
        ["never ends", (Func<Drawer, CancellationToken, Task>)((d, _) => { NeverEnds(); return Task.CompletedTask; })],
    ];

    [TestMethod]
    [DynamicData(nameof(AsyncStarts))]
    public async Task CheckAsync_fails_when_the_body_starts_an_async_void_method(string shape, Func<Drawer, CancellationToken, Task> body)
    {
        var failure = await FailsWithinAsync(() => Task.Run(() => Prop.CheckAsync("Sample.AsyncVoid.Async", body)));

        AssertAsyncVoid(failure, "Sample.AsyncVoid.Async", 0, shape);
    }

    [TestMethod]
    [DynamicData(nameof(Throws))]
    public async Task CheckAsync_fails_when_the_body_starts_a_throwing_async_void_method(string shape, Action start)
    {
        RequireDetection();

        var failure = await FailsWithinAsync(() => Task.Run(() => Prop.CheckAsync("Sample.AsyncVoid.AsyncThrow", async (d, _) =>
        {
            start();
            await Task.Yield();
        })));

        AssertAsyncVoid(failure, "Sample.AsyncVoid.AsyncThrow", 0, shape);
    }

    [TestMethod]
    public async Task CheckAsync_ends_at_the_first_case_that_starts_an_async_void_method()
    {
        var calls = 0;

        var failure = await FailsWithinAsync(() => Task.Run(() => Prop.CheckAsync("Sample.AsyncVoid.AsyncThird", async (d, _) =>
        {
            await Task.Yield();
            d.Draw(Small);
            if (Interlocked.Increment(ref calls) == 3) Notify();
        })));

        AssertAsyncVoid(failure, "Sample.AsyncVoid.AsyncThird", 2);
        Assert.AreEqual(3, calls);
    }

    /// <summary>
    /// CheckAsync의 동기 부분이 돌아오면(본문이 처음 기다린 자리) 부른 쪽 스레드의 SynchronizationContext가 그대로다. 엔진의 문맥이 남으면
    /// 부른 쪽의 다음 코드가 엔진의 문맥에서 돈다.
    /// </summary>
    [TestMethod]
    [DataRow(false, DisplayName = "no previous context")]
    [DataRow(true, DisplayName = "xUnit-like previous context")]
    public async Task CheckAsync_restores_the_previous_context_when_it_returns(bool tracked)
    {
        SynchronizationContext? previous = tracked ? new TrackingContext() : null;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var (pending, after) = Under(previous, () =>
        {
            var task = Prop.CheckAsync("Sample.AsyncVoid.AsyncRestore", async (d, _) => await gate.Task, new PropertyOptions { Examples = 1 });
            return (task, SynchronizationContext.Current);
        });
        gate.SetResult();
        await pending.WaitAsync(Limit);

        Assert.AreSame(previous, after);
    }

    // ---- async void가 없는 본문은 그대로 ----

    /// <summary>기다리지 않은 Task는 async void가 아니다. 셈에 들지 않는다.</summary>
    [TestMethod]
    public void Body_that_starts_a_task_still_passes()
    {
        Prop.Check("Sample.AsyncVoid.Task", d =>
        {
            d.Draw(Small);
            StartTask();
        });
    }

    [TestMethod]
    public void Body_without_async_void_draws_the_same_values_and_keeps_its_assertions()
    {
        List<int> first = [];
        List<int> second = [];
        Prop.Check("Sample.AsyncVoid.Plain", d => first.Add(d.Draw(Small)));
        Under(new TrackingContext(), () =>
        {
            Prop.Check("Sample.AsyncVoid.Plain", d => second.Add(d.Draw(Small)));
            return 0;
        });
        CollectionAssert.AreEqual(first, second);
        Assert.HasCount(PropertyOptions.DefaultExamples, first);

        var failure = Assert.ThrowsExactly<PropertyFailedException>(() => Prop.Check("Sample.AsyncVoid.PlainFailing", d =>
        {
            if (d.Draw(Gen.Int(0, 100)) > 50) Assert.Fail("too big");
        }));
        Assert.IsInstanceOfType<AssertFailedException>(failure.InnerException);
        Assert.IsTrue(Refutations.ByAssertion(failure.InnerException, null), "A plain assertion still counts as red.");
        Assert.DoesNotContain("async void", failure.Message);
    }

    /// <summary>
    /// 동기 본문이 async 메서드를 막고 기다려도 교착되지 않는다. 엔진이 사례마다 단일 스레드 문맥을 두면 Task.Yield와 Task.Delay의 이어서
    /// 할 일이 막힌 스레드로 돌아와 끝나지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow("Task.Yield", false)]
    [DataRow("Task.Delay", false)]
    [DataRow("Task.Yield", true)]
    [DataRow("Task.Delay", true)]
    public void Sync_body_that_blocks_on_a_task_does_not_deadlock(string waited, bool tracked)
    {
        Func<Task> start = waited == "Task.Yield" ? YieldingAsync : DelayingAsync;
        var run = Task.Run(() => Under(tracked ? new TrackingContext() : null, () =>
        {
            Prop.Check("Sample.AsyncVoid.Blocking", d =>
            {
                d.Draw(Small);
                start().GetAwaiter().GetResult();
            }, new PropertyOptions { Examples = 20 });
            return 0;
        }));

        Assert.IsTrue(run.Wait(Limit), $"Blocking on {waited} deadlocked.");
    }

    [TestMethod]
    public async Task Async_body_that_blocks_on_a_task_does_not_deadlock()
    {
        var run = Task.Run(() => Prop.CheckAsync("Sample.AsyncVoid.AsyncBlocking", (d, _) =>
        {
            YieldingAsync().GetAwaiter().GetResult();
            DelayingAsync().GetAwaiter().GetResult();
            return Task.CompletedTask;
        }, new PropertyOptions { Examples = 20 }));

        Assert.AreSame(run, await Task.WhenAny(run, Task.Delay(Limit)), "Blocking in an async body deadlocked.");
        await run;
    }

    /// <summary>사례가 끝난 뒤 async void가 던진 예외는 테스트 호스트를 죽이지 않는다. 죽으면 이 실행의 모든 테스트가 사라진다.</summary>
    [TestMethod]
    public async Task Late_throw_from_an_async_void_method_does_not_crash_the_host()
    {
        RequireDetection();
        var failure = FailsWithin(() => Prop.Check("Sample.AsyncVoid.Late", d => ThrowsLater(), new PropertyOptions { Examples = 1 }));
        AssertAsyncVoid(failure, "Sample.AsyncVoid.Late", 0);

        await Task.Delay(500);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        await Task.Delay(100);
    }

    // ---- #77 공격과 Q435: 셈하는 문맥은 원래 문맥을 감싼다 ----

    /// <summary>
    /// async void가 아닌 콜백(Progress&lt;T&gt;의 처리기)이 던진 예외를 엔진이 조용히 삼키면 안 된다. 엔진 전에는 그 예외가 부른 쪽 문맥(xUnit 같은
    /// 문맥은 테스트를 실패시킨다)으로 갔다. 원래 문맥으로 넘기거나(Q435) property를 실패시켜야 한다.
    /// </summary>
    [TestMethod]
    public void Exception_from_a_posted_callback_is_not_swallowed()
    {
        var outer = new TrackingContext();
        using var handled = new ManualResetEventSlim();
        PropertyFailedException? failure = null;

        Under(outer, () =>
        {
            try
            {
                Prop.Check("Sample.AsyncVoid.Progress", d =>
                {
                    IProgress<int> progress = new Progress<int>(_ =>
                    {
                        try
                        {
                            throw new InvalidOperationException("lost in a progress handler");
                        }
                        finally
                        {
                            handled.Set();
                        }
                    });
                    progress.Report(d.Draw(Small));
                    Assert.IsTrue(handled.Wait(Limit), "The progress handler ran.");
                }, new PropertyOptions { Examples = 1 });
            }
            catch (PropertyFailedException error)
            {
                failure = error;
            }

            return 0;
        });

        SpinWait.SpinUntil(() => failure is not null || outer.Errors.Any(e => e.Message == "lost in a progress handler"), TimeSpan.FromSeconds(5));
        Assert.IsTrue(failure is not null || outer.Errors.Any(e => e.Message == "lost in a progress handler"),
            "The handler's exception reached neither the caller's context nor the property.");
    }

    /// <summary>Q435: 원래 문맥이 있으면 CheckAsync 본문이 기다린 뒤의 코드는 그 문맥(전용 스레드)에서 돈다. 스레드 풀로 보내지 않는다.</summary>
    [TestMethod]
    [DataRow("Task.Yield")]
    [DataRow("Task.Delay")]
    public async Task CheckAsync_continuation_runs_on_the_thread_of_the_original_context(string waited)
    {
        using var pump = new PumpContext();
        ConcurrentQueue<int> threads = [];

        var check = await pump.Invoke(() => Prop.CheckAsync("Sample.AsyncVoid.Affinity", async (d, _) =>
        {
            d.Draw(Small);
            if (waited == "Task.Yield") await Task.Yield();
            else await Task.Delay(1);
            threads.Enqueue(Environment.CurrentManagedThreadId);
        }, new PropertyOptions { Examples = 1 })).WaitAsync(Limit);
        await check.WaitAsync(Limit);

        CollectionAssert.AreEqual(new[] { pump.ThreadId }, threads.ToArray(), $"After {waited} the body left the thread of its context.");
        Assert.IsGreaterThan(0, pump.Posts, "The continuation went through the original context's Post.");
    }

    /// <summary>Q435: 본문이 지금 문맥에 부르는 Post와 Send는 원래 문맥의 것이 받는다. Check가 돌아오면 원래 문맥이 다시 지금 문맥이다.</summary>
    [TestMethod]
    public async Task Check_forwards_Post_and_Send_to_the_original_context()
    {
        using var pump = new PumpContext();
        var posted = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var sentOn = 0;

        var after = await pump.Invoke(() =>
        {
            Prop.Check("Sample.AsyncVoid.Forward", d =>
            {
                SynchronizationContext.Current!.Send(_ => sentOn = Environment.CurrentManagedThreadId, null);
                SynchronizationContext.Current!.Post(_ => posted.TrySetResult(Environment.CurrentManagedThreadId), null);
            }, new PropertyOptions { Examples = 1 });
            return SynchronizationContext.Current;
        }).WaitAsync(Limit);

        Assert.AreSame(pump, after, "Check restores the original context.");
        Assert.AreEqual(1, pump.Sends, "Send went through the original context.");
        Assert.AreEqual(pump.ThreadId, sentOn);
        Assert.AreEqual(pump.ThreadId, await posted.Task.WaitAsync(Limit), "The posted callback ran on the original context's thread.");
        Assert.AreEqual(1, pump.Posts, "Post went through the original context.");
    }

    /// <summary>Q435: async void의 시작과 끝은 셈하는 문맥이 세고 원래 문맥에도 알린다. property는 그대로 실패한다.</summary>
    [TestMethod]
    public async Task Async_void_is_counted_and_forwarded_to_the_original_context()
    {
        using var pump = new PumpContext();

        var failure = await pump.Invoke(() => Assert.ThrowsExactly<PropertyFailedException>(() =>
            Prop.Check("Sample.AsyncVoid.Forwarded", d => Notify(), new PropertyOptions { Examples = 1 }))).WaitAsync(Limit);

        AssertAsyncVoid(failure, "Sample.AsyncVoid.Forwarded", 0);
        Assert.AreEqual(1, pump.Started, "OperationStarted reached the original context.");
        Assert.IsTrue(SpinWait.SpinUntil(() => pump.Completed == 1, Limit), "OperationCompleted reached the original context.");
    }

    /// <summary>Q435: 원래 문맥으로 돌아간 이어서 할 일에서도 셈하는 문맥이 지금 문맥이다. await 뒤에 시작한 async void도 센다.</summary>
    [TestMethod]
    [DataRow("Task.Yield")]
    [DataRow("Task.Delay")]
    public async Task CheckAsync_counts_async_void_after_an_await_under_the_original_context(string waited)
    {
        using var pump = new PumpContext();

        var check = await pump.Invoke(() => Prop.CheckAsync("Sample.AsyncVoid.AffinityCounted", async (d, _) =>
        {
            if (waited == "Task.Yield") await Task.Yield();
            else await Task.Delay(1);
            Notify();
        }, new PropertyOptions { Examples = 1 })).WaitAsync(Limit);
        var failure = await FailsWithinAsync(() => check);

        AssertAsyncVoid(failure, "Sample.AsyncVoid.AffinityCounted", 0, waited);
    }

    /// <summary>Q435: CheckAsync가 동기 부분에서 돌아온 뒤와, 부른 쪽이 그것을 기다린 뒤 모두 원래 문맥이 지금 문맥이고 그 스레드다.</summary>
    [TestMethod]
    public async Task CheckAsync_restores_the_original_context_under_a_dedicated_thread()
    {
        using var pump = new PumpContext();

        var (returned, awaited, thread) = await pump.Invoke(async () =>
        {
            var check = Prop.CheckAsync("Sample.AsyncVoid.AffinityRestore", async (d, _) => await Task.Yield(), new PropertyOptions { Examples = 2 });
            var returned = SynchronizationContext.Current;
            await check;
            return (returned, SynchronizationContext.Current, Environment.CurrentManagedThreadId);
        }).Unwrap().WaitAsync(Limit);

        Assert.AreSame(pump, returned);
        Assert.AreSame(pump, awaited);
        Assert.AreEqual(pump.ThreadId, thread);
    }

    /// <summary>Q435: 원래 문맥의 스레드에서 도는 동기 본문이 문맥이 필요 없는 작업(ConfigureAwait(false))을 막고 기다려도 교착되지 않는다.</summary>
    [TestMethod]
    public async Task Sync_body_under_a_dedicated_thread_that_blocks_on_a_context_free_task_does_not_deadlock()
    {
        using var pump = new PumpContext();

        await pump.Invoke(() =>
        {
            Prop.Check("Sample.AsyncVoid.AffinityBlocking", d =>
            {
                d.Draw(Small);
                ContextFreeAsync().GetAwaiter().GetResult();
            }, new PropertyOptions { Examples = 20 });
            return 0;
        }).WaitAsync(Limit);
    }

    static async Task ContextFreeAsync() => await Task.Delay(1).ConfigureAwait(false);

    /// <summary>
    /// #77 둘째 공격(테스트 에이전트): 동기 테스트가 단일 스레드 문맥(xUnit의 maxParallelThreads 1, STA 테스트) 위에서 CheckAsync를
    /// GetAwaiter().GetResult()로 막고 기다린다(PMG 규칙이 허용하는 모양). 본문이 문맥을 쓰지 않으면(ConfigureAwait(false), await 없음)
    /// 엔진도 그 문맥으로 돌아오려 하지 않아야 교착되지 않는다. 엔진이 ConfigureAwait(true)로 기다리면 막힌 스레드로 돌아오려다 멈춘다.
    /// </summary>
    [TestMethod]
    [DataRow("ConfigureAwait(false) in the body")]
    [DataRow("no await in the body")]
    public async Task Blocking_on_CheckAsync_under_a_dedicated_thread_does_not_deadlock_when_the_body_needs_no_context(string body)
    {
        using var pump = new PumpContext();
        Func<Drawer, CancellationToken, Task> check = body.StartsWith("ConfigureAwait", StringComparison.Ordinal)
            ? async (d, _) => await Task.Delay(1).ConfigureAwait(false)
            : (d, _) => Task.Run(() => d.Draw(Small));

        var run = pump.Invoke(() =>
        {
            Prop.CheckAsync("Sample.AsyncVoid.BlockedCaller", check, new PropertyOptions { Examples = 3 }).GetAwaiter().GetResult();
            return 0;
        });

        Assert.AreSame(run, await Task.WhenAny(run, Task.Delay(Limit)), $"{body}: blocking on CheckAsync on the context's own thread deadlocked.");
        await run;
    }

    /// <summary>
    /// Q437(둘째 공격의 (b)를 바꿈): 엔진은 본문이 보낸 콜백을 기다리지 않는다. 원래 문맥이 없을 때 본문보다 늦게 끝나는 콜백이 있어도 property는
    /// 본문이 돌아오면 판정하고 끝난다. 사용자 코드의 백그라운드 타이밍은 결정성 약속 밖이다. 콜백이 던지는 경우는 Proofmark 없을 때처럼 프로세스의
    /// 처리되지 않은 예외라 여기서 재지 않는다.
    /// </summary>
    [TestMethod]
    public void Callback_that_ends_after_the_body_returns_is_not_waited_for()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ended = 0;
        try
        {
            var run = Task.Run(() => Prop.Check("Sample.AsyncVoid.LateCallback", d =>
            {
                IProgress<int> progress = new Progress<int>(_ =>
                {
                    release.Task.Wait(Limit);
                    Interlocked.Exchange(ref ended, 1);
                });
                progress.Report(d.Draw(Small));
            }, new PropertyOptions { Examples = 1 }));

            Assert.IsTrue(run.Wait(Short), "Check waited for a callback that the body posted.");
            run.GetAwaiter().GetResult();
            Assert.AreEqual(0, Volatile.Read(ref ended), "The property ended only after the callback.");
        }
        finally
        {
            release.TrySetResult();
        }
    }

    // ---- Q437: 사례 동안만 세고 떨어진다 ----

    /// <summary>테스트 안에서 끝나야 하는 짧은 한도. 끝나지 않는 백그라운드 작업을 기다리는 엔진을 잡는다. 값은 가설이다.</summary>
    static readonly TimeSpan Short = TimeSpan.FromSeconds(10);

    /// <summary>
    /// 끝나지 않는 백그라운드 작업. "blocking consumer"는 한 번 기다린 뒤 그 이어서 할 일 안에서 막고 도는 소비자, "periodic refresh"는
    /// ConfigureAwait(false) 없이 주기적으로 기다리는 갱신이다. 테스트가 끝나면 <paramref name="stop"/>으로 멈춘다.
    /// </summary>
    static void StartForever(string loop, CancellationToken stop) =>
        _ = loop == "blocking consumer" ? ConsumeForever(stop) : RefreshForever(stop);

    static async Task ConsumeForever(CancellationToken stop)
    {
        await Task.Yield();
        while (!stop.IsCancellationRequested) Thread.Sleep(5);
    }

    static async Task RefreshForever(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested) await Task.Delay(5);
    }

    /// <summary>
    /// Q437: 본문이 끝나지 않는 백그라운드 작업(주기 갱신 캐시, 메시지 소비자)을 띄워도 property는 끝나고 통과한다. 엔진은 본문이 보낸 콜백을
    /// 기다리지 않는다. 원래 문맥이 있든 없든, 동기든 async든 같다.
    /// </summary>
    [TestMethod]
    [DataRow("blocking consumer", false, false)]
    [DataRow("blocking consumer", true, false)]
    [DataRow("blocking consumer", false, true)]
    [DataRow("blocking consumer", true, true)]
    [DataRow("periodic refresh", false, false)]
    [DataRow("periodic refresh", true, false)]
    [DataRow("periodic refresh", false, true)]
    [DataRow("periodic refresh", true, true)]
    public void Property_that_starts_a_never_ending_background_loop_ends_and_passes(string loop, bool tracked, bool async)
    {
        var stop = new CancellationTokenSource();
        try
        {
            var run = Task.Run(() => Under(tracked ? new TrackingContext() : null, () =>
            {
                if (async)
                {
                    Prop.CheckAsync("Sample.AsyncVoid.ForeverAsync", (d, _) =>
                    {
                        d.Draw(Small);
                        StartForever(loop, stop.Token);
                        return Task.CompletedTask;
                    }, new PropertyOptions { Examples = 3 }).GetAwaiter().GetResult();
                }
                else
                {
                    Prop.Check("Sample.AsyncVoid.Forever", d =>
                    {
                        d.Draw(Small);
                        StartForever(loop, stop.Token);
                    }, new PropertyOptions { Examples = 3 });
                }

                return 0;
            }));

            Assert.IsTrue(run.Wait(Short), $"{loop}: the property did not end while the background loop ran.");
            Assert.AreEqual(0, run.Result, loop);
        }
        finally
        {
            stop.Cancel();
        }
    }

    static void ObserveLater(Task gate, TaskCompletionSource<SynchronizationContext?> seen) => _ = Observe(gate, seen);

    static async Task Observe(Task gate, TaskCompletionSource<SynchronizationContext?> seen)
    {
        await gate;
        seen.TrySetResult(SynchronizationContext.Current);
    }

    /// <summary>
    /// Q437: 세는 문맥은 사례가 끝나면 떨어진다. 사례 동안 잡힌 await의 이어서 할 일이 사례가 끝난 뒤에 돌면, 그때 지금 문맥은 세는 문맥이 아니라
    /// 원래 문맥(없으면 없음)이다.
    /// </summary>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public async Task Continuation_after_the_case_does_not_see_the_counting_context(bool tracked, bool async)
    {
        SynchronizationContext? original = tracked ? new TrackingContext() : null;
        var gate = new TaskCompletionSource();
        var seen = new TaskCompletionSource<SynchronizationContext?>(TaskCreationOptions.RunContinuationsAsynchronously);

        Under(original, () =>
        {
            if (async)
            {
                Prop.CheckAsync("Sample.AsyncVoid.DetachedAsync", (d, _) =>
                {
                    ObserveLater(gate.Task, seen);
                    return Task.CompletedTask;
                }, new PropertyOptions { Examples = 1 }).GetAwaiter().GetResult();
            }
            else
            {
                Prop.Check("Sample.AsyncVoid.Detached", d => ObserveLater(gate.Task, seen), new PropertyOptions { Examples = 1 });
            }

            return 0;
        });
        gate.SetResult();
        var current = await seen.Task.WaitAsync(Limit);

        Assert.AreSame(original, current, $"After the case the continuation ran under {current?.GetType().FullName ?? "no context"}.");
    }

    static void NotifyLater(Task gate, TaskCompletionSource notified) => _ = NotifyAfter(gate, notified);

    static async Task NotifyAfter(Task gate, TaskCompletionSource notified)
    {
        await gate;
        Notify();
        notified.TrySetResult();
    }

    /// <summary>
    /// Q437: 사례가 끝난 뒤 시작한 async void는 셈에 들지 않는다. 앞 사례가 띄운 작업이 다음 사례 도중에 async void를 시작해도 다음 사례는
    /// 실패하지 않고, 앞 property가 띄운 작업이 다음 property 도중에 시작해도 다음 property는 실패하지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Async_void_started_after_the_case_ends_is_not_counted(bool tracked)
    {
        var run = Task.Run(() => Under(tracked ? new TrackingContext() : null, () =>
        {
            var nextCase = new TaskCompletionSource();
            var startedInNextCase = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var calls = 0;
            Prop.Check("Sample.AsyncVoid.LateStartCase", d =>
            {
                d.Draw(Small);
                if (++calls == 1) NotifyLater(nextCase.Task, startedInNextCase);
                else if (calls == 2)
                {
                    nextCase.SetResult();
                    Assert.IsTrue(startedInNextCase.Task.Wait(Limit), "The late async void started.");
                }
            }, new PropertyOptions { Examples = 3 });

            var nextProperty = new TaskCompletionSource();
            var startedInNextProperty = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Prop.Check("Sample.AsyncVoid.LateStartFirst", d => NotifyLater(nextProperty.Task, startedInNextProperty), new PropertyOptions { Examples = 1 });
            Prop.Check("Sample.AsyncVoid.LateStartSecond", d =>
            {
                d.Draw(Small);
                nextProperty.TrySetResult();
                Assert.IsTrue(startedInNextProperty.Task.Wait(Limit), "The late async void started.");
            }, new PropertyOptions { Examples = 1 });
            return 0;
        }));

        Assert.IsTrue(run.Wait(Limit), "The properties did not end in time.");
        Assert.AreEqual(0, run.Result);
    }

    // ---- Q443: 셈하는 문맥은 자신이 센 async void의 예외만 잡는다 ----

    /// <summary>센 async void. 던지기 직전에 <paramref name="throwing"/>을 알리고 <paramref name="own"/>을 던진다.</summary>
    static async void ThrowsOwn(Exception own, TaskCompletionSource throwing, bool later)
    {
        if (later) await Task.Delay(20);
        throwing.TrySetResult();
        throw own;
    }

    static void StartOwn(Exception own, TaskCompletionSource throwing, bool later) => ThrowsOwn(own, throwing, later);

    /// <summary>
    /// 지금 문맥을 잡아 async void가 아닌 콜백을 보낸다. 콜백은 돌 때 <paramref name="unrelated"/>를 던진다. <paramref name="afterCase"/>면
    /// 사례가 끝난 뒤에 보낸다.
    /// </summary>
    static void PostUnrelated(Exception unrelated, bool afterCase)
    {
        var context = SynchronizationContext.Current!;
        if (!afterCase) context.Post(static e => throw (Exception)e!, unrelated);
        else _ = Task.Delay(200).ContinueWith(_ => context.Post(static e => throw (Exception)e!, unrelated), TaskScheduler.Default);
    }

    public static IEnumerable<object[]> OwnAndUnrelated() =>
    [
        ["async void throws at once, callback posted during the case", false, false],
        ["async void throws later, callback posted during the case", true, false],
        ["async void throws at once, callback posted after the case", false, true],
        ["async void throws later, callback posted after the case", true, true],
    ];

    /// <summary>
    /// Q443: 한 사례가 던지는 async void를 시작하고, 잡은 문맥으로 따로 던지는 콜백도 보낸다. async void의 예외는 원래 문맥에 가지 않고, 다른
    /// 콜백의 예외는 그 인스턴스 그대로 원래 문맥에 간다. 같은 사례가 async void를 시작했어도 다른 콜백의 예외를 숨기지 않는다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(OwnAndUnrelated))]
    public void Only_the_counted_async_void_exception_is_kept_from_the_original_context(string shape, bool later, bool afterCase)
    {
        var outer = new TrackingContext();
        var own = new InvalidOperationException("thrown by the counted async void");
        var unrelated = new InvalidOperationException("thrown by an unrelated callback");
        var throwing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var failure = FailsWithin(() => Under(outer, () =>
        {
            Prop.Check("Sample.AsyncVoid.OwnAndUnrelated", d =>
            {
                d.Draw(Small);
                StartOwn(own, throwing, later);
                PostUnrelated(unrelated, afterCase);
            }, new PropertyOptions { Examples = 1 });
            return 0;
        }));

        AssertAsyncVoid(failure, "Sample.AsyncVoid.OwnAndUnrelated", 0, shape);
        Assert.IsTrue(SpinWait.SpinUntil(() => outer.Errors.Contains(unrelated), Limit),
            $"{shape}: the unrelated callback's exception did not reach the original context. Got: {string.Join(", ", outer.Errors.Select(e => e.Message))}");
        Assert.IsTrue(throwing.Task.Wait(Limit), $"{shape}: the async void threw.");
        Thread.Sleep(500);
        Assert.DoesNotContain(own, outer.Errors, $"{shape}: the counted async void's exception was forwarded to the original context.");
        Assert.AreEqual(1, outer.Errors.Count(e => ReferenceEquals(e, unrelated)), $"{shape}: the unrelated exception reached the original context once.");
    }

    public static IEnumerable<object[]> Originals() =>
    [
        ["with an original context", true],
        ["without an original context", false],
    ];

    /// <summary>
    /// Q443, 셈하는 문맥 자체에서: 센 async void의 예외는 사례가 끝난 뒤(Detach 뒤)에 던져도 그 문맥이 잡아 남긴다(<see cref="AsyncVoidWatch.Swallowed"/>).
    /// 같은 사례에 Send로 보낸 다른 콜백의 예외는 남기지 않고 Proofmark가 없을 때처럼 지나간다. 원래 문맥이 있으면 그 문맥이 받고, 없으면
    /// Send를 부른 코드가 받는다. 원래 문맥이 없을 때 Post로 보낸 콜백의 예외는 스레드 풀에서 프로세스를 죽이므로 Send로만 본다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Originals))]
    public void Counting_context_records_only_its_async_void_exception(string shape, bool withOriginal)
    {
        var outer = withOriginal ? new TrackingContext() : null;
        var own = new InvalidOperationException("thrown by the counted async void");
        var unrelated = new InvalidOperationException("thrown by an unrelated callback");
        var throwing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Exception? sent = null;

        var run = Task.Run(() =>
        {
            var watch = AsyncVoidWatch.Enter(outer);
            try
            {
                StartOwn(own, throwing, later: true);
                try
                {
                    watch.Send(static e => throw (Exception)e!, unrelated);
                }
                catch (Exception error)
                {
                    sent = error;
                }
            }
            finally
            {
                watch.Exit();
                watch.Detach();
            }

            return watch;
        });
        Assert.IsTrue(run.Wait(Limit), $"{shape}: the case ended.");
        var watch = run.Result;

        Assert.IsTrue(watch.Started, $"{shape}: the async void start was counted.");
        if (outer is null) Assert.AreSame(unrelated, sent, $"{shape}: Send must let the unrelated callback's exception reach its caller.");
        else
        {
            Assert.IsNull(sent, $"{shape}: the original context handles what Send forwards.");
            Assert.Contains(unrelated, outer.Errors, $"{shape}: the unrelated callback's exception did not reach the original context.");
        }

        Assert.IsTrue(throwing.Task.Wait(Limit), $"{shape}: the async void threw.");
        Assert.IsTrue(SpinWait.SpinUntil(() => watch.Swallowed is not null, Limit), $"{shape}: the async void's exception was not recorded.");
        Assert.AreSame(own, watch.Swallowed, $"{shape}: the record must be the async void's own exception, not the unrelated one.");
        if (outer is not null)
        {
            Thread.Sleep(500);
            Assert.DoesNotContain(own, outer.Errors, $"{shape}: the counted async void's exception was forwarded to the original context.");
        }
    }

    /// <summary>
    /// UI 문맥처럼 전용 스레드 하나에서 일을 도는 문맥. Post, Send, async void의 시작과 끝을 세고, 돌린 일의 예외를 모아 둔다.
    /// <see cref="Invoke{T}"/>는 세지 않고 그 스레드에 일을 넣는다.
    /// </summary>
    sealed class PumpContext : SynchronizationContext, IDisposable
    {
        readonly BlockingCollection<Action> queue = [];
        readonly Thread thread;
        int posts;
        int sends;
        int started;
        int completed;

        public PumpContext()
        {
            thread = new Thread(Pump) { IsBackground = true, Name = "proofmark-pump" };
            thread.Start();
        }

        public int ThreadId => thread.ManagedThreadId;

        public int Posts => Volatile.Read(ref posts);

        public int Sends => Volatile.Read(ref sends);

        public int Started => Volatile.Read(ref started);

        public int Completed => Volatile.Read(ref completed);

        public ConcurrentQueue<Exception> Errors { get; } = [];

        public Task<T> Invoke<T>(Func<T> action)
        {
            var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            queue.Add(() =>
            {
                try
                {
                    result.SetResult(action());
                }
                catch (Exception error)
                {
                    result.SetException(error);
                }
            });
            return result.Task;
        }

        public override void Post(SendOrPostCallback d, object? state)
        {
            Interlocked.Increment(ref posts);
            queue.Add(() => d(state));
        }

        public override void Send(SendOrPostCallback d, object? state)
        {
            Interlocked.Increment(ref sends);
            if (Environment.CurrentManagedThreadId == ThreadId)
            {
                d(state);
                return;
            }

            using var done = new ManualResetEventSlim();
            Exception? thrown = null;
            queue.Add(() =>
            {
                try
                {
                    d(state);
                }
                catch (Exception error)
                {
                    thrown = error;
                }
                finally
                {
                    done.Set();
                }
            });
            done.Wait();
            if (thrown is not null) throw thrown;
        }

        public override void OperationStarted() => Interlocked.Increment(ref started);

        public override void OperationCompleted() => Interlocked.Increment(ref completed);

        public override SynchronizationContext CreateCopy() => this;

        public void Dispose() => queue.CompleteAdding();

        void Pump()
        {
            SetSynchronizationContext(this);
            foreach (var work in queue.GetConsumingEnumerable())
            {
                try
                {
                    work();
                }
                catch (Exception error)
                {
                    Errors.Enqueue(error);
                }
            }
        }
    }

    /// <summary>
    /// xUnit의 AsyncTestSyncContext를 흉내 낸 문맥: async void의 시작과 끝을 세고, 이어서 할 일을 스레드 풀에서 자기를 문맥으로 두고 돌리며,
    /// 그 예외를 잡아 둔다.
    /// </summary>
    sealed class TrackingContext : SynchronizationContext
    {
        int operations;

        public ConcurrentQueue<Exception> Errors { get; } = [];

        public int Operations => Volatile.Read(ref operations);

        public override void OperationStarted() => Interlocked.Increment(ref operations);

        public override void OperationCompleted() => Interlocked.Decrement(ref operations);

        public override void Post(SendOrPostCallback d, object? state) => ThreadPool.UnsafeQueueUserWorkItem(_ => Run(d, state), null);

        public override void Send(SendOrPostCallback d, object? state) => Run(d, state);

        public override SynchronizationContext CreateCopy() => this;

        void Run(SendOrPostCallback d, object? state)
        {
            var saved = Current;
            SetSynchronizationContext(this);
            try
            {
                d(state);
            }
            catch (Exception error)
            {
                Errors.Enqueue(error);
            }
            finally
            {
                SetSynchronizationContext(saved);
            }
        }
    }
}
