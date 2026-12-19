namespace Proofmark;

/// <summary>
/// 사례 하나 동안 async void의 시작을 세는 SynchronizationContext(Q428). async void 메서드는 시작할 때 지금의 문맥에 OperationStarted를
/// 알리므로, 본문이 도우미, 대리자, 리플렉션을 거쳐 시작해도 센다. 정적 검사(PMG009, PMG010)가 보지 못한 async void를 실행할 때 잡는다.
/// 이 문맥은 사례 전의 원래 문맥을 감싼다(Q435). Post, Send, OperationStarted, OperationCompleted를 원래 문맥에 넘기므로, 스레드에 묶인
/// 문맥(UI, 전용 스레드)에서는 await 뒤의 본문이 평소처럼 그 스레드에서 돌고, async void를 세는 문맥(xUnit)도 평소처럼 센다. 넘긴 콜백이
/// 도는 동안에는 이 문맥이 지금 문맥이라 await 뒤에 시작한 async void도 센다. 콜백의 예외는 원래 문맥이 평소처럼 다룬다.
/// 원래 문맥이 없을 때만 콜백을 스레드 풀에서 돌린다. 그때 콜백이 던진 예외는 테스트 호스트를 죽이지 않도록 잡아 둔다. 본문이 끝나면
/// (<see cref="Close"/>) 그때까지 보낸 콜백이 모두 끝나기를 기다리므로(<see cref="Drained"/>), 콜백이 본문보다 늦게 던져도 판정이 실행
/// 순서에 따라 갈리지 않는다(<see cref="Escaped"/>). 닫은 뒤에 보낸 콜백은 기다리지 않고 그 예외는 판정에 들지 않는다. 원래 문맥에 넘긴
/// 콜백은 기다리지 않는다. 그 문맥의 스레드가 지금 기다리는 스레드일 수 있어 교착되기 때문이다.
/// 사례마다 새로 만들므로 동시에 도는 property의 셈과 섞이지 않는다. 안쪽 property의 문맥은 바깥 문맥이 아니라 바깥이 감싼 원래 문맥을
/// 감싸므로, 안쪽 사례의 async void는 안쪽 property만 센다.
/// </summary>
internal sealed class AsyncVoidWatch : SynchronizationContext
{
    /// <summary>사례 전의 지금 문맥. 사례가 끝나면 되돌린다.</summary>
    readonly SynchronizationContext? previous;

    /// <summary>넘길 원래 문맥. 바깥 property의 이 문맥이면 그것이 감싼 문맥이다.</summary>
    readonly SynchronizationContext? original;

    readonly Lock gate = new();
    readonly TaskCompletionSource drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
    int started;
    int outstanding;
    bool closed;
    Exception? escaped;

    AsyncVoidWatch(SynchronizationContext? previous, SynchronizationContext? original)
    {
        this.previous = previous;
        this.original = original;
    }

    /// <summary>이 사례 동안 async void가 하나라도 시작했는가.</summary>
    public bool Started => Volatile.Read(ref started) > 0;

    /// <summary>원래 문맥이 없어 스레드 풀에서 돌린, 닫기 전에 보낸 콜백이 던진 첫 예외. 없으면 null.</summary>
    public Exception? Escaped => Volatile.Read(ref escaped);

    /// <summary>닫은 뒤 닫기 전에 보낸 스레드 풀 콜백이 모두 끝나면 끝나는 작업. 원래 문맥이 있으면 닫자마자 끝난다.</summary>
    public Task Drained => drained.Task;

    /// <summary>넘길 원래 문맥: <paramref name="current"/>가 바깥 property의 이 문맥이면 그것이 감싼 문맥이고, 아니면 그대로다.</summary>
    public static SynchronizationContext? OriginalOf(SynchronizationContext? current) => current is AsyncVoidWatch outer ? outer.original : current;

    /// <summary>
    /// 지금 스레드에 새 문맥을 둔다. 사례가 끝나면 <see cref="Exit"/>로 앞의 문맥을 되돌린다. 넘길 원래 문맥은 지금 문맥에서 정한다. CheckAsync는
    /// 첫 사례 앞에서 정한 원래 문맥을 준다. 엔진이 사례 사이에 부른 쪽 문맥으로 돌아오지 않으므로 둘째 사례부터는 지금 문맥이 없다.
    /// </summary>
    public static AsyncVoidWatch Enter() => Enter(OriginalOf(Current));

    /// <inheritdoc cref="Enter()"/>
    public static AsyncVoidWatch Enter(SynchronizationContext? original)
    {
        var watch = new AsyncVoidWatch(Current, original);
        SetSynchronizationContext(watch);
        return watch;
    }

    /// <summary>본문이 끝났다. 이 뒤에 보낸 콜백은 기다리지 않는다. 그 전에 보낸 스레드 풀 콜백이 다 끝나면 <see cref="Drained"/>가 끝난다.</summary>
    public void Close()
    {
        lock (gate)
        {
            closed = true;
            if (outstanding == 0) drained.TrySetResult();
        }
    }

    /// <summary>들어오기 전의 문맥을 되돌린다. 본문이 문맥을 바꾸거나 지웠어도 같다.</summary>
    public void Exit() => SetSynchronizationContext(previous);

    public override void OperationStarted()
    {
        Interlocked.Increment(ref started);
        original?.OperationStarted();
    }

    public override void OperationCompleted() => original?.OperationCompleted();

    public override void Post(SendOrPostCallback d, object? state)
    {
        if (original is not null)
        {
            original.Post(static s => Forwarded(s!), new Work(this, d, state));
            return;
        }

        bool counted;
        lock (gate)
        {
            counted = !closed;
            if (counted) outstanding++;
        }

        ThreadPool.QueueUserWorkItem(static s => s.Watch.RunCaught(s.Callback, s.State, s.Counted), (Watch: this, Callback: d, State: state, Counted: counted), preferLocal: false);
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

    /// <summary>이 문맥을 지금 문맥으로 두고 콜백을 돌린다. 예외는 부른 쪽(원래 문맥이나 Send를 부른 코드)으로 간다.</summary>
    void Run(SendOrPostCallback callback, object? state)
    {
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

    /// <summary>
    /// 원래 문맥이 없을 때 스레드 풀에서 돌린다. 예외가 스레드 풀로 새면 프로세스가 끝나므로 잡아 둔다. 닫기 전에 보낸 콜백(<paramref name="counted"/>)의
    /// 예외만 판정에 남긴다.
    /// </summary>
    void RunCaught(SendOrPostCallback callback, object? state, bool counted)
    {
        try
        {
            Run(callback, state);
        }
        catch (Exception error)
        {
            if (counted) Interlocked.CompareExchange(ref escaped, error, null);
        }
        finally
        {
            if (counted)
            {
                lock (gate)
                {
                    if (--outstanding == 0 && closed) drained.TrySetResult();
                }
            }
        }
    }

    /// <summary>async void를 시작한 사례의 실패 원인. 단언이 아니므로 red로 세지 않는다. 같은 사례의 다른 실패는 안쪽 예외로 남긴다.</summary>
    public static InvalidOperationException Failure(Exception? alongside) => new(
        "The body started an async void method, so the property cannot see when it ends or whether it fails. Return a Task from that method and await it in a Prop.CheckAsync body.",
        alongside);

    /// <summary>
    /// 본문이 문맥에 보낸 콜백이 던졌고, 넘길 원래 문맥이 없던 사례의 실패 원인. 본문 자신의 단언이 아니므로 red로 세지 않는다.
    /// </summary>
    public static InvalidOperationException CallbackFailure(Exception thrown) => new(
        "A callback that the body posted to the synchronization context threw, and no outer context was there to handle it.",
        thrown);

    sealed record Work(AsyncVoidWatch Watch, SendOrPostCallback Callback, object? State);
}
