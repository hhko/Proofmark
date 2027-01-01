using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace Proofmark.Cli;

/// <summary>
/// 받은 값에서 셈한 엉뚱한 답(#368). 엉뚱하게 고친 제품(<see cref="EngineStubs.Scrambled"/>)의 본문이 부르므로 공개 형식이다. 사용자가 부르는 것이 아니다.
/// <para>
/// 한 사례에서는 같은 메서드가 같은 내용을 받으면 늘 같은 답을 낸다. 그러지 않으면 두 번 불러 견주기만 하는 약한 property가 틀린 코드를 거부한 것이 된다. 그래서 참조, 문화권, 숫자의 자릿수, 집합에 넣은 차례에는 답이 달리지 않는다.
/// </para>
/// <para>
/// 새로 만드는 것은 제품의 형식뿐이다(생성자를 부르지 않고 필드를 채운다). .NET과 다른 패키지의 형식은 받은 것 가운데서 고르거나 공개된 길로 만든다. 만들 줄 모르면 default stub의 빈 값을 그대로 둔다.
/// </para>
/// </summary>
public static class WrongAnswers
{
    /// <summary>고친 제품 옆에 두는 파일. 줄마다 어셈블리 이름, 메서드의 번호, 그 메서드가 제 객체에서 쓰는 필드의 행 번호들이다.</summary>
    internal const string WritesFile = "scrambled.txt";

    internal const string NotTrimmed = "The CLI is a dotnet tool: it is neither trimmed nor compiled ahead of time.";

    /// <summary>지금 도는 사례. 사례마다 다른 틀린 코드다: 하나로 고정하면 넣을 값이 몇 가지뿐인 맞는 property가 우연히 통과한다.</summary>
    internal static int Case { get; set; }

    /// <summary>제품을 놓은 폴더. 여기 있는 어셈블리의 형식만 제품의 것이다.</summary>
    static string home = "";

    /// <summary>답이 있는 메서드가 쓰는 필드. 어느 답에도 들지 않는다: 담아 둔 값인지 진짜 상태인지 가를 수 없다(#368).</summary>
    static HashSet<(string Assembly, int Row)> written = [];

    static Dictionary<int, int[]> writes = [];

    static readonly ConcurrentDictionary<Assembly, bool> products = [];

    static readonly ConcurrentDictionary<Type, FieldInfo[]> fields = [];

    /// <summary>엉뚱한 답을 내는 제품이면 준비하고 참이다. 앱을 읽기 전에 부른다.</summary>
    internal static bool Begin(string product)
    {
        var file = Path.Combine(product, WritesFile);
        if (!File.Exists(file)) return false;
        home = product;
        foreach (var line in File.ReadLines(file))
        {
            var parts = line.Split('\t');
            int[] rows = [.. parts[2].Split(' ').Select(static row => int.Parse(row, CultureInfo.InvariantCulture))];
            writes.Add(int.Parse(parts[1], CultureInfo.InvariantCulture), rows);
            written.UnionWith(rows.Select(row => (parts[0], row)));
        }

        return true;
    }

    // ---- 고친 본문이 부르는 것 ----

    /// <summary>본문의 맨 앞에서 받은 것을 읽는다. 물건이 있는 메서드면 그 물건이 첫째다. 돌려준 것을 아래의 것들에 넘긴다.</summary>
    public static object?[] Read(object?[] received, int place) => [new WrongAnswer(received, place), received];

    /// <summary>엉뚱한 답 하나. 만들 줄 모르거나 만들다 예외가 나면 <paramref name="blank"/>다: 원래 코드가 만든 적 없는 것이라, 만들지 못한 것이 제품의 예외로 보이면 안 된다.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failure to make a wrong answer must not look like an exception of the product.")]
    public static T Of<T>(T blank, object?[] read, int part)
    {
        try
        {
            return Reader(read).Answer(typeof(T), part) is T made ? made : blank;
        }
        catch (Exception)
        {
            return blank;
        }
    }

    /// <summary>답이 없는 메서드: 받은 것과 제 물건을 엉뚱하게 바꾼다.</summary>
    public static void Change(object?[] read)
    {
        var received = (object?[])read[1]!;
        for (var at = 0; at < received.Length; at++) Reader(read).Change(received[at], at);
    }

    /// <summary>받은 자리들(Span)의 값을 바꾼다. 개수는 바꿀 수 없다.</summary>
    public static void ChangeSpan<T>(Span<T> target, object?[] read, int part)
    {
        for (var at = 0; at < target.Length; at++) target[at] = Of(target[at], read, unchecked(part * 65_537 + at + 1));
    }

    /// <summary>답이 있으면서 제 필드에 쓰는 메서드: 원래 쓰던 필드만 엉뚱하게 바꾼다.</summary>
    public static void ChangeWritten(object?[] read, int place)
    {
        if (((object?[])read[1]!)[0] is { } self) Reader(read).ChangeFields(self, writes[place], 0);
    }

    /// <summary>바꾼 구조체. 상자에 담아 바꾸므로 본문이 제자리에 다시 넣는다.</summary>
    public static T Self<T>(object?[] read) => (T)((object?[])read[1]!)[0]!;

    static WrongAnswer Reader(object?[] read) => (WrongAnswer)read[0]!;

    // ---- 형식 ----

    [UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = NotTrimmed)]
    internal static bool IsProduct(Type type) => products.GetOrAdd(type.Assembly, static a => !a.IsDynamic && home.Length > 0 && string.Equals(Path.GetDirectoryName(a.Location), home, StringComparison.OrdinalIgnoreCase));

    internal static bool IsWritten(FieldInfo field) => written.Count > 0 && written.Contains((field.Module.Assembly.GetName().Name!, field.MetadataToken & 0xFFFFFF));

    /// <summary>물려받은 것까지, 객체마다 갖는 필드. 차례는 늘 같다.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = NotTrimmed), UnconditionalSuppressMessage("Trimming", "IL2075", Justification = NotTrimmed)]
    internal static FieldInfo[] FieldsOf(Type type) => fields.GetOrAdd(type, static type =>
    {
        List<FieldInfo> all = [];
        for (var at = type; at is not null && at != typeof(object) && at != typeof(ValueType); at = at.BaseType)
            all.AddRange(at.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).OrderBy(static f => f.MetadataToken));
        return [.. all];
    });
}

/// <summary>메서드를 한 번 부른 것의 답을 셈한다. 받은 것을 먼저 다 읽고, 그 해시에서 답을 고른다. 사용자의 게으른 열거는 부르지 않는다.</summary>
[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = WrongAnswers.NotTrimmed), UnconditionalSuppressMessage("Trimming", "IL2055", Justification = WrongAnswers.NotTrimmed)]
[UnconditionalSuppressMessage("Trimming", "IL2060", Justification = WrongAnswers.NotTrimmed), UnconditionalSuppressMessage("Trimming", "IL2067", Justification = WrongAnswers.NotTrimmed)]
[UnconditionalSuppressMessage("Trimming", "IL2070", Justification = WrongAnswers.NotTrimmed), UnconditionalSuppressMessage("Trimming", "IL2072", Justification = WrongAnswers.NotTrimmed)]
[UnconditionalSuppressMessage("Trimming", "IL2075", Justification = WrongAnswers.NotTrimmed), UnconditionalSuppressMessage("AOT", "IL3050", Justification = WrongAnswers.NotTrimmed)]
internal sealed class WrongAnswer
{
    const string Letters = "aZ09-_., bQé\t";

    /// <summary>읽는 깊이, 읽는 값의 수, 만드는 값의 수의 한도. 서로를 가리키는 물건에서 끝나게 한다. 값은 가설이다.</summary>
    const int MaxDepth = 8, MaxRead = 200_000, MaxMade = 2_000;

    /// <summary>객체 안에 만들어 넣는 것의 깊이. 더 깊으면 목록은 비고 객체는 기본값이다.</summary>
    const int MaxNested = 3;

    readonly ulong seed;
    readonly Dictionary<Type, List<object>> seen = [];
    readonly List<Type> kinds = [];
    readonly List<decimal> numbers = [];
    readonly List<long> days = [];
    readonly HashSet<object> above = [with(ReferenceEqualityComparer.Instance)];
    int read, made;

    public WrongAnswer(object?[] received, int place)
    {
        var hash = Mix(Mix(14695981039346656037, (ulong)WrongAnswers.Case), (ulong)place);
        foreach (var one in received) hash = Mix(hash, HashOf(one, 0, keeps: true));
        seed = Finish(hash);
    }

    // ---- 해시 ----

    static ulong Mix(ulong hash, ulong value)
    {
        hash = (hash ^ value) * 1099511628211;
        return hash ^ (hash >> 29);
    }

    static ulong Finish(ulong hash)
    {
        hash = (hash ^ (hash >> 30)) * 0xBF58476D1CE4E5B9;
        hash = (hash ^ (hash >> 27)) * 0x94D049BB133111EB;
        return hash ^ (hash >> 31);
    }

    /// <summary>한 해시에서 서로 다른 여러 해시를.</summary>
    static ulong At(ulong hash, int at) => Finish(Mix(hash, (ulong)at + 1));

    // ---- 읽기 ----

    /// <summary>값의 내용의 해시. <paramref name="keeps"/>면 답을 고를 때 쓸 값도 모은다.</summary>
    ulong HashOf(object? value, int depth, bool keeps)
    {
        const ulong Unknown = 3;
        if (value is null) return 1;
        if (depth > MaxDepth || ++read > MaxRead) return Unknown;
        var type = value.GetType();
        if (value is Delegate or MemberInfo or Task or Assembly or Pointer) return Unknown;
        if (NumberIn(value) is { } number)
        {
            if (keeps) Keep(value, type, number);
            return HashOf(number);
        }

        if (SimpleIn(value) is { } simple)
        {
            if (keeps) Keep(value, type, null);
            return simple;
        }

        if (!type.IsValueType && !above.Add(value)) return Unknown;
        try
        {
            if (IsMany(value, type)) return HashOfMany((IEnumerable)value, type, depth, keeps);
            // 다른 패키지와 .NET의 클래스는 읽을 때마다 담아 두는 값이 바뀔 수 있다. 내용이 같은 둘이 다르게 보이는 것보다 모르는 편이 낫다.
            var isProduct = WrongAnswers.IsProduct(type);
            var isRead = type.IsValueType || isProduct || IsPair(type) || type.Name.StartsWith('<');
            if (keeps) Keep(value, type, null);
            if (!isRead) return Unknown;
            var hash = 5ul;
            foreach (var field in WrongAnswers.FieldsOf(type))
                // 제품의 물건이 물려받은 .NET의 필드도 같다: List의 빈 자리와 판의 번호는 내용이 아니다.
                if (!field.FieldType.IsPointer && !WrongAnswers.IsWritten(field) && (!isProduct || WrongAnswers.IsProduct(field.DeclaringType!) || IsWrapper(field.DeclaringType!))) hash = Mix(hash, HashOf(field.GetValue(value), depth + 1, keeps));
            return Finish(hash);
        }
        finally
        {
            if (!type.IsValueType) above.Remove(value);
        }
    }

    ulong HashOfMany(IEnumerable many, Type type, int depth, bool keeps)
    {
        List<object?> items = [];
        try
        {
            foreach (var one in many)
            {
                if (read + items.Count > MaxRead) break;
                items.Add(one);
            }
        }
        catch (Exception error) when (error is InvalidOperationException or NullReferenceException)
        {
            // 만들어지지 않은 ImmutableArray와 ArraySegment
        }

        var hash = 7ul;
        if (ShapeOf(type) is { } shape) hash = Mix(hash, shape);
        if (!IsUnordered(type))
        {
            foreach (var one in items) hash = Mix(hash, HashOf(one, depth + 1, keeps));
            if (keeps) Keep(many, type, null);
            return Finish(Mix(hash, (ulong)items.Count));
        }

        // 넣은 차례는 내용이 아니다. 해시의 차례로 줄 세운 뒤에 값을 모은다: 모은 차례도 답을 정한다.
        (ulong Hash, object? One)[] ordered = [.. items.Select(one => (HashOf(one, depth + 1, keeps: false), one)).OrderBy(static one => one.Item1)];
        foreach (var (each, one) in ordered)
        {
            hash = Mix(hash, each);
            if (keeps) HashOf(one, depth + 1, keeps: true);
        }

        if (keeps) Keep(many, type, null);
        return Finish(Mix(hash, 11));

        // 다차원 배열은 차원의 길이도 내용이다.
        ulong? ShapeOf(Type type) => type.IsArray && type.GetArrayRank() > 1 ? Enumerable.Range(0, type.GetArrayRank()).Aggregate(13ul, (all, at) => Mix(all, (ulong)((Array)many).GetLength(at))) : null;
    }

    /// <summary>같은 크기의 수는 형식과 자릿수가 달라도 같은 해시다.</summary>
    static ulong HashOf(decimal number)
    {
        Span<int> bits = stackalloc int[4];
        decimal.GetBits(number / 1.0000000000000000000000000000m, bits);
        return Finish(Mix(Mix(Mix(Mix(17, (uint)bits[0]), (uint)bits[1]), (uint)bits[2]), number == 0 ? 0 : (uint)bits[3]));
    }

    /// <summary>decimal로 옮길 수 있는 수.</summary>
    static decimal? NumberIn(object value) => value switch
    {
        Enum => null,
        sbyte or byte or short or ushort or int or uint or long or ulong => Convert.ToDecimal(value, CultureInfo.InvariantCulture),
        decimal number => number,
        double number when Math.Abs(number) < 1e15 && IsExact(number) => (decimal)number,
        float number when Math.Abs(number) < 1e15f && IsExact(number) => (decimal)(double)number,
        _ => null,
    };

    /// <summary>옮겨도 같은 수인가. 아니면 다른 두 수가 같은 것으로 보인다.</summary>
    static bool IsExact(double number) => (double)(decimal)number == number;

    /// <summary>제 내용이 하나뿐인 형식의 해시. 같다고 하는 규칙이 그 형식의 Equals와 같다.</summary>
    ulong? SimpleIn(object value) => value switch
    {
        string text => HashOf(text),
        bool one => one ? 19ul : 23ul,
        char one => Mix(29, one),
        Enum one => Mix(31, HashOf(Convert.ToDecimal(one, CultureInfo.InvariantCulture))),
        double number => Mix(37, number == 0 ? 0 : (ulong)BitConverter.DoubleToInt64Bits(number)),
        float number => Mix(37, number == 0 ? 0 : (ulong)BitConverter.DoubleToInt64Bits(number)),
        DateTime day => Mix(41, (ulong)day.Ticks),
        DateTimeOffset day => Mix(43, (ulong)day.UtcTicks),
        DateOnly day => Mix(47, (ulong)day.DayNumber),
        StringBuilder text => HashOf(text.ToString()),
        Uri address => HashOf(address.OriginalString),
        Version version => HashOf(version.ToString()),
        _ => null,
    };

    static ulong HashOf(string text)
    {
        var hash = 53ul;
        foreach (var one in text) hash = Mix(hash, one);
        return Finish(Mix(hash, (ulong)text.Length));
    }

    void Keep(object value, Type type, decimal? number)
    {
        if (!seen.TryGetValue(type, out var same))
        {
            seen[type] = same = [];
            kinds.Add(type);
        }

        if (same.Count < 64) same.Add(value);
        if (number is { } one && numbers.Count < 4096 && Math.Abs(one) < 1e15m) numbers.Add(one);
        if (value is DateTime day) days.Add(day.Ticks);
        else if (value is DateTimeOffset moment) days.Add(moment.UtcTicks);
        else if (value is DateOnly date) days.Add(date.ToDateTime(default).Ticks);
    }

    /// <summary>받은 목록을 감싸기만 하는 기반 형식. 필드가 그 목록 하나다.</summary>
    static bool IsWrapper(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() is var open && (open == typeof(System.Collections.ObjectModel.Collection<>) || open == typeof(System.Collections.ObjectModel.ReadOnlyCollection<>));

    static bool IsFramework(Type type) => type.Assembly == typeof(object).Assembly || type.Assembly.GetName().Name is { } name && (name.StartsWith("System.", StringComparison.Ordinal) || name == "netstandard");

    /// <summary>이미 다 담고 있는 모음인가. 하나씩 내는 열거는 사용자의 코드를 부르거나 한 번만 읽을 수 있으므로 읽지 않는다.</summary>
    static bool IsMany(object value, Type type) => value is IEnumerable && (type.IsArray || type.Name.StartsWith("<>z", StringComparison.Ordinal)
        || (IsFramework(type) && type.Namespace is { } space && space.StartsWith("System.Collections", StringComparison.Ordinal) && (value is ICollection || Has(type, typeof(IReadOnlyCollection<>)) || Has(type, typeof(ICollection<>)))));

    static bool Has(Type type, Type open) => type.GetInterfaces().Any(one => one.IsGenericType && one.GetGenericTypeDefinition() == open);

    static bool IsUnordered(Type type)
    {
        // 사전의 Keys와 Values는 그 사전 안의 형식이다.
        var outer = type.DeclaringType ?? type;
        return outer == typeof(Hashtable) || Has(outer, typeof(ISet<>)) || Has(outer, typeof(IReadOnlySet<>)) || Has(outer, typeof(IDictionary<,>)) || Has(outer, typeof(IReadOnlyDictionary<,>))
            || (outer.IsGenericType && outer.GetGenericTypeDefinition() == typeof(ConcurrentBag<>));
    }

    // ---- 만들기 ----

    public object? Answer(Type type, int part) => Make(type, At(seed, part), 0);

    object? Make(Type type, ulong hash, int depth)
    {
        if (++made > MaxMade) return null;
        if (Nullable.GetUnderlyingType(type) is { } inner) return Make(inner, hash, depth);
        if (type.IsEnum)
        {
            var values = Enum.GetValuesAsUnderlyingType(type);
            return values.Length == 0 ? null : Enum.ToObject(type, values.GetValue((int)(hash % (ulong)values.Length))!);
        }

        if (Simple(type, hash) is { } simple) return simple;
        if (type.IsPointer || type.IsByRefLike || typeof(Delegate).IsAssignableFrom(type)) return Received(type, hash);
        if (type == typeof(object)) return Received(type, hash) ?? Make(typeof(int), hash, depth);
        if (type.IsArray && type.GetArrayRank() > 1) return Table(type, hash, depth);
        if (ItemOf(type) is { } item) return Items.Of(item).Build(type, Some(item, hash, depth));
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IAsyncEnumerable<>)) return Items.Of(type.GenericTypeArguments[0]).Stream(Some(type.GenericTypeArguments[0], hash, depth));
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerator<>)) return Items.Of(type.GenericTypeArguments[0]).Steps(Some(type.GenericTypeArguments[0], hash, depth));
        if (WrongAnswers.IsProduct(type))
        {
            if (!type.IsAbstract) return Filled(type, hash, depth);
            Type[] able = [.. type.Assembly.GetTypes().Where(one => !one.IsAbstract && !one.ContainsGenericParameters && !one.Name.StartsWith('<') && type.IsAssignableFrom(one)).OrderBy(static one => one.MetadataToken)];
            return able.Length == 0 ? Received(type, hash) : Filled(able[hash % (ulong)able.Length], hash, depth);
        }

        // 튜플과 짝은 아무 값이나 담는다.
        return IsPair(type) ? Filled(type, hash, depth) : Received(type, hash);
    }

    static bool IsPair(Type type) => type.IsGenericType && type.Namespace is "System" or "System.Collections.Generic"
        && (type.Name.StartsWith("ValueTuple`", StringComparison.Ordinal) || type.Name.StartsWith("Tuple`", StringComparison.Ordinal) || type.Name == "KeyValuePair`2");

    /// <summary>수, 글자, 날짜처럼 규칙이 단순한 것.</summary>
    object? Simple(Type type, ulong hash)
    {
        switch (Type.GetTypeCode(type))
        {
            case TypeCode.Boolean: return (hash >> 23 & 1) == 1;
            case TypeCode.Char: return Letter(hash);
            case TypeCode.SByte: return (sbyte)Whole(hash, sbyte.MinValue, sbyte.MaxValue);
            case TypeCode.Byte: return (byte)Whole(hash, 0, byte.MaxValue);
            case TypeCode.Int16: return (short)Whole(hash, short.MinValue, short.MaxValue);
            case TypeCode.UInt16: return (ushort)Whole(hash, 0, ushort.MaxValue);
            case TypeCode.Int32: return (int)Whole(hash, int.MinValue, int.MaxValue);
            case TypeCode.UInt32: return (uint)Whole(hash, 0, uint.MaxValue);
            case TypeCode.Int64: return (long)Whole(hash, long.MinValue, long.MaxValue);
            case TypeCode.UInt64: return (ulong)Whole(hash, 0, ulong.MaxValue);
            case TypeCode.Single: return (float)Number(hash);
            case TypeCode.Double: return (double)Number(hash);
            case TypeCode.Decimal: return Number(hash);
            case TypeCode.String: return Text(hash);
            case TypeCode.DateTime: return new DateTime(Day(hash));
        }

        if (type == typeof(nint)) return (nint)(int)Whole(hash, int.MinValue, int.MaxValue);
        if (type == typeof(nuint)) return (nuint)(uint)Whole(hash, 0, int.MaxValue);
        if (type == typeof(Half)) return (Half)(double)Whole(hash, -60_000, 60_000);
        if (type == typeof(BigInteger)) return new BigInteger(Whole(hash, long.MinValue, long.MaxValue));
        if (type == typeof(Int128)) return (Int128)Whole(hash, long.MinValue, long.MaxValue);
        if (type == typeof(UInt128)) return (UInt128)Whole(hash, 0, long.MaxValue);
        if (type == typeof(DateOnly)) return DateOnly.FromDateTime(new DateTime(Day(hash)));
        if (type == typeof(TimeOnly)) return new TimeOnly((long)(hash % TimeSpan.TicksPerDay));
        if (type == typeof(DateTimeOffset)) return new DateTimeOffset(Day(hash), TimeSpan.Zero);
        if (type == typeof(TimeSpan)) return TimeSpan.FromSeconds((double)Whole(hash, -1_000_000_000, 1_000_000_000));
        if (type == typeof(Guid)) return new Guid((int)hash, (short)(hash >> 32), (short)(hash >> 48), 1, 2, 3, 4, 5, 6, 7, 8);
        return type == typeof(StringBuilder) ? new StringBuilder(Text(hash)) : null;
    }

    static char Letter(ulong hash) => Letters[(int)(hash % (ulong)Letters.Length)];

    /// <summary>
    /// 받은 수에서 넷 가운데 하나: 모두 더한 것보다 크다, 그 반대보다 작다, 하나에서 조금 벗어난다, 받은 것과 상관없는 수. 크기를 고르게 섞기만 하면 "할인한 값은 원래 값보다 크지 않다"가 늦게야 거부된다(#368의 실험).
    /// 아주 크게는 하지 않는다: 답을 제곱하거나 더하는 property가 넘침 때문에 떨어지면 답을 본 것이 아니다.
    /// </summary>
    decimal Number(ulong hash)
    {
        var part = (hash >> 5 & 7) / 8m;
        decimal step = 1 + (hash >> 11) % 3, free = (hash >> 14) % (1ul << (int)(1 + (hash >> 50) % 15));
        var isLess = (hash >> 44 & 1) == 1;
        if (numbers.Count == 0) return (isLess ? -free : free) + part;
        var all = numbers.Sum(Math.Abs);
        // 한도가 받은 값보다 훨씬 클 수도 있다("기다리는 시간은 1분을 넘지 않는다").
        var far = all * (1 << (int)(hash >> 40 & 7) % 7);
        if (far > short.MaxValue) far = all;
        return (hash >> 60 & 3) switch
        {
            0 => far + step + part,
            1 => -far - step - part,
            2 => numbers[(int)((hash >> 17) % (ulong)numbers.Count)] + (isLess ? -step - part : step + part),
            _ => (isLess ? -free : free) + part,
        };
    }

    /// <summary>그 형식이 담을 수 있는 정수.</summary>
    decimal Whole(ulong hash, decimal low, decimal high)
    {
        var number = decimal.Truncate(Number(hash));
        if (number < low) number = low == 0 ? -number : low + -number % 100;
        return number > high ? number % (high + 1) : number;
    }

    /// <summary>받은 날의 바깥이나 곁. 받은 날이 없으면 가까운 때의 어느 날이다.</summary>
    long Day(ulong hash)
    {
        var minutes = (long)(hash >> 20 & 1023) * TimeSpan.TicksPerMinute;
        var free = new DateTime(2000, 1, 1).AddDays(hash % 20_000).Ticks + minutes;
        if (days.Count == 0) return free;
        var step = (long)(1 + (hash >> 8) % 6) * TimeSpan.TicksPerDay + minutes;
        var day = (hash >> 60 & 3) switch
        {
            0 => days.Max() + step,
            1 => days.Min() - step,
            2 => days[(int)((hash >> 17) % (ulong)days.Count)] + ((hash >> 44 & 1) == 1 ? -step : step),
            _ => free,
        };
        return day >= DateTime.MinValue.Ticks && day <= DateTime.MaxValue.Ticks ? day : free;
    }

    string Text(ulong hash)
    {
        var free = string.Create((int)(hash % 13), hash, static (text, hash) => { for (var at = 0; at < text.Length; at++) text[at] = Letter(At(hash, at)); });
        return Received(typeof(string), hash) is not string said ? free : (hash >> 60 & 7) switch
        {
            0 => free + said,
            1 => said + free,
            2 => " " + said + "\t",
            3 => said + said,
            4 => said.Length > 0 ? said[1..] : "a",
            5 => Letter(hash >> 20) + said,
            _ => free,
        };
    }

    /// <summary>받은 값 가운데 그 형식의 것.</summary>
    object? Received(Type type, ulong hash)
    {
        if (seen.TryGetValue(type, out var same)) return same[(int)(hash % (ulong)same.Count)];
        var near = Assignable(type);
        return near.Count == 0 ? null : near[(int)(hash % (ulong)near.Count)];
    }

    List<object> Assignable(Type type) => [.. kinds.Where(type.IsAssignableFrom).SelectMany(kind => seen[kind])];

    /// <summary>
    /// 생성자를 부르지 않고 필드를 채운 물건. 값의 셋 가운데 하나쯤은 받은 것이다: 통화의 이름처럼 정해진 것만 담는 필드가 있다. 만들 줄 모르는 필드는 받은 같은 형식의 물건에서 가져온다.
    /// </summary>
    object Filled(Type type, ulong hash, int depth)
    {
        var filled = RuntimeHelpers.GetUninitializedObject(type);
        // 반쯤 만든 물건의 종료자는 돌리지 않는다.
        GC.SuppressFinalize(filled);
        var like = Received(type, hash);
        foreach (var (at, field) in WrongAnswers.FieldsOf(type).Index())
        {
            var each = At(hash, at + 64);
            var value = each % 3 == 0 && seen.TryGetValue(field.FieldType, out var same) ? same[(int)((each >> 8) % (ulong)same.Count)] : null;
            value ??= Make(field.FieldType, each, depth + 1) ?? (like is null ? null : field.GetValue(like));
            if (value is not null) field.SetValue(filled, value);
        }

        return filled;
    }

    /// <summary>받은 원소를 섞고, 몇은 새로 만들고, 수도 조금 다르게 한 것.</summary>
    List<object?> Some(Type item, ulong hash, int depth)
    {
        if (depth > MaxNested) return [];
        var pool = depth > 1 ? [] : Assignable(item);
        var near = Math.Min(pool.Count, 24);
        var count = depth > 1 ? (int)(hash % 4) : (hash >> 5 & 3) switch { 0 => near / 2, 1 => near, 2 => near + 1, _ => near + 2 };
        List<object?> some = [];
        for (var at = 0; at < count; at++)
        {
            var each = At(hash, at);
            if ((pool.Count > 0 && each % 3 != 0 ? pool[(int)((each >> 8) % (ulong)pool.Count)] : Make(item, each, depth + 1)) is { } one) some.Add(one);
        }

        return some;
    }

    /// <summary>다차원 배열은 받은 것과 같은 모양으로만 만든다.</summary>
    object? Table(Type type, ulong hash, int depth)
    {
        if (Received(type, hash) is not Array shape) return null;
        var table = (Array)shape.Clone();
        Refill(table, hash, depth);
        return table;
    }

    void Refill(Array table, ulong hash, int depth)
    {
        var item = table.GetType().GetElementType()!;
        var place = new int[table.Rank];
        for (var at = 0; at < table.Length; at++)
        {
            for (var (rank, left) = (table.Rank - 1, at); rank >= 0; left /= table.GetLength(rank--)) place[rank] = left % table.GetLength(rank) + table.GetLowerBound(rank);
            if (Make(item, At(hash, at), depth + 1) is { } one) table.SetValue(one, place);
        }
    }

    /// <summary>.NET의 모음이면 그 원소의 형식.</summary>
    static Type? ItemOf(Type type)
    {
        if (type.IsArray) return type.GetElementType();
        if (!IsFramework(type) || type.Namespace?.StartsWith("System.Collections", StringComparison.Ordinal) != true) return null;
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>)) return type.GenericTypeArguments[0];
        Type[] items = [.. type.GetInterfaces().Where(static one => one.IsGenericType && one.GetGenericTypeDefinition() == typeof(IEnumerable<>)).Select(static one => one.GenericTypeArguments[0])];
        return items.Length > 0 ? items[0] : typeof(IEnumerable).IsAssignableFrom(type) && !type.IsGenericType ? typeof(object) : null;
    }

    // ---- 바꾸기 ----

    /// <summary>받은 것 하나를 바꾼다: 모음의 내용, 글, 제품의 물건의 필드. 다른 것은 건드리지 않는다.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A target that cannot be changed stays as it is.")]
    public void Change(object? target, int part)
    {
        try
        {
            Change(target, At(seed, part + 4096), 0);
        }
        catch (Exception)
        {
            // 바꿀 수 없는 것은 그대로 둔다.
        }
    }

    bool Change(object? target, ulong hash, int depth)
    {
        if (target is null or string || depth > 2) return false;
        var type = target.GetType();
        switch (target)
        {
            case StringBuilder text:
                text.Clear().Append(Text(hash));
                return true;
            case Array { Rank: > 1 } table:
                Refill(table, hash, 0);
                return true;
        }

        if (IsMany(target, type) && ItemOf(type) is { } item) return Items.Of(item).Refill(target, Some(item, hash, 0));
        if (!WrongAnswers.IsProduct(type) || type.Name.StartsWith('<')) return false;
        ChangeFields(target, null, depth, hash);
        return true;
    }

    /// <summary>물건의 필드를 바꾼다. <paramref name="rows"/>가 있으면 그 필드만이다. 담고 있는 모음은 그 내용을 바꾼다.</summary>
    public void ChangeFields(object target, int[]? rows, int depth, ulong? from = null)
    {
        var hash = from ?? At(seed, 8192);
        foreach (var (at, field) in WrongAnswers.FieldsOf(target.GetType()).Index())
        {
            if (rows is not null && !(rows.Contains(field.MetadataToken & 0xFFFFFF) && WrongAnswers.IsWritten(field))) continue;
            var each = At(hash, at);
            if (rows is null && field.GetValue(target) is { } held && IsMany(held, held.GetType()) && Change(held, each, depth + 1)) continue;
            if (!field.IsInitOnly && Make(field.FieldType, each, 1) is { } value) field.SetValue(target, value);
        }
    }

    // ---- 모음 ----

    /// <summary>원소의 형식 하나의 모음을 다루는 법.</summary>
    abstract class Items
    {
        static readonly ConcurrentDictionary<Type, Items> all = [];

        public static Items Of(Type item) => all.GetOrAdd(item, static item => (Items)Activator.CreateInstance(typeof(ItemsOf<>).MakeGenericType(item))!);

        /// <summary>그 형식의 모음. 만들 줄 모르면 null이다.</summary>
        public abstract object? Build(Type type, List<object?> items);

        public abstract object Stream(List<object?> items);

        public abstract object Steps(List<object?> items);

        /// <summary>모음의 내용을 바꾼다. 배열처럼 수를 바꿀 수 없는 것은 자리마다 채운다. 바꿀 수 없으면 거짓이다.</summary>
        public abstract bool Refill(object target, List<object?> items);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2090", Justification = WrongAnswers.NotTrimmed)]
    sealed class ItemsOf<T> : Items
    {
        static List<T> Typed(List<object?> items) => [.. items.OfType<T>()];

        public override object Stream(List<object?> items) => Typed(items).ToAsyncEnumerable();

        public override object Steps(List<object?> items) => ((IEnumerable<T>)Typed(items)).GetEnumerator();

        public override object? Build(Type type, List<object?> items)
        {
            var list = Typed(items);
            if (type.IsArray) return list.ToArray();
            if (type.IsAssignableFrom(typeof(List<T>))) return list;
            if (type.Namespace == "System.Collections.Immutable") return Immutable(type, list);
            // 집합과 사전의 인터페이스
            Type? made = !type.IsInterface ? type
                : typeof(T).IsGenericType && typeof(T).GetGenericTypeDefinition() == typeof(KeyValuePair<,>) && typeof(Dictionary<,>).MakeGenericType(typeof(T).GenericTypeArguments) is var map && type.IsAssignableFrom(map) ? map
                : type.IsAssignableFrom(typeof(HashSet<T>)) ? typeof(HashSet<T>)
                : type.IsAssignableFrom(typeof(Dictionary<object, object>)) ? typeof(Dictionary<object, object>) : null;
            if (made is null || made.IsAbstract) return null;
            if (typeof(ICollection<T>).IsAssignableFrom(made) && made.GetConstructor(Type.EmptyTypes) is { } empty)
            {
                var filled = (ICollection<T>)empty.Invoke(null);
                Fill(filled, list);
                return filled;
            }

            return made.GetConstructor([typeof(IEnumerable<T>)]) is { } from ? from.Invoke([list]) : made.GetConstructor([typeof(IList<T>)]) is { } over ? over.Invoke([list])
                : made.GetConstructor([typeof(ICollection)]) is { } copy ? copy.Invoke([list]) : null;
        }

        /// <summary>같은 이름의 정적 클래스의 CreateRange.</summary>
        static object? Immutable(Type type, List<T> list)
        {
            var name = type.Name.Split('`')[0];
            if (type.IsInterface) name = name switch { "IImmutableList" => "ImmutableList", "IImmutableSet" => "ImmutableHashSet", "IImmutableDictionary" => "ImmutableDictionary", "IImmutableQueue" => "ImmutableQueue", "IImmutableStack" => "ImmutableStack", _ => name };
            var maker = type.Assembly.GetType($"{type.Namespace}.{name}") ?? typeof(System.Collections.Immutable.ImmutableArray).Assembly.GetType($"{type.Namespace}.{name}");
            var create = maker?.GetMethods().FirstOrDefault(method => method.Name == "CreateRange" && method.GetGenericArguments().Length == type.GenericTypeArguments.Length && method.GetParameters() is [{ ParameterType: { IsGenericType: true } taken }] && taken.GetGenericTypeDefinition() == typeof(IEnumerable<>));
            // 사전은 같은 열쇠를 두 번 받지 않는다.
            var unique = create?.GetGenericArguments().Length == 2 ? list.DistinctBy(static pair => typeof(T).GetProperty("Key")!.GetValue(pair)) : list;
            return create?.MakeGenericMethod(type.GenericTypeArguments).Invoke(null, [unique]);
        }

        static void Fill(ICollection<T> target, List<T> items)
        {
            foreach (var one in items)
            {
                try
                {
                    target.Add(one);
                }
                catch (ArgumentException)
                {
                    // 사전에 이미 있는 열쇠이거나 null인 열쇠다.
                }
            }
        }

        public override bool Refill(object target, List<object?> items)
        {
            var list = Typed(items);
            switch (target)
            {
                case T[] array:
                    for (var at = 0; at < array.Length && list.Count > 0; at++) array[at] = list[at % list.Count];
                    return true;
                case ICollection<T> { IsReadOnly: false } many:
                    many.Clear();
                    Fill(many, list);
                    return true;
                case Queue<T> queue:
                    queue.Clear();
                    list.ForEach(queue.Enqueue);
                    return true;
                case Stack<T> stack:
                    stack.Clear();
                    list.ForEach(stack.Push);
                    return true;
                case ConcurrentQueue<T> queue:
                    queue.Clear();
                    list.ForEach(queue.Enqueue);
                    return true;
                case ConcurrentStack<T> stack:
                    stack.Clear();
                    list.ForEach(stack.Push);
                    return true;
                default:
                    return false;
            }
        }
    }
}
