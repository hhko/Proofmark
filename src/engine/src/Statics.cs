using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Proofmark;

/// <summary>
/// 시제품: 앱의 정적 상태를 새로 한다. CLI가 고쳐 쓴 정적 생성자가 시작과 끝을 알려 오므로(AppContext의 "Proofmark.Static"), 돈 적이 있는 것만 끝난 차례대로 다시 돌린다.
/// 끝난 차례이면 남의 정적 필드를 읽는 것은 그 형식보다 늘 뒤다.
/// </summary>
internal static class Statics
{
    static readonly Lock Gate = new();
    static readonly List<Type> Settled = [];
    static volatile bool broken;

    [ThreadStatic] static Type? inner;
    [ThreadStatic] static int depth;

    /// <summary>이 세계에서 정적 생성자 하나가 예외로 끝났다. 진짜 프로그램이면 그 형식에 닿는 것은 모두 예외인데, 여기서는 빈 필드가 보인다. 그 뒤의 결과는 쓰지 않는다.</summary>
    public static bool IsBroken => broken;

    /// <summary>이 스레드가 정적 생성자 안에 있는가.</summary>
    public static bool IsRunning => depth > 0;

    public static void Listen() => AppContext.SetData("Proofmark.Static", (Func<object, object?, object?>)Told);

    /// <summary>새 세계다. 불러온 문맥이 새것이라 정적 생성자를 여기서 돌리지 않을 때 쓴다.</summary>
    public static void Begin() => broken = false;

    /// <summary><paramref name="ended"/>가 null이면 시작이고, 바깥 부름이면 null이 아닌 것을 돌려준다. 끝이면 예외나 빈 문자열이 온다.</summary>
    static object? Told(object type, object? ended)
    {
        var which = (Type)type;
        if (ended is null)
        {
            if (inner == which)
            {
                inner = null;
                return null;
            }

            depth++;
            return inner = which;
        }

        depth--;
        lock (Gate)
        {
            Settled.Remove(which);
            Settled.Add(which);
            if (ended is Exception) broken = true;
        }

        return null;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("Trimming", "IL2072")]
    [UnconditionalSuppressMessage("Trimming", "IL2075")]
    public static unsafe void Renew(IReadOnlyCollection<Assembly> own)
    {
        List<Type> again;
        lock (Gate)
        {
            again = [.. Settled.Where(t => own.Contains(t.Assembly))];
            Settled.RemoveAll(again.Contains);
            broken = false;
        }

        // 정적 생성자가 있는데 돈 적 없는 형식은 건드리지 않는다. 필드에 손대기만 해도 돈다.
        foreach (var type in own.SelectMany(static a => a.GetTypes().Concat(Reruns.ClosedIn(a))))
            if (!type.ContainsGenericParameters && type.TypeInitializer is null && type.Name is not ("<Module>" or "<ProofmarkSwitch>") && !Reruns.IsGenerated(type)) Reruns.ClearAll(type);
        foreach (var type in again) Reruns.ClearAll(type);
        foreach (var type in again) ((delegate*<void>)type.TypeInitializer!.MethodHandle.GetFunctionPointer())();
    }
}
