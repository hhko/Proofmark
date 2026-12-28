using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Proofmark;

/// <summary>
/// 작업(Task, ValueTask)을 돌려주는 메서드의 답을, 원래 작업이 끝난 뒤에 바꾼다. 바로 끝난 작업을 돌려주면 답이 아니라 걸린 시간이 달라진다. 답을 바꾸지 않을 때도 같은 포장을 지나므로 드는 일이 같다.
/// </summary>
[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = StubRun.NotTrimmed)]
[UnconditionalSuppressMessage("Trimming", "IL2060", Justification = StubRun.NotTrimmed)]
[UnconditionalSuppressMessage("AOT", "IL3050", Justification = StubRun.NotTrimmed)]
internal static class AnswerLater
{
    static readonly ConcurrentDictionary<Type, Func<object, object?, bool, object>> Known = [];

    /// <summary>
    /// <paramref name="own"/>이 끝나기를 기다렸다가 <paramref name="swaps"/>면 <paramref name="stub"/>의 답으로 끝나는 작업. 원래 작업이 던진 예외도 답이므로 함께 바꾼다.
    /// </summary>
    public static object Of(object own, object? stub, bool swaps) => Known.GetOrAdd(own.GetType(), static type =>
    {
        if (type == typeof(ValueTask)) return static (own, _, swaps) => new ValueTask(Plain(((ValueTask)own).AsTask(), swaps));
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ValueTask<>)) return Make(nameof(Value), type);
        // async 메서드의 작업은 Task<T>에서 갈라진 숨은 형식이다. 답이 없는 것은 T가 .NET 안의 VoidTaskResult이고, stub이 주는 것은 그런 Task<T>가 아니다.
        for (var at = type; at is not null; at = at.BaseType)
            if (at.IsGenericType && at.GetGenericTypeDefinition() == typeof(Task<>) && at.GetGenericArguments()[0] is not { Name: "VoidTaskResult", Namespace: "System.Threading.Tasks" }) return Make(nameof(Full), at);
        return static (own, _, swaps) => Plain((Task)own, swaps);
    })(own, stub, swaps);

    static Func<object, object?, bool, object> Make(string name, Type type) =>
        typeof(AnswerLater).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)!.MakeGenericMethod(type.GetGenericArguments()[0]).CreateDelegate<Func<object, object?, bool, object>>();

    static async Task Plain(Task own, bool swaps)
    {
        try
        {
            await own.ConfigureAwait(false);
        }
        catch (Exception) when (swaps)
        {
        }
    }

    static async Task<T> Swap<T>(Task<T> own, Task<T>? stub, bool swaps)
    {
        try
        {
            var value = await own.ConfigureAwait(false);
            return swaps ? stub!.Result : value;
        }
        catch (Exception) when (swaps)
        {
            return stub!.Result;
        }
    }

    static object Full<T>(object own, object? stub, bool swaps) => Swap((Task<T>)own, (Task<T>?)stub, swaps);

    static object Value<T>(object own, object? stub, bool swaps) => new ValueTask<T>(Swap(((ValueTask<T>)own).AsTask(), stub is ValueTask<T> known ? known.AsTask() : null, swaps));
}
