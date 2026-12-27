#pragma warning disable IL2026, IL3000, IL2070, IL2072, IL2075
using System.Collections;
using System.Reflection;
using System.Runtime.Loader;

namespace Proofmark;

/// <summary>
/// 시제품: 패키지가 정적 캐시에 담아 둔 제품의 답을 잊게 한다. EF Core는 제품의 OnModelCreating을 한 번 부르고 그 모델을 프로세스가 끝날 때까지 쓴다. 틀린 코드를 바꾸어도
/// 그대로면, 그 설정을 시험하는 맞는 테스트가 틀린 코드에서도 통과한다.
/// <para>
/// 제품을 부른 패키지에서, 태어날 때 비어 있던 정적 모음만 비운다. 처음부터 차 있는 것은 상수 표이므로 두고, 비어 있던 것은 캐시라서 비면 다시 부를 뿐이다. 태어날 때의 모습은 그
/// 패키지를 따로 한 번 더 불러와 본다.
/// </para>
/// </summary>
internal static class PackageCaches
{
    static readonly HashSet<Assembly> Callers = [];
    static List<(FieldInfo Field, FieldInfo? Inner)>? found;
    static int looked;

    public static bool Any { get { lock (Callers) return Callers.Count > 0; } }

    public static string Names { get { lock (Callers) return string.Join(',', Callers.Select(static c => c.GetName().Name)); } }

    public static void Add(Assembly package)
    {
        lock (Callers) Callers.Add(package);
    }

    public static void Clear()
    {
        lock (Callers)
        {
            if (found is null || looked != Callers.Count) (found, looked) = ([.. Callers.SelectMany(Find)], Callers.Count);
            foreach (var (field, inner) in found)
                try
                {
                    if (Read(field, inner) is { } there) Empty(there);
                }
                catch (Exception error) when (error is TargetInvocationException or NotSupportedException or InvalidOperationException or FieldAccessException)
                {
                    // 비우지 못한 캐시. 그것에 기대는 property는 증명을 얻지 못할 뿐이다.
                }
        }
    }

    static List<(FieldInfo, FieldInfo?)> Find(Assembly package)
    {
        List<(FieldInfo, FieldInfo?)> caches = [];
        var born = new AssemblyLoadContext("born").LoadFromAssemblyPath(package.Location);
        foreach (var type in package.GetTypes())
        {
            if (type.ContainsGenericParameters) continue;
            foreach (var field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (field.IsLiteral || field.FieldType.IsValueType) continue;
                if (IsMany(field.FieldType)) Look(field, null);
                else if (field.FieldType.Assembly == package && field.FieldType.IsClass)
                    foreach (var inner in field.FieldType.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                        if (IsMany(inner.FieldType)) Look(field, inner);
            }
        }

        return caches;

        void Look(FieldInfo field, FieldInfo? inner)
        {
            try
            {
                if (born.GetType(field.DeclaringType!.FullName!) is { } same && same.GetField(field.Name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) is { } first
                    && Read(first, inner is null ? null : first.FieldType.GetField(inner.Name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) is IEnumerable many && !many.GetEnumerator().MoveNext())
                    caches.Add((field, inner));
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
