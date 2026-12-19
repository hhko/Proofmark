// idea: reference/copyleft/hypothesis
// 선택 기록을 줄이는 방식은 ADR 0003과 그 실험의 설계 노트(src/engine/experiments/archive/choice-sequence-shrink/README.md 2~4절)만 보고
// 새로 썼다. 실험 코드는 참고만 했고 옮기지 않았다. 원본 소스는 열지 않았다. 원본과의 비교는 CaseShrinker.similarity.md에 남긴다.
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Proofmark.Choices;

/// <summary>축소 후보 하나를 돌린 결과.</summary>
internal enum TrialOutcome
{
    /// <summary>처음 실패와 같은 실패다.</summary>
    Kept,

    /// <summary>통과했거나, 다른 실패이거나, 기록이 모자란 것 말고 다른 이유로 버려졌다.</summary>
    Lost,

    /// <summary>기록이 모자라 버려졌다. 앞의 선택이 뒤에서 읽을 개수를 정한다는 신호다.</summary>
    RanOut,
}

/// <summary>Draw 하나가 읽은 구간 [Start, End), 그 깊이(바깥 Draw가 0), 그 Draw가 낸 값의 형식.</summary>
internal readonly record struct Region(int Start, int End, int Depth, Type? Kind)
{
    public int Length => End - Start;
}

/// <summary>사례 하나가 주 갈래에서 실제로 읽은 선택과 구간. 구간은 닫힌 순서(안쪽이 먼저)다.</summary>
internal sealed class Trial(ulong[] values, Region[] regions)
{
    public ulong[] Values { get; } = values;

    public Region[] Regions { get; } = regions;
}

/// <summary>선택 순서의 크기 순서(설계 노트 2절): 짧은 쪽이 작고, 길이가 같으면 앞에서 처음 다른 값이 작은 쪽이 작다.</summary>
internal static class Shortlex
{
    public static int Compare(ulong[] a, ulong[] b) => a.Length != b.Length ? a.Length.CompareTo(b.Length) : a.AsSpan().SequenceCompareTo(b);
}

/// <summary>
/// 실패한 사례의 선택 기록을 줄인다(`ADR 0003`). 후보 순서를 하나씩 내고(<see cref="TryNext"/>), 부른 쪽이 그것을 재생해 결과를 알리면
/// (<see cref="Offer"/>) 처음 실패와 같은 실패이면서 실제로 읽은 기록이 더 작을 때만 받아들인다. 엔진이 본문을 직접 부르지 않으므로 동기와
/// async 실행이 같은 축소기를 쓰고, 부른 쪽이 후보 사이에서 멈출 수 있다(취소).
/// 한 바퀴는 구조를 덜어 내는 단계(구간 지우기, 연달은 선택 지우기, 구간 비우기, 안쪽 구간 끌어올리기)와 값을 낮추는 단계(하나씩 낮추기, 형제 정렬)다.
/// 그 바퀴에서 기록이 짧아졌으면 다시 돈다. 길이가 그대로면 둘씩 함께 움직이는 단계(같은 값 함께 낮추기, 둘 함께 낮추기, 앞에서 뒤로 옮기기)를
/// 더 돈다. 한 바퀴 내내 받아들인 후보가 없으면 끝난다. 크기 순서는 잘 정렬되어 있으므로 반드시 끝나고, <see cref="Limit"/>가 걸린 시간을 묶는다.
/// 같은 기록에서 시작하면 내는 후보의 순서가 언제나 같다. 해시 순서, 시각, 스레드를 보지 않는다.
/// </summary>
internal sealed class CaseShrinker
{
    /// <summary>
    /// 축소가 돌릴 수 있는 후보의 수. 넘으면 그때까지 줄인 사례로 끝난다. 크기 순서만으로도 끝나지만, 길고 줄지 않는 기록에서 짝마다 도는
    /// 단계는 후보가 길이의 제곱만큼 늘어 걸린 시간을 묶지 못한다. 값은 가설이다: 축소 과제 벤치마크(13과제, seed 100개, #54 구현 커밋)에서
    /// 한 실행이 처음 실패 뒤에 부른 property 횟수의 최댓값 2078(bound5)의 약 10배다. 축소 비용 기준(shrink.cost)을 잴 때 다시 본다.
    /// </summary>
    public const int Limit = 20_000;

    /// <summary>연달은 선택을 지우는 길이(설계 노트 4절의 2번 패스).</summary>
    static readonly int[] RunLengths = [8, 4, 2, 1];

    /// <summary>돌려 본 기록의 결과. 열쇠는 기록의 해시라서 기록이 길어도 후보마다 고정 크기만 남는다(<see cref="KeyOf"/>).</summary>
    readonly Dictionary<UInt128, TrialOutcome> tried = [];
    readonly IEnumerator<ulong[]> plan;
    ulong[]? pending;
    int improvements;

    // 마지막으로 내놓은(또는 이미 돌려 본) 후보의 결과. 패스가 다음 후보를 정할 때 본다.
    bool kept;
    bool ranOut;
    Trial? last;

    public CaseShrinker(Trial start, int limit = Limit)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        Best = start;
        Cap = limit;
        tried[KeyOf(start.Values)] = TrialOutcome.Kept;
        plan = Plan().GetEnumerator();
    }

    /// <summary>지금까지 받아들인 가장 작은 실패.</summary>
    public Trial Best { get; private set; }

    /// <summary>지금까지 내놓은 후보의 수.</summary>
    public int Runs { get; private set; }

    /// <summary>다음 후보. 없거나 <see cref="Limit"/>에 닿았으면 false다. 후보를 받았으면 돌린 뒤 <see cref="Offer"/>로 알린다.</summary>
    public bool TryNext([NotNullWhen(true)] out ulong[]? candidate)
    {
        candidate = null;
        if (Runs >= Cap)
        {
            // 상한에서 멈춘 것인지, 마침 거기서 끝난 것인지: 낼 후보가 더 있었으면 멈춘 것이다. 후보를 만들 뿐 돌리지 않는다.
            Capped = Capped || plan.MoveNext();
            return false;
        }

        if (!plan.MoveNext()) return false;
        candidate = pending = plan.Current;
        Runs++;
        return true;
    }

    /// <summary>낼 후보가 남았는데 <see cref="Limit"/>에 닿아 멈췄다. 보인 반례가 가장 작지 않을 수 있다.</summary>
    public bool Capped { get; private set; }

    /// <summary>이 축소기의 후보 상한.</summary>
    public int Cap { get; }

    /// <summary>
    /// 마지막 후보를 돌린 결과. 같은 실패이고 실제로 읽은 기록이 지금보다 작으면 받아들이고 true를 돌려준다. 읽은 기록이 후보보다 짧거나
    /// 값이 상한에 잘렸어도 읽은 쪽이 사례다.
    /// </summary>
    public bool Offer(TrialOutcome outcome, Trial trial)
    {
        ArgumentNullException.ThrowIfNull(trial);
        if (pending is null) throw new InvalidOperationException("Offer follows a candidate from TryNext.");
        tried[KeyOf(pending)] = outcome;
        tried.TryAdd(KeyOf(trial.Values), outcome);
        pending = null;
        last = trial;
        ranOut = outcome == TrialOutcome.RanOut;
        kept = outcome == TrialOutcome.Kept && Shortlex.Compare(trial.Values, Best.Values) < 0;
        if (kept)
        {
            Best = trial;
            improvements++;
        }

        return kept;
    }

    /// <summary>
    /// 후보를 돌려 볼 만한가: 지금보다 작고 아직 돌려 보지 않았다. 아니면 돌리지 않고, 앞에서 본 결과가 있으면 그것을 마지막 결과로 둔다.
    /// </summary>
    bool Worth(ulong[] candidate)
    {
        kept = false;
        ranOut = false;
        last = null;
        if (Shortlex.Compare(candidate, Best.Values) >= 0) return false;
        if (tried.TryGetValue(KeyOf(candidate), out var before))
        {
            ranOut = before == TrialOutcome.RanOut;
            return false;
        }

        return true;
    }

    IEnumerable<ulong[]> Plan()
    {
        while (true)
        {
            var mark = improvements;
            var length = Best.Values.Length;
            foreach (var candidate in RemoveRanges().Concat(RemoveRuns()).Concat(ClearRanges()).Concat(LiftNested()).Concat(LowerEach()).Concat(OrderSiblings()))
                yield return candidate;
            if (Best.Values.Length < length) continue;

            foreach (var candidate in LowerEqual().Concat(LowerTogether()).Concat(MoveBetween()))
                yield return candidate;
            if (improvements == mark) yield break;
        }
    }

    // ---- 구조를 덜어 낸다 ----

    /// <summary>Draw 하나의 구간을 통째로 지운다. 긴 구간부터.</summary>
    IEnumerable<ulong[]> RemoveRanges()
    {
        for (var skipped = 0; ;)
        {
            var order = ByInterval(Best.Regions).OrderByDescending(r => r.Length).ThenBy(r => r.Start).ToList();
            if (skipped >= order.Count) yield break;
            foreach (var candidate in Remove(order[skipped].Start, order[skipped].End)) yield return candidate;
            if (!kept) skipped++;
        }
    }

    /// <summary>구조와 관계없이 연달은 선택 몇 개를 지운다. 이웃한 Draw 여럿이 한 단위일 때(줄 하나가 값 둘) 필요하다.</summary>
    IEnumerable<ulong[]> RemoveRuns()
    {
        foreach (var size in RunLengths)
        {
            for (var at = 0; at + size <= Best.Values.Length;)
            {
                foreach (var candidate in Remove(at, at + size)) yield return candidate;
                if (!kept) at++;
            }
        }
    }

    /// <summary>
    /// [start, end)를 지운다. 지운 후보가 기록이 모자라 버려졌으면, 앞에서 읽은 개수가 뒤를 정한 것일 수 있으므로 앞의 선택 하나를 1 낮춰 다시
    /// 본다. 낮춰 볼 선택은 그것만으로 Draw 하나인 것(개수를 뽑는 정수의 모양)이고, 지울 곳을 감싼 가장 안쪽 구간보다 깊지 않은 것이다. 앞에서부터 본다.
    /// </summary>
    IEnumerable<ulong[]> Remove(int start, int end)
    {
        kept = false;
        var cut = Cut(Best.Values, start, end);
        if (Worth(cut)) yield return cut;
        if (kept || !ranOut) yield break;

        var basis = Best;
        var depth = basis.Regions.Where(r => r.Start <= start && end <= r.End).Select(r => r.Depth).DefaultIfEmpty(0).Max();
        var counts = basis.Regions.Where(r => r.Length == 1 && r.End <= start && r.Depth <= depth && basis.Values[r.Start] > 0)
            .Select(r => r.Start).Distinct().Order().ToList();
        foreach (var at in counts)
        {
            var adjusted = (ulong[])cut.Clone();
            adjusted[at]--;
            if (Worth(adjusted)) yield return adjusted;
            if (kept) yield break;
        }

        kept = false;
    }

    /// <summary>
    /// 구간의 선택을 모두 0으로 바꾼다. 바깥 구간부터. 0으로 바꾼 구간을 Draw가 더 적게 읽었으면, 남은 0이 뒤의 Draw에 밀려 들어가지 않게
    /// 실제로 읽은 길이만큼의 0으로 다시 본다.
    /// </summary>
    IEnumerable<ulong[]> ClearRanges()
    {
        for (var index = Best.Regions.Length - 1; index >= 0; index--)
        {
            if (index >= Best.Regions.Length) continue;
            var region = Best.Regions[index];
            if (region.Length == 0 || Best.Values.AsSpan(region.Start, region.Length).IndexOfAnyExcept(0UL) < 0) continue;

            var zeros = Splice(Best.Values, region.Start, region.End, new ulong[region.Length]);
            if (Worth(zeros)) yield return zeros;
            if (kept || last is null) continue;

            var read = last.Regions.FirstOrDefault(r => r.Start == region.Start && r.Depth == region.Depth && r.Kind == region.Kind && r.Length > 0);
            if (read.Length > 0 && read.Length < region.Length)
            {
                var shorter = Splice(Best.Values, region.Start, region.End, new ulong[read.Length]);
                if (Worth(shorter)) yield return shorter;
            }
        }
    }

    /// <summary>
    /// 구간을 그 안의 같은 형식의 더 짧은 구간으로 바꾼다(식을 그 부분식으로, 트리를 그 하위 트리로, 다시 뽑은 Where를 마지막 뽑기로). 바깥 구간부터,
    /// 안쪽은 짧은 것부터 본다.
    /// </summary>
    IEnumerable<ulong[]> LiftNested()
    {
        for (var index = Best.Regions.Length - 1; index >= 0; index--)
        {
            var lifted = false;
            if (index < Best.Regions.Length && Best.Regions[index] is { Kind: not null, Length: > 1 } outer)
            {
                foreach (var inner in Inside(Best.Regions, index).Where(r => r.Kind == outer.Kind && r.Length > 0 && r.Length < outer.Length)
                    .OrderBy(r => r.Length).ThenBy(r => r.Start).ToList())
                {
                    var candidate = Splice(Best.Values, outer.Start, outer.End, Best.Values.AsSpan(inner.Start, inner.Length));
                    if (Worth(candidate)) yield return candidate;
                    if (kept)
                    {
                        lifted = true;
                        break;
                    }
                }
            }

            // 받아들였으면 바뀐 기록에서 같은 자리를 다시 본다.
            if (lifted) index++;
        }
    }

    // ---- 값을 낮춘다 ----

    /// <summary>선택을 하나씩 실패가 남는 가장 작은 값까지 낮춘다.</summary>
    IEnumerable<ulong[]> LowerEach()
    {
        for (var at = 0; at < Best.Values.Length; at++)
        {
            var position = at;
            foreach (var candidate in LowestKept(x => position < Best.Values.Length ? With(Best.Values, x, position) : null, Best.Values[at], probe: false))
                yield return candidate;
        }
    }

    /// <summary>같은 구간 아래 같은 형식의 형제 구간들을 크기 순서로 정렬한다. 작은 것이 앞에 오는 기록이 더 작다.</summary>
    IEnumerable<ulong[]> OrderSiblings()
    {
        for (var group = 0; ; group++)
        {
            var groups = SiblingGroups(Best.Regions);
            if (group >= groups.Count) yield break;
            var members = groups[group];
            var values = Best.Values;
            var pieces = members.Select(r => values[r.Start..r.End]).Order(Comparer<ulong[]>.Create(Shortlex.Compare)).ToList();
            List<ulong> sorted = [.. values.AsSpan(0, members[0].Start)];
            for (var i = 0; i < members.Count; i++)
            {
                sorted.AddRange(pieces[i]);
                sorted.AddRange(values.AsSpan(members[i].End, (i + 1 < members.Count ? members[i + 1].Start : values.Length) - members[i].End));
            }

            ulong[] candidate = [.. sorted];
            if (Worth(candidate)) yield return candidate;
        }
    }

    // ---- 둘 이상을 함께 움직인다 ----

    /// <summary>같은 값을 가진 선택들을 함께 낮춘다(같은 원소가 둘 있어야 실패하는 경우).</summary>
    IEnumerable<ulong[]> LowerEqual()
    {
        var groups = Best.Values.Index().Where(p => p.Item > 0).GroupBy(p => p.Item, p => p.Index).Where(g => g.Count() > 1).Select(g => g.ToArray()).ToList();
        foreach (var positions in groups)
        {
            var value = Best.Values[positions[0]];
            foreach (var candidate in LowestKept(x => positions.All(p => p < Best.Values.Length && Best.Values[p] == Best.Values[positions[0]]) ? With(Best.Values, x, positions) : null, value, probe: false))
                yield return candidate;
        }
    }

    /// <summary>두 선택을 같은 양만큼 함께 낮춘다(두 값의 차가 실패의 조건인 경우).</summary>
    IEnumerable<ulong[]> LowerTogether()
    {
        foreach (var (first, second) in Pairs())
        {
            if (second >= Best.Values.Length) continue;
            var (a, b) = (Best.Values[first], Best.Values[second]);
            var common = Math.Min(a, b);
            if (common == 0) continue;
            foreach (var candidate in LowestKept(left => Lowered(first, second, a, b, common - left), common, probe: true)) yield return candidate;
        }
    }

    /// <summary>처음 값이 a, b였던 두 자리를 함께 drop만큼 낮춘 후보. 그 사이 다른 후보로 두 자리가 바뀌었으면 null.</summary>
    ulong[]? Lowered(int first, int second, ulong a, ulong b, ulong drop)
    {
        if (second >= Best.Values.Length) return null;
        var values = (ulong[])Best.Values.Clone();
        // 받아들인 후보는 두 자리를 같은 양만큼 낮췄으므로 차가 그대로다. 그것만 이어 간다.
        if (a - values[first] != b - values[second] || values[first] > a) return null;
        values[first] = a - drop;
        values[second] = b - drop;
        return values;
    }

    /// <summary>앞 선택의 값을 뒤 선택으로 옮긴다(합이 실패의 조건인 경우). 앞을 0까지 비우는 것부터 본다.</summary>
    IEnumerable<ulong[]> MoveBetween()
    {
        foreach (var (first, second) in Pairs())
        {
            if (second >= Best.Values.Length) continue;
            var (a, b) = (Best.Values[first], Best.Values[second]);
            if (a == 0 || ulong.MaxValue - b < a) continue;
            foreach (var candidate in LowestKept(left => Moved(first, second, a, b, a - left), a, probe: true)) yield return candidate;
        }
    }

    /// <summary>처음 값이 a, b였던 두 자리에서 앞을 amount만큼 낮추고 뒤를 그만큼 높인 후보. 그 사이 두 자리의 합이 바뀌었으면 null.</summary>
    ulong[]? Moved(int first, int second, ulong a, ulong b, ulong amount)
    {
        if (second >= Best.Values.Length) return null;
        var values = (ulong[])Best.Values.Clone();
        if (values[first] > a || values[first] + values[second] != a + b) return null;
        values[first] = a - amount;
        values[second] = b + amount;
        return values;
    }

    /// <summary>앞뒤 두 자리의 짝. 가까운 짝부터. 길이는 시작할 때의 것이고, 그 뒤 기록이 짧아지면 패스가 넘는 짝을 건너뛴다.</summary>
    IEnumerable<(int First, int Second)> Pairs()
    {
        var n = Best.Values.Length;
        for (var gap = 1; gap < n; gap++)
        {
            for (var first = 0; first + gap < n; first++) yield return (first, first + gap);
        }
    }

    // ---- 도구 ----

    /// <summary>
    /// <paramref name="make"/>(x)로 x를 <paramref name="from"/>보다 낮춰 실패가 남는 가장 작은 x를 찾는다. 0을 먼저 보고, 안 되면 그 사이를
    /// 반씩 나눠 찾는다(설계 노트 4절의 5번 패스). <paramref name="probe"/>면 나누기 전에 한 칸 아래를 보고, 한 칸도 내려가지 못하면 그만둔다.
    /// 짝마다 도는 패스가 가망 없는 짝에 후보 둘만 쓰게 하는 것이다. make가 null이면 기록이 바뀌어 더 볼 것이 없다는 뜻이다.
    /// </summary>
    IEnumerable<ulong[]> LowestKept(Func<ulong, ulong[]?> make, ulong from, bool probe)
    {
        kept = false;
        if (from == 0) yield break;
        if (make(0) is not { } zero) yield break;
        if (Worth(zero)) yield return zero;
        if (kept || from == 1) yield break;

        var held = from;
        if (probe)
        {
            if (make(from - 1) is not { } step) yield break;
            if (Worth(step)) yield return step;
            if (!kept) yield break;
            held = from - 1;
        }

        ulong lost = 0;
        while (held - lost > 1)
        {
            var middle = lost + (held - lost) / 2;
            if (make(middle) is not { } candidate) yield break;
            if (Worth(candidate)) yield return candidate;
            if (kept) held = middle;
            else lost = middle;
        }
    }

    static ulong[] With(ulong[] values, ulong value, params ReadOnlySpan<int> positions)
    {
        var copy = (ulong[])values.Clone();
        foreach (var position in positions) copy[position] = value;
        return copy;
    }

    static ulong[] Cut(ulong[] values, int start, int end) => [.. values.AsSpan(0, start), .. values.AsSpan(end)];

    static ulong[] Splice(ulong[] values, int start, int end, ReadOnlySpan<ulong> replacement) =>
        [.. values.AsSpan(0, start), .. replacement, .. values.AsSpan(end)];

    /// <summary>길이가 있는 구간을 [Start, End)마다 하나씩, 처음 나온 순서로.</summary>
    static IEnumerable<Region> ByInterval(Region[] regions) => regions.Where(r => r.Length > 0).DistinctBy(r => (r.Start, r.End));

    /// <summary>구간 <paramref name="index"/> 안의 구간들. 닫힌 순서에서 한 구간의 안쪽은 그 바로 앞에 이어져 있고, 그보다 깊다.</summary>
    static IEnumerable<Region> Inside(Region[] regions, int index)
    {
        for (var i = index - 1; i >= 0 && regions[i].Depth > regions[index].Depth; i--) yield return regions[i];
    }

    /// <summary>같은 구간 바로 아래의 같은 형식인 형제 구간 묶음(둘 이상). 묶음 안은 앞에서부터, 묶음은 처음 나온 순서로.</summary>
    static List<List<Region>> SiblingGroups(Region[] regions)
    {
        // 닫힌 순서에서 구간을 감싼 구간은 그 뒤에 처음 나오는 더 얕은 구간이다.
        var parents = new int[regions.Length];
        Array.Fill(parents, -1);
        Stack<int> open = [];
        for (var i = 0; i < regions.Length; i++)
        {
            while (open.Count > 0 && regions[open.Peek()].Depth > regions[i].Depth) parents[open.Pop()] = i;
            open.Push(i);
        }

        return [.. regions.Index().Where(p => p.Item.Length > 0 && p.Item.Kind is not null)
            .GroupBy(p => (Parent: parents[p.Index], p.Item.Kind), p => p.Item)
            .Select(g => g.OrderBy(r => r.Start).ToList())
            .Where(g => g.Count > 1)];
    }

    /// <summary>
    /// 기록의 열쇠: 값의 바이트를 SHA-256으로 해시한 앞 16바이트. 해시가 겹치면 새 후보를 돌려 본 것으로 여겨 건너뛸 뿐이고, 받아들이는 것은
    /// 실제로 돌린 결과뿐이라 틀린 반례가 나오지 않는다. 같은 기록은 늘 같은 열쇠이고 다른 기록끼리 겹칠 확률은 무시할 만하므로, 바이트 순서가
    /// 다른 머신에서 열쇠 값이 달라도 돌리는 후보는 같다.
    /// </summary>
    static UInt128 KeyOf(ulong[] values) => BinaryPrimitives.ReadUInt128LittleEndian(SHA256.HashData(MemoryMarshal.AsBytes(values.AsSpan())));
}
