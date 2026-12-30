using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Proofmark;

/// <summary>
/// property를 다시 돌리는 가장 싼 길: 테스트 플랫폼을 거치지 않고, 새 인스턴스로 그 메서드만 부른다(#275). CLI가 그래도 된다고 가린 것(<see cref="PropertyReach.Direct"/>)에만 쓴다. 프레임워크가
/// 하는 일과 다른 데가 있어도 틀리게 증명하지는 않는다: 그 때문에 난 실패는 원래 코드에서도 난다.
/// </summary>
[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = StubRun.NotTrimmed)]
[UnconditionalSuppressMessage("Trimming", "IL2059", Justification = StubRun.NotTrimmed)]
[UnconditionalSuppressMessage("Trimming", "IL2072", Justification = StubRun.NotTrimmed)]
[UnconditionalSuppressMessage("Trimming", "IL2075", Justification = StubRun.NotTrimmed)]
[UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = StubRun.NotTrimmed)]
internal static class DirectCalls
{
    /// <summary>이 어셈블리에서 바로 불러도 되는 property와, 그 메서드를 처음부터 부르는 것. <paramref name="only"/>를 주면 그것만이다.</summary>
    public static IEnumerable<(string Id, Action Call)> In(Assembly test, string? only = null)
    {
        RuntimeHelpers.RunModuleConstructor(test.ManifestModule.ModuleHandle);
        if (PropertyRegistry.Owner(test) is not { } owner) return [];
        // 만들어진 등록부의 ID와 CLI가 메타데이터에서 읽은 ID가 같을 때만 부른다.
        HashSet<string> ids = [with(StringComparer.Ordinal), .. PropertyRegistry.IdsOf(owner)];
        var name = test.GetName().Name;
        return StubPlan.Current!.Properties.Where(p => p is { Id: { } id } && p.Assembly == name && (only is null || id == only) && p.Reach.HasFlag(PropertyReach.Direct) && ids.Contains(id) && !StubRun.IsLeftOut(id))
            .Select(p => (Id: p.Id!, Method: MethodOf(test.ManifestModule, p))).Where(static p => p.Method is not null).Select(static p => (p.Id, (Action)(() => Call(p.Method!))));
    }

    /// <summary>계획이 가리킨 메서드. 이 어셈블리가 계획을 만든 빌드가 아니면 그 토큰은 다른 메서드이고, 부르지 않는다.</summary>
    public static MethodInfo? MethodOf(Module module, PlannedProperty property)
    {
        try
        {
            return module.ResolveMethod(property.Token) is MethodInfo { DeclaringType: { } type } method && method.GetCustomAttribute<PropositionAttribute>() is { } mark
                && (mark.Id ?? type.FullName + "." + method.Name) == property.Id ? method : null;
        }
        catch (Exception error) when (error is ArgumentException or BadImageFormatException)
        {
            return null;
        }
    }

    static void Call(MethodInfo method)
    {
        try
        {
            TaskOf(method.Invoke(method.IsStatic ? null : Activator.CreateInstance(method.DeclaringType!), null))?.GetAwaiter().GetResult();
        }
        catch (Exception)
        {
            // 결과는 엔진이 이미 받아 두었다(HeldFailure).
        }
    }

    /// <summary>테스트 메서드가 돌려준 것 가운데 끝날 때까지 기다릴 것. 테스트 프레임워크는 <see cref="ValueTask"/>도 기다린다. 기다리지 않으면 아직 도는 검사가 다음 것에 섞인다.</summary>
    static Task? TaskOf(object? given) => given switch
    {
        Task task => task,
        ValueTask task => task.AsTask(),
        { } other when other.GetType() is { IsGenericType: true } type && type.GetGenericTypeDefinition() == typeof(ValueTask<>) => (Task?)type.GetMethod(nameof(ValueTask<>.AsTask))!.Invoke(other, null),
        _ => null,
    };

    /// <summary>
    /// 앱의 어셈블리를 새로 불러온 문맥에서 그 property를 부르는 것. 정적 상태가 모두 새것이다. 엔진과 테스트 프레임워크와 .NET은 프로세스에 하나다: 닫힌 property(<see cref="PropertyReach.Closed"/>)는
    /// 그것들의 상태를 바꾸지 않는다. 다 불렀으면 돌려준 것을 버린다.
    /// </summary>
    public static IDisposable InWorld(Assembly test, string id, out Action? call)
    {
        World world = new(Path.GetDirectoryName(test.Location)!);
        call = In(world.LoadFromAssemblyName(new(test.GetName().Name!)), id).Select(static p => p.Call).FirstOrDefault();
        return world;
    }

    /// <summary>앱의 어셈블리를 새로 불러온 문맥에서 이 형식의 정적 생성자를 원래 코드로 돌리고, 그것을 끝낸 예외를 돌려준다.</summary>
    public static Exception? Initialize(Type type)
    {
        using World world = new(Path.GetDirectoryName(type.Assembly.Location)!);
        try
        {
            var copy = world.LoadFromAssemblyName(new(type.Assembly.GetName().Name!)).ManifestModule.ResolveType(type.MetadataToken);
            BodySwitch.Clean(() => RuntimeHelpers.RunClassConstructor(copy.TypeHandle));
            return null;
        }
        catch (Exception error)
        {
            return error;
        }
    }

    sealed class World(string folder) : AssemblyLoadContext("world"), IDisposable
    {
        /// <summary>여기에 불러온 제품에는 더 알리지 않는다.</summary>
        public void Dispose() => BodySwitch.Drop(this);


        protected override Assembly? Load(AssemblyName name) =>
            name.Name is not { } own || own == "Proofmark" || IsFramework(own) || Path.Combine(folder, own + ".dll") is not { } file || !File.Exists(file) ? null : LoadFromAssemblyPath(file);
    }

    /// <summary>테스트 프레임워크와 그 플랫폼의 어셈블리인가.</summary>
    public static bool IsFramework(string name) => name.StartsWith("MSTest", StringComparison.Ordinal) || name.StartsWith("Microsoft.VisualStudio.TestPlatform", StringComparison.Ordinal) || name.StartsWith("Microsoft.Testing.", StringComparison.Ordinal)
        || name.StartsWith("xunit", StringComparison.OrdinalIgnoreCase) || name.StartsWith("nunit", StringComparison.OrdinalIgnoreCase) || name.StartsWith("TUnit", StringComparison.Ordinal);
}
