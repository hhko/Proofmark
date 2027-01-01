using System.Collections;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Mail;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Security.Claims;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Text.Unicode;
using System.Threading.Channels;
using System.Xml;
using System.Xml.Linq;

namespace Proofmark.Cli;

/// <summary>
/// 틀린 코드가 낼 빈 물건(<see cref="EngineStubs"/>). 고친 제품이 부르므로 공개 형식이다. 사용자가 부르는 것이 아니다.
/// <para>
/// null을 주면 답이 null이 아닌지만 보는 약한 property가 그것을 단언으로 거부해 증명되고, 답의 멤버를 읽는 맞는 property는 단언에 닿기 전에 예외로 끝나 증명을 잃는다. 그래서 만들 수 있는 것은 모두 만든다.
/// </para>
/// <list type="bullet">
/// <item>인터페이스, 추상 클래스, 대리자: 멤버가 모두 stub의 답을 내는 것(<see cref="BlankTypes"/>).</item>
/// <item>제품과 패키지의 클래스와 구조체: 필드마다 그 형식의 빈 값을 담은 것. 생성자를 돌리지 않는다. 정적 생성자는 돌 수 있고, 고르기가 필드의 형식까지 따라가 본다(<see cref="ClosedCode"/>).</item>
/// <item>.NET의 클래스: 생성자를 돌리지 않으면 멤버를 읽는 순간 예외이므로 공개된 길로만 만든다. 생성자가 소켓이나 뮤텍스처럼 운영체제의 것을 여는 형식도 있으므로, 고른 코드에 그 생성자를 허락한 형식과 아래에 적은 형식만 만들고 나머지는 null이다.</item>
/// </list>
/// 바꿀 수 있는 것은 부를 때마다 새것을 준다: 받은 쪽이 바꿔도 다음 답은 비어 있다.
/// </summary>
public static class BlankObjects
{
    /// <summary>
    /// 인자 없는 공개 생성자가 없거나, 있어도 그때그때 다른 것을 만들거나, 추상이지만 빈 것을 줄 수 있는 형식. 모두 메모리 안의 것이다: 파일도 연결도 운영체제의 것도 열지 않는다. 글이 있어야 하는 것은 사용자의 값과 겹치지 않을 이름을 준다. 규칙(Regex)은 아무것에도 맞지 않는다: 빈 글로 만든 것은 모든 글에 맞아, 맞는지만 묻는 property가 통과한다.
    /// 만드는 코드는 처음 부를 때에야 컴파일된다. 그래서 쓰지 않는 형식의 어셈블리는 읽지 않는다.
    /// </summary>
    static readonly Dictionary<string, Func<object>> Known = new(StringComparer.Ordinal)
    {
        ["System.Uri"] = static () => new Uri("about:blank"),
        ["System.CharEnumerator"] = static () => "".GetEnumerator(),
        ["System.DBNull"] = static () => DBNull.Value,
        ["System.Type"] = static () => typeof(void),
        ["System.Random"] = static () => new Random(1_870_326_017),
        ["System.TimeZoneInfo"] = static () => TimeZoneInfo.Utc,
        ["System.Collections.BitArray"] = static () => new BitArray(0),
        ["System.Globalization.CultureInfo"] = static () => CultureInfo.InvariantCulture,
        ["System.Globalization.TextInfo"] = static () => CultureInfo.InvariantCulture.TextInfo,
        ["System.Globalization.CompareInfo"] = static () => CultureInfo.InvariantCulture.CompareInfo,
        ["System.IO.BinaryReader"] = static () => new BinaryReader(new MemoryStream()),
        ["System.IO.BinaryWriter"] = static () => new BinaryWriter(new MemoryStream()),
        ["System.IO.Stream"] = static () => new MemoryStream(),
        ["System.IO.StreamReader"] = static () => new StreamReader(new MemoryStream()),
        ["System.IO.StreamWriter"] = static () => new StreamWriter(new MemoryStream()),
        ["System.IO.StringReader"] = static () => new StringReader(""),
        ["System.IO.TextReader"] = static () => new StringReader(""),
        ["System.IO.TextWriter"] = static () => new StringWriter(CultureInfo.InvariantCulture),
        ["System.ComponentModel.PropertyChangedEventArgs"] = static () => new PropertyChangedEventArgs(""),
        ["System.Collections.Specialized.NotifyCollectionChangedEventArgs"] = static () => new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset),
        ["System.Net.IPAddress"] = static () => new IPAddress(0L),
        ["System.Net.IPEndPoint"] = static () => new IPEndPoint(0L, 0),
        ["System.Net.Http.HttpRequestMessage"] = static () => new HttpRequestMessage(),
        ["System.Net.Http.ByteArrayContent"] = static () => new ByteArrayContent([]),
        ["System.Net.Http.StringContent"] = static () => new StringContent(""),
        ["System.Net.Http.HttpMethod"] = static () => new HttpMethod("BLANK"),
        ["System.Net.Mail.MailAddress"] = static () => new MailAddress("blank@blank.invalid"),
        ["System.Security.Claims.Claim"] = static () => new Claim("", ""),
        ["System.Security.Principal.GenericIdentity"] = static () => new GenericIdentity(""),
        ["System.Security.Principal.GenericPrincipal"] = static () => new GenericPrincipal(new GenericIdentity(""), []),
        ["System.Runtime.ExceptionServices.ExceptionDispatchInfo"] = static () => ExceptionDispatchInfo.Capture(new Exception()),
        ["System.Text.CompositeFormat"] = static () => CompositeFormat.Parse(""),
        ["System.Text.Encoding"] = static () => new UTF32Encoding(bigEndian: true, byteOrderMark: false),
        ["System.Text.Json.JsonSerializerOptions"] = static () => new JsonSerializerOptions(),
        ["System.Text.Json.Utf8JsonWriter"] = static () => new Utf8JsonWriter(new MemoryStream()),
        ["System.Text.Json.JsonDocument"] = static () => JsonDocument.Parse("null"),
        ["System.Text.Json.Nodes.JsonNode"] = static () => new JsonObject(),
        ["System.Text.Json.Nodes.JsonObject"] = static () => new JsonObject(),
        ["System.Text.Json.Nodes.JsonArray"] = static () => new JsonArray(),
        ["System.Text.Json.Nodes.JsonValue"] = static () => JsonValue.Create(""),
        ["System.Text.RegularExpressions.Regex"] = static () => new Regex("(?!)"),
        ["System.Text.RegularExpressions.MatchCollection"] = static () => new Regex("(?!)").Matches(""),
        ["System.Text.RegularExpressions.GroupCollection"] = static () => Match.Empty.Groups,
        ["System.Text.RegularExpressions.CaptureCollection"] = static () => Match.Empty.Captures,
        ["System.Text.RegularExpressions.Match"] = static () => Match.Empty,
        ["System.Text.RegularExpressions.Group"] = static () => Match.Empty,
        ["System.Text.RegularExpressions.Capture"] = static () => Match.Empty,
        ["System.Text.Unicode.UnicodeRange"] = static () => new UnicodeRange(0, 0),
        ["System.Threading.Barrier"] = static () => new Barrier(0),
        ["System.Threading.CountdownEvent"] = static () => new CountdownEvent(0),
        ["System.Threading.Channels.BoundedChannelOptions"] = static () => new BoundedChannelOptions(1),
        ["System.Threading.SemaphoreSlim"] = static () => new SemaphoreSlim(0),
        ["System.WeakReference"] = static () => new WeakReference(null),
        ["System.Xml.XmlNamespaceManager"] = static () => new XmlNamespaceManager(new NameTable()),
        ["System.Xml.Linq.XProcessingInstruction"] = static () => new XProcessingInstruction("blank", ""),
        ["System.Xml.Linq.XElement"] = static () => new XElement("blank"),
        ["System.Xml.Linq.XAttribute"] = static () => new XAttribute("blank", ""),
        ["System.Xml.Linq.XName"] = static () => XName.Get("blank"),
        ["System.Xml.Linq.XNamespace"] = static () => XNamespace.None,
        ["System.Xml.Linq.XText"] = static () => new XText(""),
        ["System.Xml.Linq.XCData"] = static () => new XCData(""),
        ["System.Xml.Linq.XComment"] = static () => new XComment(""),
        ["System.Xml.Linq.XDeclaration"] = static () => new XDeclaration(null, null, null),
    };

    /// <summary>따로 적은 형식인가. 추상이어도 stub마다 다른 것을 만들지 않는다.</summary>
    internal static bool IsKnown(string name) => Known.ContainsKey(name);

    /// <summary>형식 인자가 있는 .NET의 컬렉션 인터페이스마다, 대신 줄 빈 컬렉션. 바꿀 수 없는 것은 늘 같은 물건이다: 그것을 담은 record 둘은 서로 같다.</summary>
    static readonly Dictionary<Type, Type> Collections = new()
    {
        [typeof(ICollection<>)] = typeof(List<>),
        [typeof(IList<>)] = typeof(List<>),
        [typeof(ISet<>)] = typeof(HashSet<>),
        [typeof(IReadOnlySet<>)] = typeof(ReadOnlySet<>),
        [typeof(IDictionary<,>)] = typeof(Dictionary<,>),
        [typeof(IReadOnlyDictionary<,>)] = typeof(ReadOnlyDictionary<,>),
    };

    /// <summary>
    /// <typeparamref name="T"/>의 빈 값. <paramref name="minus"/>면 부호 있는 수는 -1이고, 만든 물건의 멤버가 내는 수도 그렇다. 만드는 길을 모르거나 만들다 예외가 나면 기본값(null)이고, 그 형식을 적는다(<see cref="WrongCode.Unmade"/>).
    /// </summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The original code never made this object, so a failure to make one must not look like its answer.")]
    public static T? Value<T>(bool minus)
    {
        // 정적 생성자가 제품의 코드를 불러 여기로 다시 올 수 있다. 그것은 지금 만들던 물건의 안이 아니다.
        var (before, hidden) = (making, isHidden);
        (making, isHidden) = (null, false);
        try
        {
            return Make(typeof(T), minus) is T one ? one : default;
        }
        catch (Exception)
        {
            return Missing(typeof(T)) is T one ? one : default;
        }
        finally
        {
            (making, isHidden) = (before, hidden);
        }
    }

    /// <summary>답의 형식이 형식 인자일 때의 빈 값. 부를 때의 형식이 값 형식이면 기본값이고, 아니면 그 형식이 적혀 있을 때와 같다.</summary>
    public static T? Variable<T>(bool minus) => typeof(T).IsValueType ? default : Value<T>(minus);

    /// <summary>같은 형식의 빈 물건끼리는 같다: 두 번 부른 답이 같은지만 묻는 약한 property가 틀린 코드를 거부하지 못한다.</summary>
    public static bool AreSame(object? one, object? other) => one?.GetType() == other?.GetType();

    /// <summary>형식이 object인 답.</summary>
    sealed class Nothing
    {
        public override bool Equals(object? obj) => obj is Nothing;

        public override int GetHashCode() => 0;
    }

    /// <summary>형식마다 만드는 법. 한 번만 정한다.</summary>
    static readonly ConcurrentDictionary<Type, Func<bool, object?>> ways = [];

    static object? Make(Type type, bool minus) => ways.GetOrAdd(type, static type => WayOf(type))(minus);

    [UnconditionalSuppressMessage("Trimming", "IL2067", Justification = Answers.NotTrimmed), UnconditionalSuppressMessage("Trimming", "IL2070", Justification = Answers.NotTrimmed)]
    [UnconditionalSuppressMessage("Trimming", "IL2055", Justification = Answers.NotTrimmed), UnconditionalSuppressMessage("AOT", "IL3050", Justification = Answers.NotTrimmed)]
    static Func<bool, object?> WayOf(Type type)
    {
        if (type == typeof(string)) return static _ => "";
        if (type == typeof(object)) return static _ => new Nothing();
        if (type.IsArray)
        {
            var none = type.IsSZArray ? Array.CreateInstance(type.GetElementType()!, 0) : Array.CreateInstance(type.GetElementType()!, new int[type.GetArrayRank()]);
            return _ => none;
        }

        if (type == typeof(Task)) return static _ => Task.CompletedTask;
        if (Nullable.GetUnderlyingType(type) is { } inner) return minus => Make(inner, minus);
        if (type.IsGenericType)
        {
            var open = type.GetGenericTypeDefinition();
            if (Collections.TryGetValue(open, out var collection)) return WayOf(collection.MakeGenericType(type.GenericTypeArguments));
            if (type.GenericTypeArguments is [var only] && ((Maker)Activator.CreateInstance(typeof(MakerOf<>).MakeGenericType(only))!).WayOf(open) is { } known) return known;
            // Tuple<…>의 생성자는 받은 것을 담기만 한다.
            if (type.IsAssignableTo(typeof(ITuple)) && !type.IsValueType && IsOfFramework(type)) return minus => Activator.CreateInstance(type, [.. type.GenericTypeArguments.Select(one => Inside(one, minus))]);
            if (type.IsValueType && IsOfFramework(type) && (type.IsAssignableTo(typeof(ITuple)) || open == typeof(KeyValuePair<,>))) return minus => Filled(type, () => RuntimeHelpers.GetUninitializedObject(type), minus);
        }

        if (type == typeof(IEnumerable) || type == typeof(ICollection) || type == typeof(IList)) return static _ => (List<object>)[];
        if (type == typeof(IDictionary)) return static _ => (Dictionary<object, object>)[];
        if (type == typeof(IEnumerator)) return static _ => ((IEnumerable)(List<object>)[]).GetEnumerator();
        if (IsOfFramework(type))
        {
            if (Known.TryGetValue(type.FullName ?? "", out var make)) return _ => make();
            // 스스로 정한 빈 것: ImmutableArray, ImmutableList. 그런 구조체의 기본값은 쓰는 순간 예외다.
            const BindingFlags Shared = BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly;
            if (type.GetField("Empty", Shared) is { } field && field.FieldType == type) return _ => field.GetValue(null);
            if (type.GetProperty("Empty", Shared) is { } property && property.PropertyType == type) return _ => property.GetValue(null);
        }

        if (type.IsValueType && (type.IsPrimitive || type.IsEnum || IsOfFramework(type)))
        {
            var (zero, one) = (RuntimeHelpers.GetUninitializedObject(type), MinusOne(type));
            return minus => minus && one is not null ? one : zero;
        }

        if (type.IsAbstract || typeof(Delegate).IsAssignableFrom(type)) return minus => BlankTypes.Make(type, minus);
        if (!IsOfFramework(type)) return minus => Filled(type, () => RuntimeHelpers.GetUninitializedObject(type), minus);
        if (Closed.CanMake(type) && type.GetConstructor(Type.EmptyTypes) is not null) return _ => Activator.CreateInstance(type);
        return _ => Missing(type);
    }

    /// <summary>
    /// 만들지 못한 형식의 답: null이고, 그 형식을 적는다. 밖에서 읽을 수 없는 필드에 담을 것이면 생성자를 돌리지 않은 물건을 준다. 그 필드를 내주는 코드(생성기 표시가 붙은 것, 패키지의 것)는 틀린 코드에서도 원래대로 돌아, null이면 있는지만 묻는 약한 property가 떨어진다.
    /// 그렇다고 형식을 적으면 그 필드를 읽지 않는 맞는 property까지 거부를 잃는다. 이 물건은 아무것도 열지 않았고, 쓰면 null처럼 예외다.
    /// </summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A type that gives no object at all is told by its name.")]
    [UnconditionalSuppressMessage("Trimming", "IL2067", Justification = Answers.NotTrimmed)]
    static object? Missing(Type type)
    {
        if (isHidden)
        {
            try
            {
                var one = RuntimeHelpers.GetUninitializedObject(type);
                GC.SuppressFinalize(one);
                return one;
            }
            catch (Exception)
            {
                // 추상이거나, 정적 생성자가 던진다.
            }
        }

        WrongCode.Unmade ??= (type.IsGenericType ? type.GetGenericTypeDefinition() : type).FullName ?? type.Name;
        return null;
    }

    // ---- 물건의 안 ----

    /// <summary>지금 만드는 답 안에서 이미 만든 물건. 만들고 있는 것은 null이다.</summary>
    [ThreadStatic] static Dictionary<Type, object?>? making;

    /// <summary>지금 밖에서 읽을 수 없는 필드에 담을 것을 만드는가.</summary>
    [ThreadStatic] static bool isHidden;

    static readonly ConcurrentDictionary<Type, (FieldInfo Field, bool IsSeen)[]> insides = [];

    /// <summary>
    /// 필드마다 그 형식의 빈 값을 담은 물건. 수는 negative에서도 0이다. 답 하나 안에서 같은 클래스는 하나만 만든다: 형식들이 서로를 담으면 물건의 수가 끝없이 늘어난다.
    /// 저를 담는 것은 null로 끝나고, 그 일을 적는다(<see cref="WrongCode.IsCut"/>). 끝이 없게 하라고 했으면 저를 담는다(<see cref="WrongCode.IsEndless"/>).
    /// 생성자도 종료자도 돌리지 않는다.
    /// </summary>
    internal static object? Filled(Type type, Func<object> raw, bool minus)
    {
        var fields = insides.GetOrAdd(type, static type => FieldsToFill(type));
        var isOuter = making is null;
        making ??= [];
        if (!type.IsValueType && !making.TryAdd(type, null))
        {
            WrongCode.IsCut |= making[type] is null;
            return making[type];
        }

        try
        {
            var one = raw();
            if (!type.IsValueType)
            {
                GC.SuppressFinalize(one);
                if (WrongCode.IsEndless) making[type] = one;
            }

            foreach (var (field, isSeen) in fields)
            {
                var before = isHidden;
                isHidden |= !isSeen;
                try
                {
                    if (Inside(field.FieldType, minus) is { } value) field.SetValue(one, value);
                }
                finally
                {
                    isHidden = before;
                }
            }

            if (!type.IsValueType) making[type] = one;
            return one;
        }
        finally
        {
            if (isOuter) making = null;
        }
    }

    /// <summary>다른 물건 안에 담을 빈 값. 수는 negative에서도 0이다.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One field that cannot be made does not take the whole answer away.")]
    static object? Inside(Type type, bool minus)
    {
        try
        {
            return Make(type, minus && !type.IsValueType);
        }
        catch (Exception)
        {
            return Missing(type);
        }
    }

    /// <summary>기본값 말고 담을 것이 있는 필드. .NET의 기반 형식이 쓴 필드는 그것의 약속을 모르므로 그대로 둔다(튜플은 안다).</summary>
    static (FieldInfo, bool)[] FieldsToFill(Type type) =>
    [
        .. Answers.FieldsOf(type).Where(field => (field.DeclaringType == type || !IsOfFramework(field.DeclaringType!)) && field.FieldType is { IsPrimitive: false, IsEnum: false, IsPointer: false, IsFunctionPointer: false, IsByRefLike: false })
            .Select(field => (field, !field.IsPrivate || field.Name.StartsWith('<') || IsOfFramework(type))),
    ];

    static object? MinusOne(Type type) => type.IsEnum ? null : type == typeof(nint) ? (nint)(-1)
        : Type.GetTypeCode(type) is TypeCode.SByte or TypeCode.Int16 or TypeCode.Int32 or TypeCode.Int64 or TypeCode.Single or TypeCode.Double or TypeCode.Decimal ? Convert.ChangeType(-1, type, CultureInfo.InvariantCulture) : null;

    static readonly ConcurrentDictionary<Assembly, bool> frameworks = [];

    /// <summary>.NET의 형식인가.</summary>
    internal static bool IsOfFramework(Type type) => frameworks.GetOrAdd(type.Assembly, static one => !one.IsDynamic && Definitions.Frameworks.Value.Contains(one.GetName().Name ?? ""));

    /// <summary>형식 인자가 하나인 .NET의 형식 가운데, 따로 적어야 빈 것을 만들 수 있는 것.</summary>
    abstract class Maker
    {
        public abstract Func<bool, object?>? WayOf(Type open);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = Answers.NotTrimmed)]
    [UnconditionalSuppressMessage("Trimming", "IL2087", Justification = Answers.NotTrimmed)]
    [UnconditionalSuppressMessage("Trimming", "IL2091", Justification = Answers.NotTrimmed)]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = Answers.NotTrimmed)]
    sealed class MakerOf<T> : Maker
    {
        static T Item(bool minus) => Make(typeof(T), minus) is T one ? one : default!;

        public override Func<bool, object?>? WayOf(Type open) =>
            open == typeof(IEnumerable<>) || open == typeof(IReadOnlyCollection<>) || open == typeof(IReadOnlyList<>) ? static _ => Array.Empty<T>()
            : open == typeof(Task<>) ? static minus => Task.FromResult(Item(minus))
            : open == typeof(ValueTask<>) ? static minus => new ValueTask<T>(Item(minus))
            : open == typeof(IEnumerator<>) ? static _ => ((IEnumerable<T>)[]).GetEnumerator()
            : open == typeof(IAsyncEnumerable<>) ? static _ => AsyncEnumerable.Empty<T>()
            : open == typeof(IAsyncEnumerator<>) ? static _ => AsyncEnumerable.Empty<T>().GetAsyncEnumerator()
            : open == typeof(IQueryable<>) || open == typeof(IOrderedQueryable<>) ? static _ => new EnumerableQuery<T>([])
            : open == typeof(IOrderedEnumerable<>) ? static _ => Enumerable.Empty<T>().Order()
            : open == typeof(ReadOnlyCollection<>) ? static _ => ReadOnlyCollection<T>.Empty
            : open == typeof(ParallelQuery<>) ? static _ => ParallelEnumerable.Empty<T>()
            : open == typeof(ThreadLocal<>) ? static minus => new ThreadLocal<T>(() => Item(minus))
            : open == typeof(LinkedListNode<>) ? static minus => new LinkedListNode<T>(Item(minus))
            : open == typeof(Lazy<>) ? static minus => new Lazy<T>(Item(minus))
            : null;
    }

    // ---- 받은 물건이 빈 것인가 ----

    /// <summary>형식마다 견줄 빈 물건. 아무에게도 주지 않으므로 늘 비어 있다.</summary>
    static readonly ConcurrentDictionary<Type, object?> blanks = [];

    /// <summary>
    /// 답의 형식이 <paramref name="declared"/>일 때 <see cref="Value"/>가 내는 것과, 원래 코드가 준 <paramref name="value"/>가 같은가. 필드로 견주고, 물건의 메서드는 부르지 않는다.
    /// 만들 때마다 달라지는 것(무작위 열쇠)은 빈 것이라고 하지 않는다. 필드가 없는 형식도 다른 답을 낼 수 없으므로 그렇다.
    /// </summary>
    internal static bool IsBlank(object value, Type declared) =>
        Answers.FieldsOf(value.GetType()).Length > 0 && IsOfFramework(declared) && blanks.GetOrAdd(declared, static type => Make(type, minus: false)) is { } blank && IsSame(value, blank, [with(ReferenceEqualityComparer.Instance)]);

    /// <summary>빈 물건에 있는 만큼만 따라가므로, 받은 물건이 아무리 커도 오래 걸리지 않는다.</summary>
    static bool IsSame(object? value, object? blank, Dictionary<object, object> met)
    {
        if (ReferenceEquals(value, blank)) return true;
        if (value is null || blank is null || value.GetType() is var type && type != blank.GetType()) return false;
        if (type.IsPrimitive || type.IsEnum || type == typeof(string)) return value.Equals(blank);
        // 이미 만난 것이면, 받은 물건에서도 그 자리의 것이 하나여야 한다.
        if (!type.IsValueType && !met.TryAdd(blank, value)) return ReferenceEquals(met[blank], value);
        if (value is Array all)
        {
            var some = (Array)blank;
            if (all.Length != some.Length || all.Rank != some.Rank) return false;
            var (left, right) = (all.GetEnumerator(), some.GetEnumerator());
            while (left.MoveNext() && right.MoveNext()) if (!IsSame(left.Current, right.Current, met)) return false;
            return true;
        }

        // 포인터가 가리키는 것은 견주지 않는다. 알 수 없으면 빈 것이 아니다.
        return Array.TrueForAll(Answers.FieldsOf(type), field => !field.FieldType.IsPointer && !field.FieldType.IsFunctionPointer && IsSame(field.GetValue(value), field.GetValue(blank), met));
    }
}
