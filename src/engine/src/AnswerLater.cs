using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Proofmark;

/// <summary>시제품(#268): 끝난 뒤에 값을 바꾸는 작업. 끔도 같은 포장을 지난다.</summary>
[UnconditionalSuppressMessage("Trimming", "IL2026")]
[UnconditionalSuppressMessage("Trimming", "IL2060")]
[UnconditionalSuppressMessage("Trimming", "IL2070")]
[UnconditionalSuppressMessage("Trimming", "IL2075")]
[UnconditionalSuppressMessage("AOT", "IL3050")]
internal static class AnswerLater
{
    static readonly ConcurrentDictionary<Type, Func<object, object?, int, object>> Known = [];

    public static object Of(object own, object? stub, int way) => Known.GetOrAdd(own.GetType(), static type =>
    {
        if (type == typeof(ValueTask)) return static (own, _, way) => new ValueTask(Plain(((ValueTask)own).AsTask(), way));
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ValueTask<>)) return Make(nameof(Value), type);
        for (var at = type; at is not null; at = at.BaseType)
            if (at.IsGenericType && at.GetGenericTypeDefinition() == typeof(Task<>) && at.GetGenericArguments()[0].IsVisible) return Make(nameof(Full), at);
        return static (own, _, way) => Plain((Task)own, way);
    })(own, stub, way);

    static Func<object, object?, int, object> Make(string name, Type type) =>
        typeof(AnswerLater).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)!.MakeGenericMethod(type.GetGenericArguments()[0]).CreateDelegate<Func<object, object?, int, object>>();

    static async Task Plain(Task own, int way)
    {
        try
        {
            await own.ConfigureAwait(false);
        }
        catch (Exception) when (way == 2)
        {
        }
    }

    static async Task<T> Swap<T>(Task<T> own, Task<T>? stub, int way)
    {
        try
        {
            var value = await own.ConfigureAwait(false);
            return way == 2 ? stub!.Result : value;
        }
        catch (Exception) when (way == 2)
        {
            return stub!.Result;
        }
    }

    static object Full<T>(object own, object? stub, int way) => Swap((Task<T>)own, (Task<T>?)stub, way);

    static object Value<T>(object own, object? stub, int way) => new ValueTask<T>(Swap(((ValueTask<T>)own).AsTask(), stub is ValueTask<T> known ? known.AsTask() : null, way));
}
