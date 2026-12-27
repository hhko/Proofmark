using System.Globalization;

namespace Proofmark;

/// <summary>
/// 시제품: 틀린 코드 하나. 제품에서 몇 메서드의 본문만 바꾼 실제 프로그램이다. 누가 부르든 그 메서드는 틀리다: 부르는 자리마다 다르게 하면, 준비 단계가 받아 둔 답과
/// 견주기만 하는 약한 테스트가 증명된다.
/// <list type="bullet">
/// <item><see cref="First"/>: property의 본문이 곧장 부르는 메서드. DB 설정이나 DI 등록처럼 준비에만 쓰는 메서드는 온전하다.</item>
/// <item><see cref="Only"/>: 메서드 하나. 여럿을 함께 비우면 단언에 닿지 못하는 때 쓴다.</item>
/// <item><see cref="All"/>: 모든 메서드. 픽스처가 받아 둔 답을 보거나, 패키지가 불러 주는 메서드(비교자, 처리기, 모델 설정)를 보는 property에 쓴다.</item>
/// </list>
/// </summary>
internal sealed class Mutant
{
    static readonly Dictionary<string, Mutant> Known = [with(StringComparer.Ordinal)];
    static readonly Dictionary<string, Dictionary<string, HashSet<int>>> Lists = [with(StringComparer.Ordinal)];
    static readonly Dictionary<string, HashSet<int>> Objects = [with(StringComparer.Ordinal)];

    /// <summary>제품 어셈블리마다 메서드의 수(MethodDef의 행).</summary>
    public static Dictionary<string, int> Counts { get; } = [with(StringComparer.Ordinal)];

    public static Mutant All { get; } = new("*", null);

    public static Mutant First { get; } = Read();

    readonly IReadOnlyDictionary<string, HashSet<int>>? rows;

    Mutant(string key, IReadOnlyDictionary<string, HashSet<int>>? rows) => (Key, this.rows) = (key, rows);

    public string Key { get; }

    public bool Has(string assembly, int row) => rows is null || (rows.TryGetValue(assembly, out var some) && some.Contains(row));

    /// <summary>이것에 다른 메서드들을 더한 것.</summary>
    public Mutant With(IEnumerable<(string Assembly, int Row)> more)
    {
        if (rows is null) return this;
        Dictionary<string, HashSet<int>> all = [with(StringComparer.Ordinal)];
        foreach (var (assembly, some) in rows) all[assembly] = [.. some];
        foreach (var (assembly, row) in more) (all.TryGetValue(assembly, out var some) ? some : all[assembly] = []).Add(row);
        return Of(all);
    }

    /// <summary>값이 아니라 물건(서비스 모음, DB 문맥, 호스트)을 돌려주는 메서드인가.</summary>
    public static bool IsObject(string assembly, int row) => Objects.TryGetValue(assembly, out var some) && some.Contains(row);

    /// <summary>이 property의 본문이 곧장 부르는 메서드. 모르는 property면 없다.</summary>
    public static IEnumerable<(string Assembly, int Row)> RowsOf(string id) =>
        Lists.TryGetValue(id, out var own) ? own.SelectMany(static o => o.Value.Select(row => (o.Key, row))) : [];

    /// <summary>메서드 하나만 비운 것.</summary>
    public static Mutant Only(string assembly, int row) => Of(new(StringComparer.Ordinal) { [assembly] = [row] });

    /// <summary>이것에서 몇 메서드를 되살린 것.</summary>
    public Mutant Without(Func<string, int, bool> whole) =>
        rows is null ? this : Of(rows.ToDictionary(static r => r.Key, r => r.Value.Where(row => !whole(r.Key, row)).ToHashSet(), StringComparer.Ordinal));

    static Mutant Of(Dictionary<string, HashSet<int>> rows)
    {
        if (Counts.Count > 0 && Counts.All(c => rows.TryGetValue(c.Key, out var some) && some.Count >= c.Value)) return All;
        var key = string.Join(';', rows.Where(static r => r.Value.Count > 0).OrderBy(static r => r.Key, StringComparer.Ordinal).Select(static r => r.Key + ":" + string.Join(',', r.Value.Order())));
        lock (Known) return Known.TryGetValue(key, out var same) ? same : Known[key] = new(key, rows);
    }

    /// <summary>CLI가 목록 옆에 적은 것. 줄은 "어셈블리 탭 =메서드 수"나 "어셈블리 탭 !행,행"(물건을 돌려주는 메서드)이나 "어셈블리 탭 행,행 탭 ID"다.</summary>
    static Mutant Read()
    {
        Dictionary<string, HashSet<int>> all = [with(StringComparer.Ordinal)];
        if (RunVariables.Get(ResultFormat.StubOnlyVariable) is { Length: > 0 } list && Path.ChangeExtension(list, ".faces") is var file && File.Exists(file))
            foreach (var line in File.ReadLines(file))
            {
                var parts = line.Split('\t');
                if (parts[1] is ['=', .. var count])
                {
                    Counts[parts[0]] = int.Parse(count, CultureInfo.InvariantCulture);
                    continue;
                }

                if (parts[1] is ['!', .. var objects])
                {
                    Objects[parts[0]] = [.. objects.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(static r => int.Parse(r, CultureInfo.InvariantCulture))];
                    continue;
                }

                if (!Lists.TryGetValue(parts[2], out var own)) Lists[parts[2]] = own = [with(StringComparer.Ordinal)];
                if (parts[1].Length == 0) continue;
                HashSet<int> some = [.. parts[1].Split(',').Select(static r => int.Parse(r, CultureInfo.InvariantCulture))];
                own[parts[0]] = some;
                if (all.TryGetValue(parts[0], out var before)) before.UnionWith(some);
                else all[parts[0]] = [.. some];
            }

        return Of(all);
    }
}
