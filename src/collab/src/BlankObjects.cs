using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Mail;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Proofmark.Cli;

/// <summary>
/// 틀린 코드가 .NET의 클래스를 돌려줄 때 낼 빈 물건(<see cref="EngineStubs"/>). 고친 제품이 부르므로 공개 형식이다. 사용자가 부르는 것이 아니다.
/// <para>
/// null을 주면 답의 멤버를 읽는 맞는 property가 단언에 닿기 전에 예외로 끝나 증명을 잃는다(Q555: null은 인터페이스와 추상 형식뿐이다). 생성자를 돌리지 않고 만든 것도 멤버를 읽는 순간 예외이므로, .NET의 공개된 길로만 만든다.
/// 바꿀 수 있는 것은 부를 때마다 새것을 준다: 받은 쪽이 바꿔도 다음 답은 비어 있다.
/// </para>
/// </summary>
public static class BlankObjects
{
    /// <summary>
    /// 인자 없는 공개 생성자가 없거나, 있어도 그때그때 다른 것을 만드는 형식. 글이 있어야 하는 것은 사용자의 값과 겹치지 않을 이름을 준다. 규칙(Regex)은 아무것에도 맞지 않는다: 빈 글로 만든 것은 모든 글에 맞아, 맞는지만 묻는 property가 통과한다.
    /// 만드는 코드는 처음 부를 때에야 컴파일된다. 그래서 쓰지 않는 형식의 어셈블리는 읽지 않는다.
    /// </summary>
    static readonly Dictionary<string, Func<object>> Known = new(StringComparer.Ordinal)
    {
        ["System.Uri"] = static () => new Uri("about:blank"),
        ["System.Random"] = static () => new Random(1_870_326_017),
        ["System.TimeZoneInfo"] = static () => TimeZoneInfo.Utc,
        ["System.Collections.BitArray"] = static () => new BitArray(0),
        ["System.Globalization.CultureInfo"] = static () => CultureInfo.InvariantCulture,
        ["System.Globalization.TextInfo"] = static () => CultureInfo.InvariantCulture.TextInfo,
        ["System.Globalization.CompareInfo"] = static () => CultureInfo.InvariantCulture.CompareInfo,
        ["System.IO.StringReader"] = static () => new StringReader(""),
        ["System.Net.IPAddress"] = static () => new IPAddress(0L),
        ["System.Net.IPEndPoint"] = static () => new IPEndPoint(0L, 0),
        ["System.Net.Http.HttpMethod"] = static () => new HttpMethod("BLANK"),
        ["System.Net.Mail.MailAddress"] = static () => new MailAddress("blank@blank.invalid"),
        ["System.Security.Claims.Claim"] = static () => new Claim("", ""),
        ["System.Text.Json.JsonDocument"] = static () => JsonDocument.Parse("null"),
        ["System.Text.RegularExpressions.Regex"] = static () => new Regex("(?!)"),
        ["System.Text.RegularExpressions.Match"] = static () => Match.Empty,
        ["System.Text.RegularExpressions.Group"] = static () => Match.Empty,
        ["System.Text.RegularExpressions.Capture"] = static () => Match.Empty,
        ["System.Xml.Linq.XElement"] = static () => new XElement("blank"),
        ["System.Xml.Linq.XAttribute"] = static () => new XAttribute("blank", ""),
        ["System.Xml.Linq.XName"] = static () => XName.Get("blank"),
        ["System.Xml.Linq.XNamespace"] = static () => XNamespace.None,
        ["System.Xml.Linq.XText"] = static () => new XText(""),
        ["System.Xml.Linq.XCData"] = static () => new XCData(""),
        ["System.Xml.Linq.XComment"] = static () => new XComment(""),
        ["System.Xml.Linq.XDeclaration"] = static () => new XDeclaration(null, null, null),
    };

    /// <summary>빈 물건 하나. 만드는 길을 모르거나 만들다 예외가 나면 null이다. 추상 형식과 대리자도 그렇다.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The original code never made this object, so a failure to make one must not look like its answer.")]
    public static T? Of<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] T>() where T : class
    {
        try
        {
            return Make(typeof(T)) as T;
        }
        catch (Exception)
        {
            return null;
        }
    }

    static object? Make([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] Type type) =>
        Known.TryGetValue(type.FullName ?? "", out var make) ? make() : type.IsAbstract || type.GetConstructor(Type.EmptyTypes) is null ? null : Activator.CreateInstance(type);

    // ---- 받은 물건이 빈 것인가 ----

    /// <summary>형식마다 견줄 빈 물건 둘. 아무에게도 주지 않으므로 늘 비어 있다. 둘 사이에서도 다른 필드(만든 차례나 시각)는 견주지 않는다.</summary>
    static readonly ConcurrentDictionary<Type, (object First, object Second)?> pairs = [];

    /// <summary>
    /// 원래 코드가 준 <paramref name="value"/>가 답의 형식이 <paramref name="declared"/>일 때 <see cref="Of"/>가 내는 것과 같은가. 필드로 견주고, 물건의 메서드는 부르지 않는다. 형식이 다르면(object나 기반 클래스로 돌려주는 것) stub의 답과 다르므로 거짓이다. 필드가 없는 형식은 다른 답을 낼 수 없으므로 빈 것이라고 하지 않는다.
    /// </summary>
    internal static bool IsBlank(object value, Type declared)
    {
        // 제네릭 클래스와 다른 형식 안에 든 클래스에는 stub이 이것을 쓰지 않는다.
        if (declared.IsValueType || declared.IsGenericType || declared.IsNested || Answers.FieldsOf(value.GetType()).Length == 0) return false;
        return pairs.GetOrAdd(declared, static type => IsOfFramework(type) && PairOf(type) is { } made ? made : null) is var (first, second) && IsSame(value, first, second, [with(ReferenceEqualityComparer.Instance)]);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2067", Justification = Answers.NotTrimmed)]
    static (object, object)? PairOf(Type type) => Make(type) is { } made ? (made, Make(type)!) : null;

    /// <summary><see cref="EngineStubs"/>가 빈 물건을 줄 형식을 가리는 것과 같은 목록이다.</summary>
    static bool IsOfFramework(Type type) => Definitions.Frameworks.Value.Contains(type.Assembly.GetName().Name ?? "");

    /// <summary>빈 물건 <paramref name="first"/>에 있는 만큼만 따라가므로, 받은 물건이 아무리 커도 오래 걸리지 않는다.</summary>
    static bool IsSame(object? value, object? first, object? second, Dictionary<object, object> met)
    {
        if (ReferenceEquals(value, first)) return true;
        // 빈 것끼리도 달라지는 자리다.
        if (first?.GetType() != second?.GetType()) return true;
        if (value is null || first is null || second is null || value.GetType() is var type && type != first.GetType()) return false;
        if (type.IsPrimitive || type.IsEnum || type == typeof(string)) return !first.Equals(second) || value.Equals(first);
        // 이미 만난 것이면, 받은 물건에서도 그 자리의 것이 하나여야 한다.
        if (!type.IsValueType && !met.TryAdd(first, value)) return ReferenceEquals(met[first], value);
        if (value is Array all)
        {
            var (some, others) = ((Array)first, (Array)second);
            if (some.Length != others.Length) return true;
            if (all.Length != some.Length || all.Rank != some.Rank) return false;
            var (left, right, other) = (all.GetEnumerator(), some.GetEnumerator(), others.GetEnumerator());
            while (left.MoveNext() && right.MoveNext() && other.MoveNext()) if (!IsSame(left.Current, right.Current, other.Current, met)) return false;
            return true;
        }

        // 포인터가 가리키는 것은 견주지 않는다. 알 수 없으면 빈 것이 아니다.
        return Array.TrueForAll(Answers.FieldsOf(type), field => !field.FieldType.IsPointer && !field.FieldType.IsFunctionPointer && IsSame(field.GetValue(value), field.GetValue(first), field.GetValue(second), met));
    }
}
