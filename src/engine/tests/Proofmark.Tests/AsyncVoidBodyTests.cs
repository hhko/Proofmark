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
