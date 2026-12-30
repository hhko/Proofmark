using System.Threading.Channels;

namespace Proofmark.Tests;

/// <summary>
/// 답을 나중에 주는 제품 메서드를 기다리는 여러 방법(<see cref="AnswerLater"/>). 부르는 쪽은 끝나지 않는 일을 제 한도로 그만두고, 답 하나를 여러 번 기다리고, 제 문맥의 스레드를 붙잡은 채 기다린다. 그때 틀린 답이 아니라 답을 감싼 탓에
/// 달라지는 것이 있으면 맞는 property가 실패한다. 답의 형식, 때, 예외는 <see cref="AnswerLaterTests"/>에 있다.
/// </summary>
[TestClass]
public sealed class AnswerLaterWaitTests
{
    /// <summary>스스로 끝나는 일을 기다리는 한도. 값은 가설이다.</summary>
    static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    sealed record Quote(int Price);

    static readonly Quote Right = new(5), Wrong = new(0);

    /// <summary>끝나지 않는 일의 답은 틀린 답이라도 나오지 않는다. 부르는 쪽은 막히지 않고 제 한도로 그만둔다.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Work_that_never_ends_never_answers(bool swaps)
    {
        Task[] given =
        [
            (Task)AnswerLater.Of(new TaskCompletionSource<Quote>().Task, Task.FromResult(Wrong), swaps),
            ((ValueTask<Quote>)AnswerLater.Of(new ValueTask<Quote>(new TaskCompletionSource<Quote>().Task), new ValueTask<Quote>(Wrong), swaps)).AsTask(),
            (Task)AnswerLater.Of(new TaskCompletionSource().Task, Task.CompletedTask, swaps),
            ((ValueTask)AnswerLater.Of(new ValueTask(new TaskCompletionSource().Task), default(ValueTask), swaps)).AsTask(),
        ];

        await Assert.ThrowsExactlyAsync<TimeoutException>(() => Task.WhenAny(given).WaitAsync(TimeSpan.FromMilliseconds(200)));

        Assert.IsFalse(Array.Exists(given, static one => one.IsCompleted));
    }

    /// <summary>답 하나를 여럿이, 끝나기 전부터와 끝난 뒤에 기다린다. 모두 같은 객체를 받는다.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Answer_can_be_awaited_many_times(bool swaps)
    {
        TaskCompletionSource<Quote> own = new();
        var task = (Task<Quote>)AnswerLater.Of(own.Task, Task.FromResult(Wrong), swaps);
        var value = (ValueTask<Quote>)AnswerLater.Of(new ValueTask<Quote>(own.Task), new ValueTask<Quote>(Wrong), swaps);
        List<Task<Quote>> waiting = [.. Enumerable.Range(0, 8).SelectMany(_ => (Task<Quote>[])[Task.Run(async () => await task), Task.Run(async () => await value)])];

        own.SetResult(Right);

        foreach (var answer in (Quote[])[.. await Task.WhenAll(waiting), await task, await task, await value, await value, task.Result, value.Result, await value.AsTask()])
            Assert.AreSame(swaps ? Wrong : Right, answer);
        Assert.AreSame(Right, await own.Task, "The work itself keeps its answer.");
    }

    /// <summary>제품이 같은 작업을 여러 번 돌려주면(담아 둔 답) 부를 때마다 답이 나온다.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Work_that_is_given_again_answers_again(bool swaps)
    {
        var kept = Task.FromResult(Right);

        for (var round = 0; round < 3; round++) Assert.AreSame(swaps ? Wrong : Right, await (Task<Quote>)AnswerLater.Of(kept, Task.FromResult(Wrong), swaps));
    }

    /// <summary>채널의 읽기처럼 한 번만 기다릴 수 있는 작업이 있다. 감싼 것은 그 작업을 한 번만 기다리고, 제 답은 여러 번 준다.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Work_that_can_be_awaited_once_answers(bool swaps)
    {
        var channel = Channel.CreateUnbounded<Quote>(new() { SingleReader = true });

        for (var round = 1; round <= 3; round++)
        {
            var given = (ValueTask<Quote>)AnswerLater.Of(channel.Reader.ReadAsync(CancellationToken.None), new ValueTask<Quote>(Wrong), swaps);
            Assert.IsFalse(given.IsCompleted);
            channel.Writer.TryWrite(new(round));
            Assert.AreEqual(swaps ? Wrong : new(round), await given);
            Assert.AreEqual(swaps ? Wrong : new(round), await given);
        }
    }

    /// <summary>제 문맥의 스레드가 답을 기다리느라 막혀 있어도 답이 나온다. 감싼 것이 그 문맥에서 이어지려 하면 서로 기다린다.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Answer_reaches_a_thread_that_blocks_its_context(bool swaps)
    {
        Quote? answer = null;
        Thread caller = new(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new BlockedContext());
            TaskCompletionSource<Quote> own = new();
            var given = (Task<Quote>)AnswerLater.Of(own.Task, Task.FromResult(Wrong), swaps);
            ThreadPool.QueueUserWorkItem(_ => own.SetResult(Right));
            if (given.Wait(Limit)) answer = given.Result;
        });

        caller.Start();
        caller.Join();

        Assert.AreSame(swaps ? Wrong : Right, answer);
    }

    /// <summary>제 스레드가 막혀 있어 받은 일을 하지 못하는 문맥(화면의 스레드에서 Result를 부른 때).</summary>
    sealed class BlockedContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state)
        {
        }
    }

    /// <summary>.NET이 만드는 작업은 모습마다 실제 형식이 다르다. 모두 답을 준다.</summary>
    [TestMethod]
    public async Task Work_of_every_shape_answers()
    {
        foreach (var (name, own) in ((string, Func<Task<Quote>>)[])[
            ("Task.Run", static () => Task.Run(static () => Right)),
            ("Task.Run of an async method", static () => Task.Run(static async () =>
            {
                await Task.Yield();
                return Right;
            })),
            ("ContinueWith", static () => Task.CompletedTask.ContinueWith(static _ => Right, TaskScheduler.Default)),
            ("Unwrap", static () => Task.Run(static () => Task.FromResult(Right))),
            ("WaitAsync", static () => Task.Run(static () => Right).WaitAsync(Limit)),
            ("a value task", static () => new ValueTask<Quote>(Right).AsTask()),
        ])
        {
            Assert.AreSame(Right, await (Task<Quote>)AnswerLater.Of(own(), null, swaps: false), name);
            Assert.AreSame(Wrong, await (Task<Quote>)AnswerLater.Of(own(), Task.FromResult(Wrong), swaps: true), name);
        }

        CollectionAssert.AreEqual((Quote[])[Right, Right], await (Task<Quote[]>)AnswerLater.Of(Task.WhenAll(Task.Run(static () => Right), Task.FromResult(Right)), null, swaps: false));
        CollectionAssert.AreEqual((Quote[])[], await (Task<Quote[]>)AnswerLater.Of(Task.WhenAll(Task.Run(static () => Right), Task.FromResult(Right)), Task.FromResult<Quote[]>([]), swaps: true));
    }

    /// <summary>답이 다시 작업인 것도 있다. 그 작업은 답이지 기다릴 것이 아니다.</summary>
    [TestMethod]
    public async Task Answer_that_is_work_is_not_awaited()
    {
        Task never = new TaskCompletionSource().Task;

        Assert.AreSame(never, await (Task<Task>)AnswerLater.Of(Task.FromResult(never), null, swaps: false));
        Assert.AreSame(Task.CompletedTask, await (Task<Task>)AnswerLater.Of(Task.FromResult(never), Task.FromResult(Task.CompletedTask), swaps: true));
    }
}
