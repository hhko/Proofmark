using System.Runtime.ExceptionServices;

namespace Proofmark;

/// <summary>
/// 사례 하나 동안 async void의 시작을 세는 SynchronizationContext(Q428). async void 메서드는 시작할 때 지금의 문맥에 OperationStarted를
/// 알리므로, 본문이 도우미, 대리자, 리플렉션을 거쳐 시작해도 센다. 정적 검사(PMG009, PMG010)가 보지 못한 async void를 실행할 때 잡는다.
/// 이 문맥은 사례 전의 원래 문맥을 감싼다(Q435). Post, Send, OperationStarted, OperationCompleted를 원래 문맥에 넘기고, 원래 문맥이 없으면
/// 콜백을 스레드 풀에서 돌린다. 사례 동안 넘긴 콜백이 도는 동안에는 이 문맥이 지금 문맥이라 await 뒤에 시작한 async void도 센다.
/// 사례가 끝나면 떨어진다(Q437, <see cref="Detach"/>). 그 뒤로는 세지 않고, 늦게 도는 콜백도 이 문맥을 지금 문맥으로 두지 않아 원래 문맥(없으면
/// 없음)을 본다. 엔진은 본문이 보낸 콜백을 기다리지 않는다.
/// 이 문맥이 시작을 센 async void가 던진 예외만 잡아 남기고(<see cref="Swallowed"/>) 넘기지 않는다(Q443). 사례가 끝난 뒤에 던져도 같다. 그
/// property는 이미 async void로 실패했으므로 숨기는 것이 없고, 원래 문맥이 없을 때 스레드 풀에서 호스트를 죽이지 않는다. 그 밖의 콜백 예외는
/// 같은 사례가 async void를 시작했어도 Proofmark가 없을 때처럼 원래 문맥, 스레드 풀, Send를 부른 코드로 그대로 간다.
/// 사례마다 새로 만들므로 동시에 도는 property의 셈과 섞이지 않는다. 안쪽 property의 문맥은 바깥 문맥이 아니라 바깥이 감싼 원래 문맥을
/// 감싸므로, 안쪽 사례의 async void는 안쪽 property만 센다.
/// </summary>
internal sealed class AsyncVoidWatch : SynchronizationContext
{
    /// <summary>사례 전의 지금 문맥. 본문의 동기 부분이 끝나면 되돌린다.</summary>
    readonly SynchronizationContext? previous;

    /// <summary>넘길 원래 문맥. 바깥 property의 이 문맥이면 그것이 감싼 문맥이다.</summary>
    readonly SynchronizationContext? original;

    int started;
    volatile bool detached;
    Exception? swallowed;

    AsyncVoidWatch(SynchronizationContext? previous, SynchronizationContext? original)
    {
        this.previous = previous;
        this.original = original;
    }

    /// <summary>이 사례 동안 async void가 하나라도 시작했는가.</summary>
    public bool Started => Volatile.Read(ref started) > 0;

    /// <summary>이 문맥이 시작을 센 async void가 던져 잡아 둔 첫 예외(Q443). 판정에는 쓰지 않는다.</summary>
    public Exception? Swallowed => Volatile.Read(ref swallowed);

    /// <summary>넘길 원래 문맥: <paramref name="current"/>가 바깥 property의 이 문맥이면 그것이 감싼 문맥이고, 아니면 그대로다.</summary>
    public static SynchronizationContext? OriginalOf(SynchronizationContext? current) => current is AsyncVoidWatch outer ? outer.original : current;

    /// <summary>
    /// 지금 스레드에 새 문맥을 둔다. 본문의 동기 부분이 끝나면 <see cref="Exit"/>로 앞의 문맥을 되돌리고, 사례가 끝나면 <see cref="Detach"/>한다.
    /// 넘길 원래 문맥은 지금 문맥에서 정한다.
    /// </summary>
    public static AsyncVoidWatch Enter() => Enter(OriginalOf(Current));

    /// <summary>
    /// <see cref="Enter()"/>와 같되 넘길 원래 문맥을 받는다. CheckAsync는 첫 사례 앞에서 정한 원래 문맥을 준다. 엔진이 사례 사이에 부른 쪽
    /// 문맥으로 돌아오지 않으므로 둘째 사례부터는 지금 문맥이 없다.
    /// </summary>
    public static AsyncVoidWatch Enter(SynchronizationContext? original)
    {
        var watch = new AsyncVoidWatch(Current, original);
        SetSynchronizationContext(watch);
        return watch;
    }

    /// <summary>들어오기 전의 문맥을 되돌린다. 본문이 문맥을 바꾸거나 지웠어도 같다.</summary>
    public void Exit() => SetSynchronizationContext(previous);

    /// <summary>사례가 끝났다. 이 뒤로는 async void의 시작을 세지 않고, 늦게 도는 콜백에 이 문맥을 지금 문맥으로 두지 않는다.</summary>
    public void Detach() => detached = true;

    public override void OperationStarted()
    {
        if (!detached) Interlocked.Increment(ref started);
        original?.OperationStarted();
    }

    public override void OperationCompleted() => original?.OperationCompleted();

    public override void Post(SendOrPostCallback d, object? state)
    {
        // 런타임의 AsyncMethodBuilderCore.ThrowAsync는 async void의 예외를 그 메서드가 시작할 때 잡은 문맥에 ExceptionDispatchInfo를 상태로
        // Post한다. 그것으로 센 async void의 예외를 알아본다. 런타임이 이 모양을 바꾸면 그 예외는 숨지 않고 원래 문맥이나 스레드 풀로 드러나게
        // 지나간다(원래 문맥이 없으면 호스트가 끝난다). 셈이 없는 문맥이면 이 문맥으로 시작한 async void가 없으므로 그대로 넘긴다.
        if (state is ExceptionDispatchInfo thrown && Started)
        {
            Interlocked.CompareExchange(ref swallowed, thrown.SourceException, null);
            return;
        }

        if (original is null) ThreadPool.QueueUserWorkItem(static s => Forwarded(s), new Work(this, d, state), preferLocal: false);
        else original.Post(static s => Forwarded(s!), new Work(this, d, state));
    }

    public override void Send(SendOrPostCallback d, object? state)
    {
        if (original is null) Run(d, state);
        else original.Send(static s => Forwarded(s!), new Work(this, d, state));
    }

    public override SynchronizationContext CreateCopy() => this;

    static void Forwarded(object work)
    {
        var (watch, callback, state) = (Work)work;
        watch.Run(callback, state);
    }

    /// <summary>
    /// 콜백을 돌린다. 사례 동안이면 이 문맥을 지금 문맥으로 두고, 떨어진 뒤면 지금 문맥을 건드리지 않는다. 예외는 잡지 않고 부른 쪽(원래 문맥,
    /// 스레드 풀, Send를 부른 코드)으로 간다.
    /// </summary>
    void Run(SendOrPostCallback callback, object? state)
    {
        if (detached)
        {
            callback(state);
            return;
        }

        var saved = Current;
        SetSynchronizationContext(this);
        try
        {
            callback(state);
        }
        finally
        {
            SetSynchronizationContext(saved);
        }
    }

    /// <summary>async void를 시작한 사례의 실패 원인. 단언이 아니므로 red로 세지 않는다. 같은 사례의 다른 실패는 안쪽 예외로 남긴다.</summary>
    public static InvalidOperationException Failure(Exception? alongside) => new(
        "The body started an async void method, so the property cannot see when it ends or whether it fails. Return a Task from that method and await it in a Prop.CheckAsync body.",
        alongside);

    sealed record Work(AsyncVoidWatch Watch, SendOrPostCallback Callback, object? State);
}
