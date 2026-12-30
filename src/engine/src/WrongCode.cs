using System.Collections.ObjectModel;

namespace Proofmark;

/// <summary>
/// 틀린 코드 하나(#277): 제품에서 몇 메서드의 본문만 바꾼 실제 프로그램이다. 누가 부르든 그 메서드는 틀리다. 부르는 자리마다 다르게 하면, 준비 단계가 받아 둔 답과 견주기만 하는
/// 약한 property가 증명된다.
/// <list type="bullet">
/// <item><see cref="First"/>: property의 본문이 곧장 부르는 메서드. DB 설정이나 서비스 등록처럼 준비에만 쓰는 메서드는 온전하다.</item>
/// <item><see cref="Only"/>: 메서드 하나. 여럿을 함께 바꾸면 단언에 닿지 못하는 때 쓴다.</item>
/// <item><see cref="All"/>: 모든 메서드. 픽스처가 받아 둔 답을 보거나, 패키지가 불러 주는 메서드(비교자, 처리기, 모델 설정)를 보는 property에 쓴다.</item>
/// </list>
/// 가진 것을 놓는 메서드(<see cref="IsEnd"/>)는 어느 것에도 들지 않는다. 파일을 닫지 않고 서버를 멈추지 않은 채로 다음 틀린 코드를 돌리면, 맞는 property가 그것에 걸려 증명을 잃는다. 그런 메서드가
/// 하는 일을 보는 property가 있으므로, 다른 것을 모두 통과한 것에 맨 나중에 더해 본다(<see cref="With"/>). 그때도 사례 밖에서는 온전하다(<see cref="BodySwitch"/>).
/// 메서드는 제품 어셈블리의 이름과 MethodDef의 행으로 가리킨다. 같은 메서드들을 바꾼 것은 늘 같은 개체다.
/// </summary>
internal sealed class WrongCode
{
    static readonly Dictionary<string, WrongCode> Known = [with(StringComparer.Ordinal)];
    static readonly IReadOnlyDictionary<string, PlannedProduct> Products = StubPlan.Current?.Products ?? ReadOnlyDictionary<string, PlannedProduct>.Empty;
    static readonly Dictionary<string, HashSet<int>> Objects = Products.ToDictionary(static p => p.Key, static p => p.Value.Objects.ToHashSet(), StringComparer.Ordinal);
    static readonly Dictionary<string, HashSet<int>> Ends = Products.ToDictionary(static p => p.Key, static p => p.Value.Ends.ToHashSet(), StringComparer.Ordinal);
    static readonly ILookup<string, PlannedProperty> Planned = (StubPlan.Current?.Properties ?? []).Where(static p => p.Id is not null).ToLookup(static p => p.Id!, StringComparer.Ordinal);

    public static WrongCode All { get; } = Of([], isAll: true);

    public static WrongCode First { get; } = Of(CalledBy(StubPlan.Current?.Properties ?? []).Where(static at => !IsEnd(at)));

    readonly Dictionary<string, HashSet<int>> rows;

    WrongCode(Dictionary<string, HashSet<int>> rows, bool isAll) => (this.rows, IsAll) = (rows, isAll);

    /// <summary>놓는 메서드 말고는 모두 바꾼 것인가.</summary>
    public bool IsAll { get; }

    IEnumerable<(string Assembly, int Row)> Rows => rows.SelectMany(static r => r.Value.Select(row => (r.Key, row)));

    /// <summary>이 메서드가 바뀌었는가.</summary>
    public bool Has(string assembly, int row) => (rows.TryGetValue(assembly, out var some) && some.Contains(row)) || (IsAll && !IsEnd((assembly, row)));

    /// <summary>이것에 다른 메서드들을 더한 것.</summary>
    public WrongCode With(IEnumerable<(string Assembly, int Row)> more) => Of(Rows.Concat(more), IsAll);

    /// <summary>모두 바꾼 것. 이것이 놓는 메서드를 바꾸면 그것도 바꾼다.</summary>
    public WrongCode Whole => All.With(Rows.Where(IsEnd));

    /// <summary>이것에서 몇 메서드를 되살린 것.</summary>
    public WrongCode Without(Func<(string Assembly, int Row), bool> whole) => IsAll && Products.Count == 0 ? this : Of((IsAll ? Every.Concat(Rows) : Rows).Where(at => !whole(at)));

    /// <summary>메서드 하나만 바꾼 것.</summary>
    public static WrongCode Only((string Assembly, int Row) method) => Of([method]);

    /// <summary>가진 것을 놓는 메서드인가: 파일을 닫기, 서버를 멈추기.</summary>
    public static bool IsEnd((string Assembly, int Row) method) => Ends.TryGetValue(method.Assembly, out var some) && some.Contains(method.Row);

    /// <summary>값이 아니라 물건(서비스 모음, DB 문맥, 호스트)을 돌려주는 메서드인가.</summary>
    public static bool IsObject((string Assembly, int Row) method) => Objects.TryGetValue(method.Assembly, out var some) && some.Contains(method.Row);

    /// <summary>이 property의 본문이 곧장 부르는 메서드. 모르는 property면 없다.</summary>
    public static IEnumerable<(string Assembly, int Row)> CalledBy(string id) => CalledBy(Planned[id]);

    /// <summary>놓는 메서드 말고 모든 메서드. property들이 작은 제품의 메서드를 모두 부르면 <see cref="First"/>도 <see cref="All"/>이므로, 거기서도 몇 개를 되살릴 수 있어야 한다.</summary>
    static IEnumerable<(string Assembly, int Row)> Every => Products.SelectMany(static p => Enumerable.Range(1, p.Value.Methods).Select(row => (p.Key, row))).Where(static at => !IsEnd(at));

    static IEnumerable<(string Assembly, int Row)> CalledBy(IEnumerable<PlannedProperty> properties) => properties.SelectMany(static p => p.Calls.SelectMany(static c => c.Value.Select(row => (c.Key, row))));

    static WrongCode Of(IEnumerable<(string Assembly, int Row)> methods, bool isAll = false)
    {
        var known = methods.ToHashSet();
        isAll |= Products.Count > 0 && Products.All(p => Enumerable.Range(1, p.Value.Methods).All(row => known.Contains((p.Key, row)) || IsEnd((p.Key, row))));
        var rows = known.Where(at => !isAll || IsEnd(at)).GroupBy(static m => m.Assembly, static m => m.Row, StringComparer.Ordinal).ToDictionary(static g => g.Key, static g => g.ToHashSet(), StringComparer.Ordinal);
        var key = (isAll ? "*" : "") + string.Join(';', rows.OrderBy(static r => r.Key, StringComparer.Ordinal).Select(static r => r.Key + ":" + string.Join(',', r.Value.Order())));
        lock (Known) return Known.TryGetValue(key, out var same) ? same : Known[key] = new(rows, isAll);
    }
}
