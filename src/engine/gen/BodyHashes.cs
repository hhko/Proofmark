using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Proofmark.Generators;

/// <summary>
/// property 본문의 해시(`ADR draft-evidence-record`). red 기록은 이 값에 묶이므로 본문의 뜻이 바뀌면 바뀌고, 뜻이 같은 고침에는 그대로다.
/// 본문은 Prop.Check 호출을 담은 [Proposition] 메서드의 본문(블록이나 =&gt; 식)이다. 부분 메서드는 호출이 있는 구현 쪽이다.
/// 해시는 본문의 토큰 텍스트만으로 정한다. 공백, 주석, 전처리 지시문(#region), 비활성 코드는 트리비아라 들지 않고, 리터럴은 그대로 든다.
/// 토큰 안의 CRLF는 LF로 바꾼다(여러 줄 리터럴이 체크아웃의 줄바꿈 설정에 흔들리지 않게). 본문이 부르는 도우미 메서드, 파일 경로,
/// 둘레의 멤버, 빌드하는 머신의 문화권은 들지 않는다. 값은 토큰마다 "글자 수:텍스트"를 이어 붙인 UTF-8의 SHA-256, 소문자 16진수다.
/// </summary>
internal static class BodyHashes
{
    /// <summary>호출을 담은 메서드 선언의 본문 해시. 메서드 선언 안이 아니면(필드, 접근자 등) null.</summary>
    public static string? Of(SyntaxNode call)
    {
        var declaration = call.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
        SyntaxNode? body = (SyntaxNode?)declaration?.Body ?? declaration?.ExpressionBody;
        if (body is null) return null;

        var text = new StringBuilder();
        foreach (var token in body.DescendantTokens())
        {
            var value = token.Text.Replace("\r\n", "\n");
            text.Append(value.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(value);
        }

        using var sha = SHA256.Create();
        var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()));
        var hex = new StringBuilder(hash.Length * 2);
        foreach (var b in hash) hex.Append(b.ToString("x2", CultureInfo.InvariantCulture));
        return hex.ToString();
    }
}
