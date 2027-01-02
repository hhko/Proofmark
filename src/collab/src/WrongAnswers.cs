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
/// 받은 값에서 셈한 엉뚱한 답(#368, Q686). 엉뚱하게 고친 제품(<see cref="EngineStubs.Scrambled"/>)의 본문이 부르므로 공개 형식이다. 사용자가 부르는 것이 아니다.
/// <para>한 사례에서는 같은 메서드가 같은 내용을 받으면 늘 같은 답을 낸다. 그러지 않으면 두 번 불러 견주기만 하는 약한 property가 틀린 코드를 거부한 것이 된다.</para>
/// <para>누구나 만들 수 있는 .NET의 값만 만든다. 제품의 형식은 만들지도 안을 바꾸지도 않는다: 어느 본문도 낼 수 없는 값을 보고 떨어진 것은 거부가 아니다. 만들 수 없으면 default stub의 빈 답이다.</para>
/// </summary>
public static class WrongAnswers
{
    internal const string NotTrimmed = "The CLI is a dotnet tool: it is neither trimmed nor compiled ahead of time.";

    /// <summary>지금 도는 사례. 사례마다 다른 틀린 코드다: 하나로 고정하면 넣을 값이 몇 가지뿐인 맞는 property가 우연히 통과한다.</summary>
    internal static int Case { get; set; }

    /// <summary>받은 모음을 열거하는 동안인가. 그것이 부른 다른 스레드에서도 그렇다.</summary>
    static readonly AsyncLocal<bool> reading = new();

    /// <summary>
    /// 이것이 참이면 제품의 메서드는 원래 본문을 돈다. 받은 모음의 GetEnumerator도 제품의 것일 수 있는데, 그것까지 엉뚱하면 다시 내용을 읽으려 해 끝나지 않는다.
    /// 원래 본문이 읽는 중에 남기는 것(읽은 횟수 등)은 그대로 남는다.
    /// </summary>
    public static bool IsReading => reading.Value;

    /// <summary>열거한 것을 모은다. <paramref name="most"/>보다 많으면 던진다.</summary>
    internal static List<object?> ListOf(IEnumerable many, int most)
    {
        var before = reading.Value;
        reading.Value = true;
        try
        {
            List<object?> items = [];
            foreach (var one in many)
            {
                if (items.Count > most) throw new NotSupportedException();
                items.Add(one);
            }

            return items;
        }
        finally
        {
            reading.Value = before;
        }
    }

    /// <summary>본문의 맨 앞에서 받은 것을 읽는다. 물건이 있는 메서드면 그 물건이 첫째다. 돌려준 것을 아래의 둘에 넘긴다.</summary>
    public static object?[] Read(object?[] received, int place)
    {
        var answer = new WrongAnswer(received, place);
        UnmadeAnswers.Begin(answer);
        return [answer];
    }

    /// <summary>엉뚱한 답 하나. 만들 수 없으면 <paramref name="blank"/>다.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failure to make a wrong answer must not look like an exception of the product.")]
    public static T Of<T>(T blank, object?[] read, int part)
    {
        var answer = (WrongAnswer)read[0]!;
        object? made = null;
        try
        {
            made = answer.Answer(typeof(T), part);
        }
        catch (Exception)
        {
            // 빈 답을 준다.
        }

        UnmadeAnswers.Settle(answer, made is T);
        return made is T wrong ? wrong : blank;
    }

    /// <summary>답이 없는 메서드: 받은 배열과 목록의 내용을 바꾼다.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A list that cannot be changed stays as it is.")]
    public static void Change(object?[] read)
    {
        try
        {
            ((WrongAnswer)read[0]!).Change();
        }
        catch (Exception)
        {
            // 바꿀 수 없는 것은 그대로 둔다.
        }
    }
}

/// <summary>메서드를 한 번 부른 것의 답을 셈한다. 받은 것을 먼저 다 읽고, 그 해시에서 답을 고른다.</summary>
[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = WrongAnswers.NotTrimmed), UnconditionalSuppressMessage("Trimming", "IL2055", Justification = WrongAnswers.NotTrimmed)]
[UnconditionalSuppressMessage("Trimming", "IL2060", Justification = WrongAnswers.NotTrimmed), UnconditionalSuppressMessage("Trimming", "IL2067", Justification = WrongAnswers.NotTrimmed)]
[UnconditionalSuppressMessage("Trimming", "IL2070", Justification = WrongAnswers.NotTrimmed), UnconditionalSuppressMessage("Trimming", "IL2072", Justification = WrongAnswers.NotTrimmed)]
[UnconditionalSuppressMessage("Trimming", "IL2075", Justification = WrongAnswers.NotTrimmed), UnconditionalSuppressMessage("AOT", "IL3050", Justification = WrongAnswers.NotTrimmed)]
internal sealed class WrongAnswer
{
    const string Letters = "aZ09-_., bQé\t";

    /// <summary>읽는 깊이, 읽는 값의 수의 한도. 넘으면 빈 답이다. 값은 가설이다.</summary>
    const int MaxDepth = 8, MaxRead = 10_000;

    /// <summary>물건 하나의 해시의 처음.</summary>
    const ulong Start = 5;

    /// <summary>모음 안의 모음의 깊이. 더 깊으면 비어 있다.</summary>
    const int MaxNested = 3;

    static readonly ConcurrentDictionary<Type, FieldInfo[]> contents = [];

    readonly object?[] received;
    readonly ulong seed;

    /// <summary>받은 것 안의 모음이 아닌 값을 읽은 차례로.</summary>
    readonly List<object> seen = [];
    readonly List<decimal> numbers = [];
    readonly List<long> days = [];

    /// <summary>이미 읽은 열거. 한 번밖에 읽을 수 없는 것이 있다.</summary>
    readonly Dictionary<object, List<object?>> listed = [with(ReferenceEqualityComparer.Instance)];
    readonly HashSet<object> above = [with(ReferenceEqualityComparer.Instance)];
    readonly bool isRead;
    int read;

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Reading may run a sequence of the user, and its exception is not one of the product.")]
    public WrongAnswer(object?[] received, int place)
    {
        this.received = received;
        var hash = Mix(Mix(14695981039346656037, (ulong)WrongAnswers.Case), (ulong)place);
        try
        {
            foreach (var one in received) hash = Mix(hash, HashOf(one, 0, seen));
        }
        catch (Exception)
        {
            return;
        }

        (seed, isRead) = (Finish(hash), true);
        foreach (var one in seen)
        {
            if (NumberIn(one) is { } number && Math.Abs(number) < 1e15m) numbers.Add(number);
            else if (one is DateTime day) days.Add(day.Ticks);
            else if (one is DateTimeOffset moment) days.Add(moment.UtcTicks);
            else if (one is DateOnly date) days.Add(date.ToDateTime(default).Ticks);
        }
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

    /// <summary>값의 내용의 해시. 답을 고를 때 쓸 값을 <paramref name="into"/>에 모은다. 내용을 알 수 없으면 던진다.</summary>
    ulong HashOf(object? value, int depth, List<object> into)
    {
        if (++read > MaxRead || depth > MaxDepth) throw new NotSupportedException();
        if (value is null) return 1;
        // 기다림을 그만두라는 표는 답의 내용이 아니다.
        if (value is CancellationToken) return 2;
        if (value is string text) return Finish(Mix(Start, HashOf(text, into)));
        if ((NumberIn(value) is { } number ? HashOf(number) : SimpleIn(value)) is { } simple)
        {
            into.Add(value);
            return simple;
        }

        var type = value.GetType();
        // 저를 품은 물건
        if (!type.IsValueType && !above.Add(value)) return 3;
        var hash = Start;
        var items = ItemsIn(value, type);
        if (items is not null) hash = Mix(hash, value is IEnumerable<char> or Memory<char> or ReadOnlyMemory<char> ? HashOf(TextOf(items, IsUnordered(type)), into) : HashOf(items, IsUnordered(type), depth, into));
        else into.Add(value);
        // 모음도 제품의 형식이면 제 속성이 있다.
        if (items is null || !IsFramework(type)) foreach (var field in ContentOf(type)) hash = Mix(hash, HashOf(field.GetValue(value), depth + 1, into));
        if (!type.IsValueType) above.Remove(value);
        return Finish(hash);
    }

    /// <summary>글도 글자의 모음이다. 어느 쪽으로 받든 같은 값이고, 너무 길면 둘 다 읽지 않는다.</summary>
    static ulong HashOf(string text, List<object> into)
    {
        if (text.Length > MaxRead) throw new NotSupportedException();
        into.Add(text);
        return HashOf(text);
    }

    static string TextOf(List<object?> letters, bool isUnordered) => string.Concat(isUnordered ? letters.Cast<char>().Order() : letters.Cast<char>());

    ulong HashOf(List<object?> items, bool isUnordered, int depth, List<object> into)
    {
        var hash = Mix(7, (ulong)items.Count);
        if (!isUnordered)
        {
            foreach (var one in items) hash = Mix(hash, HashOf(one, depth + 1, into));
            return Finish(hash);
        }

        // 넣은 차례는 내용이 아니다. 모은 값의 차례도 답을 정하므로 해시의 차례로 줄 세운다.
        List<(ulong Hash, List<object> Inside)> all = [];
        foreach (var one in items)
        {
            List<object> inside = [];
            all.Add((HashOf(one, depth + 1, inside), inside));
        }

        foreach (var (each, inside) in all.OrderBy(static one => one.Hash))
        {
            hash = Mix(hash, each);
            into.AddRange(inside);
        }

        return Finish(hash);
    }

    /// <summary>모음, 열거, 조각이면 그 안에 보이는 것.</summary>
    List<object?>? ItemsIn(object value, Type type)
    {
        if (listed.TryGetValue(value, out var before)) return before;
        if (type.IsGenericType && type.GetGenericTypeDefinition() is var open && (open == typeof(Memory<>) || open == typeof(ReadOnlyMemory<>))) value = type.GetMethod("ToArray")!.Invoke(value, null)!;
        if (value is not IEnumerable many) return null;
        var items = WrongAnswers.ListOf(many, MaxRead);
        if (!type.IsValueType) listed.Add(value, items);
        return items;
    }

    /// <summary>
    /// 내용인 필드: 공개 필드와 공개 자동 속성의 것. 본문이 있는 getter는 사용자의 코드라 부르지 않고, 나머지 비공개 필드는 캐시인지 상태인지 알 수 없어 보지 않는다. 튜플과 익명 형식은 모두가 내용이다.
    /// 그 밖의 .NET 형식은 어느 필드가 내용인지 알 수 없다. 숫자로만 된 구조체는 빼고 던진다.
    /// </summary>
    static FieldInfo[] ContentOf(Type type) => contents.GetOrAdd(type, static type =>
    {
        const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        if (IsPair(type) || type.Name.StartsWith("<>f__AnonymousType", StringComparison.Ordinal)) return type.GetFields(Own);
        if (IsFramework(type)) return type.GetFields(Own) is var all && type.IsValueType && all.All(static f => f.FieldType.IsPrimitive) ? all : throw new NotSupportedException();
        if (typeof(Delegate).IsAssignableFrom(type) || typeof(IEnumerator).IsAssignableFrom(type) && !typeof(IEnumerable).IsAssignableFrom(type)) throw new NotSupportedException();
        List<FieldInfo> content = [];
        for (var at = type; at is not null && !IsFramework(at); at = at.BaseType)
            content.AddRange(at.GetFields(Own).Where(f => f.IsPublic || IsAutomatic(at, f.Name)).OrderBy(static f => f.MetadataToken));
        return [.. content];

        static bool IsAutomatic(Type type, string name) => name.EndsWith(">k__BackingField", StringComparison.Ordinal)
            && type.GetProperties(Own).Any(p => p.Name == name[1..name.IndexOf('>')] && p.GetMethod is { IsPublic: true } get && get.IsDefined(typeof(CompilerGeneratedAttribute)));
    });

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
    static ulong? SimpleIn(object value) => value switch
    {
        bool one => one ? 19ul : 23ul,
        char one => Mix(29, one),
        Enum one => Mix(31, HashOf(Convert.ToDecimal(one, CultureInfo.InvariantCulture))),
        double number => Mix(37, (ulong)BitConverter.DoubleToInt64Bits(number)),
        float number => Mix(37, (ulong)BitConverter.DoubleToInt64Bits(number)),
        BigInteger number => HashOf(number.ToString(CultureInfo.InvariantCulture)),
        DateTime day => Mix(41, (ulong)day.Ticks),
        DateTimeOffset day => Mix(43, (ulong)day.UtcTicks),
        DateOnly day => Mix(47, (ulong)day.DayNumber),
        StringBuilder text => HashOf(text.ToString()),
        Uri address => HashOf(address.OriginalString),
        Version version => HashOf(version.ToString()),
        CultureInfo culture => HashOf(culture.Name),
        _ => null,
    };

    static ulong HashOf(string text)
    {
        var hash = 53ul;
        foreach (var one in text) hash = Mix(hash, one);
        return Finish(Mix(hash, (ulong)text.Length));
    }

    static bool IsFramework(Type type) => type.Assembly == typeof(object).Assembly || type.Assembly.GetName().Name is { } name && (name.StartsWith("System.", StringComparison.Ordinal) || name == "netstandard");

    static bool IsPair(Type type) => type.IsGenericType && type.Namespace is "System" or "System.Collections.Generic"
        && (type.Name.StartsWith("ValueTuple`", StringComparison.Ordinal) || type.Name.StartsWith("Tuple`", StringComparison.Ordinal) || type.Name == "KeyValuePair`2");

    static bool IsUnordered(Type type)
    {
        // 사전의 Keys와 Values는 그 사전 안의 형식이다.
        var outer = type.DeclaringType ?? type;
        return outer == typeof(Hashtable) || outer.GetInterfaces().Append(outer).Any(static one => one.IsGenericType && one.GetGenericTypeDefinition() is var open
            && (open == typeof(ISet<>) || open == typeof(IReadOnlySet<>) || open == typeof(IDictionary<,>) || open == typeof(IReadOnlyDictionary<,>) || open == typeof(ConcurrentBag<>)));
    }

    // ---- 만들기 ----

    public object? Answer(Type type, int part) => isRead ? Make(type, At(seed, part), 0) : null;

    /// <summary>받은 것마다, 배열이면 자리의 값을, .NET의 목록이면 내용을 바꾼다.</summary>
    public void Change()
    {
        if (!isRead) return;
        foreach (var (at, target) in received.Index())
        {
            if (target?.GetType() is not { } type || !IsFramework(type) && !type.IsArray) continue;
            var item = type.IsSZArray ? type.GetElementType() : type.GetInterfaces().FirstOrDefault(static one => one.IsGenericType && one.GetGenericTypeDefinition() == typeof(IList<>))?.GenericTypeArguments[0];
            if (item is not null && Some(item, At(seed, at + 4096), 0) is { } items) Items.Of(item).Refill(target, items);
        }
    }

    /// <summary>그 형식의 값. 만들 수 없으면 null이다.</summary>
    object? Make(Type type, ulong hash, int depth)
    {
        if (Nullable.GetUnderlyingType(type) is { } inner) return Make(inner, hash, depth);
        if (type.IsEnum)
        {
            var values = Enum.GetValuesAsUnderlyingType(type);
            return values.Length == 0 ? null : Enum.ToObject(type, values.GetValue((int)(hash % (ulong)values.Length))!);
        }

        if (Simple(type, hash) is { } simple) return simple;
        if (IsPair(type))
        {
            object?[] parts = [.. type.GenericTypeArguments.Select((part, at) => Inside(part, At(hash, at), depth + 1))];
            return parts.Contains(null) ? null : type.GetConstructor(type.GenericTypeArguments)!.Invoke(parts);
        }

        return ItemOf(type) is { } item && Some(item, hash, depth) is { } some ? Items.Of(item).Build(type, some) : null;
    }

    /// <summary>모음이나 튜플 안의 값. 만들 수 없는 형식이면 받은 것 안에서 고른다.</summary>
    object? Inside(Type type, ulong hash, int depth) => Make(type, hash, depth) ?? (seen.FindAll(type.IsInstanceOfType) is { Count: > 0 } pool ? pool[(int)(hash % (ulong)pool.Count)] : null);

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
        return null;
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
        if (seen.FindAll(static one => one is string) is not { Count: > 0 } pool) return free;
        var said = (string)pool[(int)(hash % (ulong)pool.Count)];
        return (hash >> 60 & 7) switch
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

    /// <summary>받은 원소를 섞고, 몇은 새로 만들고, 수도 조금 다르게 한 것. 넣을 것을 만들지도 고르지도 못하면 null이다.</summary>
    List<object?>? Some(Type item, ulong hash, int depth)
    {
        if (depth > MaxNested) return [];
        var pool = depth > 1 ? [] : item == typeof(char) ? [.. seen.SelectMany(static one => one is string text ? text.Cast<object>() : one is char ? [one] : [])] : seen.FindAll(item.IsInstanceOfType);
        var near = Math.Min(pool.Count, 24);
        var count = depth > 1 ? (int)(hash % 4) : (hash >> 5 & 3) switch { 0 => near / 2, 1 => near, 2 => near + 1, _ => near + 2 };
        List<object?> some = [];
        for (var at = 0; at < count; at++)
        {
            var each = At(hash, at);
            if ((pool.Count > 0 && each % 3 != 0 ? pool[(int)((each >> 8) % (ulong)pool.Count)] : Inside(item, each >> 8, depth + 1)) is not { } one) return null;
            some.Add(one);
        }

        return some;
    }

    /// <summary>만들 줄 아는 모음이면 그 원소의 형식: 배열, List, 그것으로 채울 수 있는 인터페이스, 집합, 사전, 불변 모음.</summary>
    static Type? ItemOf(Type type)
    {
        if (type.IsArray) return type.IsSZArray ? type.GetElementType() : null;
        if (!IsFramework(type) || !type.IsGenericType || type.Namespace is not ("System.Collections.Generic" or "System.Collections.Immutable")) return null;
        return type.GetInterfaces().Append(type).FirstOrDefault(static one => one.IsGenericType && one.GetGenericTypeDefinition() == typeof(IEnumerable<>))?.GenericTypeArguments[0];
    }

    /// <summary>원소의 형식 하나의 모음을 다루는 법.</summary>
    abstract class Items
    {
        static readonly ConcurrentDictionary<Type, Items> all = [];

        public static Items Of(Type item) => all.GetOrAdd(item, static item => (Items)Activator.CreateInstance(typeof(ItemsOf<>).MakeGenericType(item))!);

        /// <summary>그 형식의 모음. 만들 줄 모르면 null이다.</summary>
        public abstract object? Build(Type type, List<object?> items);

        /// <summary>배열은 자리마다 채우고, 목록은 비우고 채운다.</summary>
        public abstract void Refill(object target, List<object?> items);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2090", Justification = WrongAnswers.NotTrimmed)]
    sealed class ItemsOf<T> : Items
    {
        public override object? Build(Type type, List<object?> items)
        {
            List<T> list = [.. items.Cast<T>()];
            if (type.IsArray) return list.ToArray();
            if (type.IsAssignableFrom(typeof(List<T>))) return list;
            if (type.Namespace == "System.Collections.Immutable") return Immutable(type, list);
            var made = !type.IsInterface ? type : typeof(T).IsGenericType && typeof(T).GetGenericTypeDefinition() == typeof(KeyValuePair<,>) ? typeof(Dictionary<,>).MakeGenericType(typeof(T).GenericTypeArguments) : typeof(HashSet<T>);
            // 집합과 사전뿐이다. 다른 모음(Queue, LinkedList)은 만들지 않는다.
            if (!type.IsAssignableFrom(made) || !IsUnordered(made) || made.GetConstructor(Type.EmptyTypes)?.Invoke(null) is not ICollection<T> filled) return null;
            Fill(filled, list);
            return filled;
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

        public override void Refill(object target, List<object?> items)
        {
            List<T> list = [.. items.Cast<T>()];
            if (target is T[] array)
            {
                for (var at = 0; at < array.Length && list.Count > 0; at++) array[at] = list[at % list.Count];
            }
            else if (target is IList<T> { IsReadOnly: false } many)
            {
                many.Clear();
                Fill(many, list);
            }
        }
    }
}
