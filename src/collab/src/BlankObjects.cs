using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Mail;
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
            if (Known.TryGetValue(typeof(T).FullName ?? "", out var make)) return make() as T;
            return typeof(T).IsAbstract || typeof(T).GetConstructor(Type.EmptyTypes) is null ? null : Activator.CreateInstance<T>();
        }
        catch (Exception)
        {
            return null;
        }
    }
}
