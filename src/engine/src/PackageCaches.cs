using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.Loader;

namespace Proofmark;

/// <summary>
/// 패키지가 정적 캐시에 담아 둔 제품의 답을 잊게 한다(#277). EF Core는 제품의 OnModelCreating을 한 번 부르고 그 모델을 프로세스가 끝날 때까지 쓴다. 틀린 코드를 바꾸어도 그대로면, 그 설정을 시험하는
/// 맞는 property가 틀린 코드에서도 통과한다.
/// 제품을 부른 패키지에서, 태어날 때 비어 있던 정적 모음만 비운다. 처음부터 차 있는 것은 상수 표이므로 두고, 비어 있던 것은 캐시라서 비면 다시 부를 뿐이다. 태어날 때의 모습은 그 패키지를 따로 한 번
/// 더 불러와 본다. 비우지 못한 캐시에 원래 코드의 답이 남으면 틀린 증명으로 이어질 수 있다(<see cref="Statics"/>). 비우지 못한 것은 <see cref="AnyLeft"/>로 안다. 모음이 아닌 필드, 배열, 바뀌지 않는 모음, 태어날 때의
/// 모습을 보다가 던진 필드에 담긴 답은 알지 못한다.
/// </summary>
[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = StubRun.NotTrimmed)]
[UnconditionalSuppressMessage("Trimming", "IL2070", Justification = StubRun.NotTrimmed)]
[UnconditionalSuppressMessage("Trimming", "IL2072", Justification = StubRun.NotTrimmed)]
[UnconditionalSuppressMessage("Trimming", "IL2075", Justification = StubRun.NotTrimmed)]
[UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = StubRun.NotTrimmed)]
internal static class PackageCaches
{
    const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>
    /// 제품을 부른 패키지. 이 잠금은 짧게만 쥐고, 쥔 채 남의 코드를 부르지 않는다: 패키지는 제 잠금을 쥔 채 제품을 부르고, 거기서 <see cref="Add"/>가 이것을 기다린다. 비우는 일은 그 패키지의 잠금을 기다리므로
    /// <see cref="Gate"/>를 따로 둔다.
    /// </summary>
    static readonly HashSet<Assembly> Callers = [];

    static readonly Lock Gate = new();
    static readonly Dictionary<Assembly, List<(FieldInfo Field, FieldInfo? Inner)>> Found = [];

    static volatile bool left;

    /// <summary>따로 불러오지 못해 무엇이 캐시인지 모르는 패키지가 있다.</summary>
    static bool isUnseen;

    /// <summary>제품을 부른 패키지가 있는가.</summary>
    public static bool Any
    {
        get
        {
            lock (Callers) return Callers.Count > 0;
        }
    }

    /// <summary>마지막으로 비운 뒤에도 옛 답이 남았을 수 있는가: 비우는 방법이 없거나 비우다 던져서 무엇이 남은 모음이 있거나, 따로 불러오지 못해 무엇이 캐시인지 모르는 패키지가 있다.</summary>
    public static bool AnyLeft => left;

    /// <summary>이 패키지가 제품을 불렀다.</summary>
    public static void Add(Assembly package)
    {
        lock (Callers) Callers.Add(package);
    }

    public static void Clear()
    {
        lock (Gate)
        {
            List<Assembly> packages;
            lock (Callers) packages = [.. Callers];
            foreach (var package in packages.Where(static one => !Found.ContainsKey(one))) Found[package] = CachesOf(package);
            List<(FieldInfo Field, FieldInfo? Inner)> caches = [.. Found.Values.SelectMany(static one => one)];
            foreach (var (field, inner) in caches)
            {
                try
                {
                    if (Read(field, inner) is { } there) Empty(there);
                }
                catch (Exception)
                {
                    // 남의 모음은 무엇이든 던질 수 있다. 이 하나만 비우지 못한 것이다.
                }
            }

            // 다른 모음을 감싼 것은 그것이 비어야 빈다. 그래서 모두 비운 뒤에 본다.
            left = isUnseen || caches.Exists(static one => !Statics.Try(() => Read(one.Field, one.Inner) is not IEnumerable there || IsEmpty(there)));
        }
    }

    /// <summary>정적 필드가 모음이거나, 그 패키지의 개체이고 그 안의 필드가 모음인 것.</summary>
    static List<(FieldInfo Field, FieldInfo? Inner)> CachesOf(Assembly package)
    {
        List<(FieldInfo, FieldInfo?)> caches = [];
        if (Statics.Try(() => new AssemblyLoadContext("born").LoadFromAssemblyPath(package.Location)) is not { } born)
        {
            // 메모리에서 불러온 것은 디스크에 없다.
            isUnseen = true;
            return caches;
        }

        foreach (var field in Statics.TypesOf(package).Where(static t => !t.ContainsGenericParameters).SelectMany(static t => t.GetFields(AnyStatic | BindingFlags.DeclaredOnly)))
        {
            if (field.IsLiteral || Statics.TypeOf(field) is not { IsValueType: false } type) continue;
            if (IsMany(type)) Look(field, null);
            else if (type.Assembly == package && type.IsClass)
                foreach (var inner in type.GetFields(AnyInstance).Where(static f => Statics.TypeOf(f) is { } own && IsMany(own))) Look(field, inner);
        }

        return caches;

        void Look(FieldInfo field, FieldInfo? inner)
        {
            // 묻다가 던지면 캐시인지 모른다.
            if (Statics.Try(() => born.GetType(field.DeclaringType!.FullName!)?.GetField(field.Name, AnyStatic) is { } first
                && Read(first, inner is null ? null : first.FieldType.GetField(inner.Name, AnyInstance)) is IEnumerable many && IsEmpty(many))) caches.Add((field, inner));
        }
    }

    static object? Read(FieldInfo field, FieldInfo? inner) => field.GetValue(null) is { } value ? inner is null ? value : inner.GetValue(value) : null;

    static bool IsMany(Type type) => type != typeof(string) && !type.IsArray && typeof(IEnumerable).IsAssignableFrom(type) && !type.Name.StartsWith("Immutable", StringComparison.Ordinal) && !type.Name.StartsWith("Frozen", StringComparison.Ordinal);

    static bool IsEmpty(IEnumerable many)
    {
        var all = many.GetEnumerator();
        using (all as IDisposable) return !all.MoveNext();
    }

    static void Empty(object many)
    {
        if (many is IDictionary { IsReadOnly: false, IsFixedSize: false } table) table.Clear();
        else if (many is IList { IsReadOnly: false, IsFixedSize: false } list) list.Clear();
        else many.GetType().GetMethod("Clear", Type.EmptyTypes)?.Invoke(many, null);
    }
}
