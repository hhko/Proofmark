namespace Proofmark.Tests;

/// <summary>
/// 작업(Task, ValueTask)을 돌려주는 제품 메서드의 답을 그 작업이 끝난 뒤에 바꾼다(<see cref="AnswerLater"/>). 대조(<c>swaps</c>가 거짓)는 원래 답을, 답 바꾸기는 stub의 답을 준다. 답의 형식은 제품의 것이라
/// 엔진에서 보이지 않는 것(internal, private)이 흔하다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>대조가 주는 답은 원래 작업이 담은 바로 그 객체다. 옮겨 담거나 베끼지 않는다.</item>
/// <item>이미 끝난 작업의 답은 곧바로 끝나 있고, 끝나지 않은 작업의 답은 그 작업보다 먼저 끝나지 않는다.</item>
/// <item>원래 작업의 예외도 답이다. 대조는 그 예외 객체를 그대로 던지고, 답 바꾸기는 예외 대신 stub의 답을 준다. 취소된 작업은 대조에서 취소된 채다.</item>
/// </list>
/// </summary>
[TestClass]
public sealed class AnswerLaterTests
{
    /// <summary>엔진에서 보이지 않는 제품의 형식들.</summary>
    sealed record Quote(decimal Price);

    readonly record struct Point(int X);

    enum Level
    {
        Low,
        High,
    }

    /// <summary>.NET 안에서 답이 없는 작업을 뜻하는 형식과 이름만 같은 제품의 형식.</summary>
    sealed record VoidTaskResult(int Code);

    sealed class Broken() : Exception("broken");

    /// <summary>async 메서드의 작업. 실제 형식은 Task&lt;T&gt;에서 갈라진 .NET 안의 것이다.</summary>
    static async Task<T> Later<T>(T value)
    {
        await Task.Yield();
        return value;
    }

    /// <summary>답이 <paramref name="answer"/>인 작업들이 대조에서 그 답을, 답 바꾸기에서 <paramref name="wrong"/>을 준다. 이미 끝난 작업과 나중에 끝나는 작업, Task와 ValueTask가 모두 같다.</summary>
    static async Task AssertAnswers<T>(T answer, T wrong)
    {
        foreach (var own in (Func<Task<T>>[])[() => Task.FromResult(answer), () => Later(answer)])
        {
            Assert.AreEqual(answer, await (Task<T>)AnswerLater.Of(own(), null, swaps: false), "Task, kept");
            Assert.AreEqual(wrong, await (Task<T>)AnswerLater.Of(own(), Task.FromResult(wrong), swaps: true), "Task, swapped");
            Assert.AreEqual(answer, await (ValueTask<T>)AnswerLater.Of(new ValueTask<T>(own()), null, swaps: false), "ValueTask, kept");
            Assert.AreEqual(wrong, await (ValueTask<T>)AnswerLater.Of(new ValueTask<T>(own()), new ValueTask<T>(wrong), swaps: true), "ValueTask, swapped");
        }
    }

    // ---- 답의 형식 ----

    [TestMethod]
    public async Task Answer_of_a_public_type_is_kept_or_swapped()
    {
        await AssertAnswers(3, -1);
        await AssertAnswers<string?>("a", null);
        await AssertAnswers<List<int>>([1, 2], []);
    }

    [TestMethod]
    public async Task Answer_of_an_internal_type_is_kept_or_swapped()
    {
        await AssertAnswers(new Quote(5), new Quote(0));
        await AssertAnswers<Quote?>(new Quote(5), null);
        await AssertAnswers(new Point(5), default);
        await AssertAnswers<Point?>(new Point(5), null);
        await AssertAnswers(Level.High, Level.Low);
    }

    /// <summary>공개 형식에 담긴 것도 보이지 않는 형식이다.</summary>
    [TestMethod]
    public async Task Answer_that_holds_an_internal_type_is_kept_or_swapped()
    {
        await AssertAnswers<List<Quote>>([new(5)], []);
        await AssertAnswers<Quote[]>([new(5)], []);
        await AssertAnswers((1, new Quote(5)), (0, new Quote(0)));
        await AssertAnswers<IReadOnlyList<List<Quote>>>([[new(5)]], []);
        await AssertAnswers<Func<Quote>?>(static () => new(5), null);
    }

    [TestMethod]
    public Task Answer_of_a_type_named_like_the_one_inside_dotnet_is_an_answer() => AssertAnswers(new VoidTaskResult(5), new VoidTaskResult(0));

    // ---- 때 ----

    /// <summary>답이 언제 나오는지는 그대로다. 바꾼 답이 먼저 나오면 답이 아니라 순서를 바꾼 것이 된다.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Answer_is_not_given_before_the_work_ends(bool swaps)
    {
        TaskCompletionSource<Quote> own = new();

        var given = (Task<Quote>)AnswerLater.Of(own.Task, swaps ? Task.FromResult(new Quote(0)) : null, swaps);

        Assert.IsFalse(given.IsCompleted);
        own.SetResult(new(5));
        Assert.AreEqual(new Quote(swaps ? 0 : 5), await given);
    }

    /// <summary>끝난 작업을 기다리지 않고 <c>Result</c>나 <c>IsCompleted</c>를 보는 코드가 있다.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Finished_work_gives_a_finished_answer(bool swaps)
    {
        var stub = swaps ? Task.FromResult(new Quote(0)) : null;

        Assert.IsTrue(((Task<Quote>)AnswerLater.Of(Task.FromResult(new Quote(5)), stub, swaps)).IsCompletedSuccessfully);
        Assert.IsTrue(((Task)AnswerLater.Of(Task.CompletedTask, Task.CompletedTask, swaps)).IsCompletedSuccessfully);
        Assert.IsTrue(((ValueTask)AnswerLater.Of(default(ValueTask), default(ValueTask), swaps)).IsCompletedSuccessfully);
    }

    // ---- 예외와 취소 ----

    /// <summary>원래 작업의 예외는 대조에서 그대로 나오고, 답 바꾸기에서는 stub의 답이 된다.</summary>
    [TestMethod]
    public async Task Failure_is_kept_or_becomes_the_wrong_answer()
    {
        Broken broken = new();
        foreach (var own in (Func<Task<Quote>>[])[() => Task.FromException<Quote>(broken), Fail])
        {
            Assert.AreSame(broken, await Assert.ThrowsExactlyAsync<Broken>(() => (Task<Quote>)AnswerLater.Of(own(), null, swaps: false)));
            Assert.AreSame(broken, await Assert.ThrowsExactlyAsync<Broken>(() => ((ValueTask<Quote>)AnswerLater.Of(new ValueTask<Quote>(own()), null, swaps: false)).AsTask()));
            Assert.AreEqual(new(0), await (Task<Quote>)AnswerLater.Of(own(), Task.FromResult(new Quote(0)), swaps: true));
            Assert.AreEqual(new(0), await (ValueTask<Quote>)AnswerLater.Of(new ValueTask<Quote>(own()), new ValueTask<Quote>(new Quote(0)), swaps: true));
        }

        async Task<Quote> Fail()
        {
            await Task.Yield();
            throw broken;
        }
    }

    [TestMethod]
    public async Task Cancelled_work_stays_cancelled_or_becomes_the_wrong_answer()
    {
        var own = Task.FromCanceled<Quote>(new(canceled: true));

        var kept = (Task<Quote>)AnswerLater.Of(own, null, swaps: false);

        await Assert.ThrowsAsync<OperationCanceledException>(() => kept);
        Assert.IsTrue(kept.IsCanceled);
        Assert.AreEqual(new(0), await (Task<Quote>)AnswerLater.Of(own, Task.FromResult(new Quote(0)), swaps: true));
    }

    // ---- 결과가 없는 작업 ----

    /// <summary>결과가 없는 <c>async Task</c>의 실제 형식도 .NET 안에서는 결과가 있는 작업이다. 그 결과를 답으로 다루지 않는다.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Work_without_a_result_ends_when_it_ends(bool swaps)
    {
        TaskCompletionSource gate = new();
        var done = 0;

        var task = (Task)AnswerLater.Of(Work(), Task.CompletedTask, swaps);
        var value = (ValueTask)AnswerLater.Of(new ValueTask(Work()), default(ValueTask), swaps);

        Assert.IsFalse(task.IsCompleted);
        Assert.IsFalse(value.IsCompleted);
        gate.SetResult();
        await task;
        await value;
        Assert.AreEqual(2, done);

        async Task Work()
        {
            await gate.Task;
            Interlocked.Increment(ref done);
        }
    }

    [TestMethod]
    public async Task Failure_without_a_result_is_kept_or_disappears()
    {
        Broken broken = new();

        Assert.AreSame(broken, await Assert.ThrowsExactlyAsync<Broken>(() => (Task)AnswerLater.Of(Fail(), null, swaps: false)));
        Assert.AreSame(broken, await Assert.ThrowsExactlyAsync<Broken>(() => ((ValueTask)AnswerLater.Of(new ValueTask(Fail()), null, swaps: false)).AsTask()));
        await (Task)AnswerLater.Of(Fail(), Task.CompletedTask, swaps: true);
        await (ValueTask)AnswerLater.Of(new ValueTask(Fail()), default(ValueTask), swaps: true);

        async Task Fail()
        {
            await Task.Yield();
            throw broken;
        }
    }
}
