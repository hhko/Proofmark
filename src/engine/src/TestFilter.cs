// CLI는 이 파일을 링크해 제 네임스페이스로 컴파일한다(StubPlan.cs와 같다). 처음 띄울 때와 엔진이 앱을 다시 돌 때 같은 이름으로 고르므로, 첫 실행이 이름을 시험한다.
#if PROOFMARK_CLI
namespace Proofmark.Cli;
#else
namespace Proofmark;
#endif

/// <summary>테스트 앱이 명령줄에서 테스트를 이름으로 고르는 방법. 프레임워크마다 다르다.</summary>
internal enum FilterStyle
{
    /// <summary>VSTest의 식. MSTest와 NUnit이 <c>--filter</c>로 받는다.</summary>
    Expression,

    /// <summary>xUnit v3가 스스로 읽는 명령줄의 <c>-method</c>. 여러 번 적는다.</summary>
    Method,

    /// <summary>xUnit v3를 Microsoft.Testing.Platform으로 돌릴 때의 <c>--filter-method</c>.</summary>
    PlatformMethod,

    /// <summary>Microsoft.Testing.Platform의 경로. TUnit이 <c>--treenode-filter</c>로 하나만 받는다. 고른 테스트가 기대는 것(DependsOn)은 TUnit이 더한다.</summary>
    Path,
}

/// <summary>테스트 하나의 이름. <paramref name="Class"/>는 네임스페이스를 뺀 것이고, 안쪽 클래스는 <c>Outer+Inner</c>, 제네릭 클래스는 <c>Name`1</c>이다.</summary>
internal readonly record struct TestName(string Namespace, string Class, string Method);

/// <summary>
/// 앱에서 필요한 테스트만 부르게 하는 인자(#275, #276). 모두 부르면 보통의 테스트와 다른 클래스의 픽스처가 앱을 다시 돌 때마다 함께 돌아 느리고, 틀린 코드에서 그것들이 남긴 것이 되풀이하는 property의 결과를 바꾼다.
/// 이름은 넉넉하게 고른다: 더 골라진 property는 부르기만 하고 본문은 돌지 않는다.
/// </summary>
/// <param name="Style">앱이 받는 방법.</param>
/// <param name="Rest">테스트를 고르는 것을 뺀 나머지 인자.</param>
/// <param name="Given">사용자가 테스트를 고른 인자.</param>
internal sealed record TestFilter(FilterStyle Style, IReadOnlyList<string> Rest, IReadOnlyList<string> Given)
{
    public const string Expression = "--filter", Path = "--treenode-filter";

    /// <summary>사용자가 고른 테스트를 모두 부르는 인자.</summary>
    public string[] Whole => [.. Rest, .. Given];

    /// <summary>이 테스트들만 부르는 인자. 사용자의 식은 함께 걸고, 함께 걸 수 없는 것은 뺀다. 식에 쓸 수 없는 글자가 든 이름이 있으면 null이다.</summary>
    public string[]? Of(IReadOnlyCollection<TestName> tests) =>
        tests.Count > 0 && tests.All(static t => IsPlain(t.Namespace) && IsPlain(t.Class) && IsPlain(t.Method)) ? [.. Rest, .. Selection([.. tests.Distinct()])] : null;

    IEnumerable<string> Selection(List<TestName> tests) => Style switch
    {
        FilterStyle.Expression => [Expression, Given is [Expression, var theirs] && !string.IsNullOrWhiteSpace(theirs) ? $"({theirs})&({Within(tests)})" : Within(tests)],
        FilterStyle.Method => tests.SelectMany(static t => (string[])["-method", Full(t)]),
        FilterStyle.PlatformMethod => tests.SelectMany(static t => (string[])["--filter-method", Full(t)]),
        _ => [Path, $"/*/{Any(tests.Select(static t => t.Namespace.Length == 0 ? "*" : t.Namespace))}/{Any(tests.Select(static t => IsGeneric(t.Class) ? Bare(t.Class) + "*" : t.Class))}/{Any(tests.Select(static t => t.Method))}"],
    };

    /// <summary>제네릭 픽스처와 인자를 받는 픽스처의 이름에는 형식과 인자가 붙는다(<c>Name&lt;Int32&gt;</c>, <c>Name(5)</c>). 그래서 클래스와 메서드를 따로 본다.</summary>
    static string Within(List<TestName> tests) => string.Join('|', tests.GroupBy(static t => Dotted(t.Namespace, Bare(t.Class)), static t => t.Method, StringComparer.Ordinal)
        .Select(static g => $"(FullyQualifiedName~{g.Key}&({string.Join('|', g.Distinct(StringComparer.Ordinal).Select(static m => "FullyQualifiedName~." + m))}))"));

    static string Full(TestName test) => IsGeneric(test.Class) ? "*." + test.Method : Dotted(Dotted(test.Namespace, test.Class), test.Method);

    static string Dotted(string before, string name) => before.Length == 0 ? name : before + "." + name;

    static string Any(IEnumerable<string> names) => names.Distinct(StringComparer.Ordinal).ToList() is var some && some.Contains("*") ? "*" : some.Count == 1 ? some[0] : string.Join('|', some.Select(static one => $"({one})"));

    static bool IsGeneric(string name) => name.Contains('`');

    static string Bare(string name) => IsGeneric(name) ? name[..name.IndexOf('`')] : name;

    static bool IsPlain(string name) => name.All(static c => char.IsLetterOrDigit(c) || c is '_' or '.' or '+' or '`');
}
