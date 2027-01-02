using static Proofmark.Cli.Tests.FreshApp;
using static Proofmark.Cli.Tests.HandMade;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 엔진 stub을 하나도 거부하지 못한 property에만 더 돌리는 틀린 코드(#368)를 진짜 앱에서 본다. 세는 규칙은 <see cref="RejectionScrambledTests"/>가 본다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>결과는 <see cref="FreshVerdict.More"/>에 하나다. 이름은 scrambled이고, 돌리지 않았으면 비어 있다.</item>
/// </list>
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunScrambledTests
{
    const string Product = """
        using System.Collections.Generic;
        using System.Linq;

        namespace Sorting;

        public static class Sorter
        {
            public static List<int> Sorted(List<int> items) => [.. items.Order()];

            public static List<int> Listed(IEnumerable<int> items) => [.. items.Order()];

            public static int[] Arrayed(IEnumerable<int> items) => [.. items.Order()];

            public static void Sort(List<int> items) => items.Sort();

            public static void Sort(int[] items) => System.Array.Sort(items);
        }
        """;

    /// <summary>엔진 stub 둘과 scrambled에서 거부했는가. 엔진 stub은 이 제품에서 둘이 같은 답을 낸다. scrambled가 null이면 돌리지 않았다.</summary>
    sealed record Row(string Body, bool OnEngineStubs, bool? OnScrambled);

    /// <summary><paramref name="sort"/>는 뽑은 목록 <c>items</c>에서 정렬한 것 <c>sorted</c>를 만드는 문장이다.</summary>
    static Row Ascending(string sort, bool isInPlace) => new($"{sort} for (var i = 1; i < sorted.Count(); i++) Assert.IsLessThanOrEqualTo(sorted.ElementAt(i), sorted.ElementAt(i - 1));", isInPlace, isInPlace ? null : true);

    static Row Same(string sort, bool isInPlace) => new($"{sort} CollectionAssert.AreEquivalent(items, sorted.ToList());", !isInPlace, isInPlace ? true : null);

    const string InList = "List<int> sorted = [.. items]; Sorting.Sorter.Sort(sorted);", InArray = "int[] sorted = [.. items]; Sorting.Sorter.Sort(sorted);";

    static readonly Dictionary<string, Row> Rows = new(StringComparer.Ordinal)
    {
        ["returned list, ascending"] = Ascending("var sorted = Sorting.Sorter.Sorted(items);", isInPlace: false),
        ["returned list, same elements"] = Same("var sorted = Sorting.Sorter.Sorted(items);", isInPlace: false),
        // 받은 것의 형식과 돌려주는 형식이 다르다: 받은 것을 고쳐 돌려주는 구현이 여기서 떨어진다.
        ["list from any sequence, ascending"] = Ascending("var sorted = Sorting.Sorter.Listed(items);", isInPlace: false),
        ["list from any sequence, same elements"] = Same("var sorted = Sorting.Sorter.Listed(items);", isInPlace: false),
        ["array from any sequence, ascending"] = Ascending("var sorted = Sorting.Sorter.Arrayed(items);", isInPlace: false),
        ["array from any sequence, same elements"] = Same("var sorted = Sorting.Sorter.Arrayed(items);", isInPlace: false),
        ["list in place, ascending"] = Ascending(InList, isInPlace: true),
        ["list in place, same elements"] = Same(InList, isInPlace: true),
        // 배열은 길이를 바꿀 수 없다: 비우기만 하는 구현은 여기서 아무것도 바꾸지 못한다.
        ["array in place, ascending"] = Ascending(InArray, isInPlace: true),
        ["array in place, same elements"] = Same(InArray, isInPlace: true),
        ["does not look at the answer"] = new("_ = Sorting.Sorter.Sorted(items); Assert.IsLessThanOrEqualTo(12, items.Count);", false, false),
    };

    static readonly Lazy<FreshApp> App = new(() => new(TestFramework.MSTest, CodeOf(Rows.Select(static r => (r.Key, $"{Mark} public void P() => Prop.Check(d => {{ var items = d.Draw(Gen.List(Gen.Int(-50, 50), 0, 12)); {r.Value.Body} }});"))),
        added: new AddedAssembly("Sorting", TestApps.Compile("Sorting", Product), IsProduct: true)));

    static readonly Lazy<IReadOnlyList<FreshVerdict>> Verdicts = new(() => App.Value.Judge());

    [ClassCleanup]
    public static void Delete_the_app()
    {
        if (App.IsValueCreated) App.Value.Dispose();
    }

    public static IEnumerable<string> Names => Rows.Keys;

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void Only_a_property_that_rejected_no_engine_stub_is_asked_once_more(string id)
    {
        var (_, onEngineStubs, onScrambled) = Rows[id];
        var verdicts = Verdicts.Value;

        AssertVerdict(verdicts, id, onEngineStubs ? Expected.Rejected : Expected.Both(Unrejected.Passed));
        var more = verdicts.Single(v => v.Id == id).More;
        CollectionAssert.AreEqual(onScrambled is null ? (string[])[] : [Scrambled], more.Select(s => s.Stub).ToArray(), Shown(verdicts));
        if (onScrambled is { } rejected) Assert.AreEqual(rejected, more[0].IsRejected, $"{more[0].Why} ({more[0].Text})");
    }
}
