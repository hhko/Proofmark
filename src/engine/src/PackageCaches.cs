using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.Loader;

namespace Proofmark;

/// <summary>
/// 패키지가 정적 캐시에 담아 둔 제품의 답을 잊게 한다(#277). EF Core는 제품의 OnModelCreating을 한 번 부르고 그 모델을 프로세스가 끝날 때까지 쓴다. 틀린 코드를 바꾸어도 그대로면, 그 설정을 시험하는
/// 맞는 property가 틀린 코드에서도 통과한다.
/// 제품을 부른 패키지에서, 태어날 때 비어 있던 정적 모음만 비운다. 처음부터 차 있는 것은 상수 표이므로 두고, 비어 있던 것은 캐시라서 비면 다시 부를 뿐이다. 태어날 때의 모습은 그 패키지를 따로 한 번
/// 더 불러와 본다. 비우지 못한 캐시가 있으면 거기에 기대는 property가 증명을 얻지 못할 뿐이다.
/// </summary>
[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = StubRun.NotTrimmed)]
[UnconditionalSuppressMessage("Trimming", "IL2070", Justification = StubRun.NotTrimmed)]
[UnconditionalSuppressMessage("Trimming", "IL2072", Justification = StubRun.NotTrimmed)]
[UnconditionalSuppressMessage("Trimming", "IL2075", Justification = StubRun.NotTrimmed)]
[UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = StubRun.NotTrimmed)]
internal static class PackageCaches
{
    const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    static readonly HashSet<Assembly> Callers = [];
    static readonly Dictionary<Assembly, List<(FieldInfo Field, FieldInfo? Inner)>> Found = [];

    /// <summary>제품을 부른 패키지가 있는가.</summary>
    public static bool Any
    {
        get
        {
            lock (Callers) return Callers.Count > 0;
        }
    }

    /// <summary>이 패키지가 제품을 불렀다.</summary>
    public static void Add(Assembly package)
    {
        lock (Callers) Callers.Add(package);
    }

    public static void Clear()
    {
        lock (Callers)
        {
            foreach (var package in Callers)
            {
                if (!Found.TryGetValue(package, out var caches)) Found[package] = caches = CachesOf(package);
                foreach (var (field, inner) in caches)
                {
                    try
                    {
                        if (Read(field, inner) is { } there) Empty(there);
                    }
                    catch (Exception error) when (error is TargetInvocationException or NotSupportedException or InvalidOperationException or FieldAccessException)
                    {
                    }
                }
            }
        }
    }

    /// <summary>정적 필드가 모음이거나, 그 패키지의 개체이고 그 안의 필드가 모음인 것.</summary>
    static List<(FieldInfo Field, FieldInfo? Inner)> CachesOf(Assembly package)
    {
        List<(FieldInfo, FieldInfo?)> caches = [];
        var born = new AssemblyLoadContext("born").LoadFromAssemblyPath(package.Location);
        foreach (var field in package.GetTypes().Where(static t => !t.ContainsGenericParameters).SelectMany(static t => t.GetFields(AnyStatic | BindingFlags.DeclaredOnly)))
        {
            if (field.IsLiteral || field.FieldType.IsValueType) continue;
            if (IsMany(field.FieldType)) Look(field, null);
            else if (field.FieldType.Assembly == package && field.FieldType.IsClass)
                foreach (var inner in field.FieldType.GetFields(AnyInstance).Where(static f => IsMany(f.FieldType))) Look(field, inner);
        }

        return caches;

        void Look(FieldInfo field, FieldInfo? inner)
        {
            try
            {
                if (born.GetType(field.DeclaringType!.FullName!)?.GetField(field.Name, AnyStatic) is { } first
                    && Read(first, inner is null ? null : first.FieldType.GetField(inner.Name, AnyInstance)) is IEnumerable many && !many.GetEnumerator().MoveNext()) caches.Add((field, inner));
            }
            catch (Exception error) when (error is TypeInitializationException or TargetInvocationException or NotSupportedException or FileNotFoundException or FileLoadException or TypeLoadException or AmbiguousMatchException)
            {
                // 따로 불러오지 못한 것은 캐시인지 모른다.
            }
        }
    }

    static object? Read(FieldInfo field, FieldInfo? inner) => field.GetValue(null) is { } value ? inner is null ? value : inner.GetValue(value) : null;

    static bool IsMany(Type type) => type != typeof(string) && !type.IsArray && typeof(IEnumerable).IsAssignableFrom(type) && !type.Name.StartsWith("Immutable", StringComparison.Ordinal) && !type.Name.StartsWith("Frozen", StringComparison.Ordinal);

    static void Empty(object many)
    {
        if (many is IDictionary { IsReadOnly: false, IsFixedSize: false } table) table.Clear();
        else if (many is IList { IsReadOnly: false, IsFixedSize: false } list) list.Clear();
        else many.GetType().GetMethod("Clear", Type.EmptyTypes)?.Invoke(many, null);
    }
}
