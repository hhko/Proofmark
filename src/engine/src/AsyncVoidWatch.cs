namespace Proofmark;

/// <summary>
/// 사례 하나 동안 async void의 시작을 세는 SynchronizationContext(Q428). async void 메서드는 시작할 때 지금의 문맥에 OperationStarted를
/// 알리므로, 본문이 도우미, 대리자, 리플렉션을 거쳐 시작해도 센다. 정적 검사(PMG009, PMG010)가 보지 못한 async void를 실행할 때 잡는다.
/// 이어서 할 일(Post)은 스레드 풀에서 이 문맥을 두고 돌린다. 단일 스레드로 모으지 않으므로 본문이 작업을 막고 기다려도 교착되지 않고,
/// async 본문이 await한 뒤에 시작한 async void도 센다. 사례가 끝난 뒤 async void가 던진 예외는 이 문맥으로 오므로 삼킨다. 그 property는
/// 이미 실패했고, 스레드 풀로 새면 테스트 호스트가 죽는다.
/// 사례마다 새로 만들므로 동시에 도는 property나 안쪽 property의 셈과 섞이지 않는다.
/// </summary>
internal sealed class AsyncVoidWatch : SynchronizationContext
{
    readonly SynchronizationContext? previous;
    int started;

    AsyncVoidWatch(SynchronizationContext? previous) => this.previous = previous;

    /// <summary>이 사례 동안 async void가 하나라도 시작했는가.</summary>
    public bool Started => Volatile.Read(ref started) > 0;

    /// <summary>지금 스레드에 새 문맥을 둔다. 사례가 끝나면 <see cref="Exit"/>로 앞의 문맥을 되돌린다.</summary>
    public static AsyncVoidWatch Enter()
    {
        var watch = new AsyncVoidWatch(Current);
        SetSynchronizationContext(watch);
        return watch;
    }

    /// <summary>들어오기 전의 문맥을 되돌린다. 본문이 문맥을 바꾸거나 지웠어도 같다.</summary>
    public void Exit() => SetSynchronizationContext(previous);

    public override void OperationStarted() => Interlocked.Increment(ref started);

    public override void OperationCompleted()
    {
    }

    public override void Post(SendOrPostCallback d, object? state) => ThreadPool.QueueUserWorkItem(static s => s.Watch.Run(s.Callback, s.State), (Watch: this, Callback: d, State: state), preferLocal: false);

    public override void Send(SendOrPostCallback d, object? state) => d(state);

    public override SynchronizationContext CreateCopy() => this;

    void Run(SendOrPostCallback callback, object? state)
    {
        var saved = Current;
        SetSynchronizationContext(this);
        try
        {
            callback(state);
        }
        catch (Exception)
        {
            // async void가 던진 예외다. 그 property는 async void를 시작해 이미 실패로 끝났다.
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
}
