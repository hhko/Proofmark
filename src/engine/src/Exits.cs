using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Proofmark;

/// <summary>
/// 앱이 프로세스의 끝에 하도록 맡긴 일(<see cref="AppDomain.ProcessExit"/>). 틀린 코드를 바꿀 때마다 상태를 새로 하는 것은 프로세스가 끝나고 다시 시작하는 것과 같아야 한다. 그러지 않으면 거기서 닫을
/// 파일과 포트를 다음 상태가 열지 못한다. 그래서 버리는 상태가 맡긴 것을 그때 하고 목록에서 뺀다. 다음 상태는 제 것을 다시 맡긴다.
/// </summary>
internal static class Exits
{
    /// <summary>맡긴 것을 담은 필드. 런타임이 이름을 바꾸면 없고, 그러면 프로세스가 정말 끝날 때 한꺼번에 한다.</summary>
    static readonly FieldInfo? Registered = Field();

    /// <summary>이 어셈블리들이 맡긴 일을 맡긴 차례대로 한다. 거기서 난 예외는 넘긴다: 판정과 상관없다.</summary>
    public static void Run(IReadOnlySet<Assembly> own)
    {
        if (Registered?.GetValue(AppDomain.CurrentDomain) is not EventHandler all) return;
        foreach (var handler in all.GetInvocationList().Cast<EventHandler>().Where(h => own.Contains(h.Method.Module.Assembly)))
        {
            AppDomain.CurrentDomain.ProcessExit -= handler;
            try
            {
                handler(AppDomain.CurrentDomain, EventArgs.Empty);
            }
            catch (Exception)
            {
            }
        }
    }

    [DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicFields, typeof(AppDomain))]
    static FieldInfo? Field() => typeof(AppDomain).GetField(nameof(AppDomain.ProcessExit), BindingFlags.Instance | BindingFlags.NonPublic);
}
