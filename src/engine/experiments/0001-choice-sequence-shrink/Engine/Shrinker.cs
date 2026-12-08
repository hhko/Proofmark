namespace Exp0001.Engine;

public enum Status { Overrun, Rejected, Pass, Fail }

/// <summary>선택 시퀀스 하나를 실행한 결과. Choices는 실제로 읽힌 만큼만 담는다.</summary>
public sealed record Run(ulong[] Choices, Span[] Spans, Status Status, object? Value);

/// <summary>shortlex: 짧은 쪽이 작고, 길이가 같으면 앞에서부터 처음 다른 값이 작은 쪽이 작다(설계 노트 2절).</summary>
public static class Shortlex
{
    public static int Compare(ReadOnlySpan<ulong> a, ReadOnlySpan<ulong> b) =>
        a.Length != b.Length ? a.Length.CompareTo(b.Length) : a.SequenceCompareTo(b);
}

/// <summary>
/// property 하나를 돌리는 실행기. test는 Source로 값을 만들고 판정한다:
/// true = 성립, false = 실패(반례), null = 전제 조건 불만족. 예외도 실패로 본다.
/// </summary>
public sealed class Runner(Func<Source, (bool? Holds, object? Value)> test)
{
    public long Calls { get; private set; }

    public Run Execute(Source s)
    {
        Calls++;
        try
        {
            var (holds, value) = test(s);
            var status = holds switch { null => Status.Rejected, true => Status.Pass, false => Status.Fail };
            return new Run(s.Choices, s.Spans, status, value);
        }
        catch (Overrun) { return new Run(s.Choices, [], Status.Overrun, null); }
        catch (Rejected) { return new Run(s.Choices, [], Status.Rejected, null); }
    }

    /// <summary>탐색: seed와 예제 번호로 난수원을 만들어 실패할 때까지 돌린다. 같은 seed면 같은 결과.</summary>
    public Run? Find(ulong seed, int maxExamples)
    {
        for (var i = 0; i < maxExamples; i++)
        {
            var run = Execute(Source.Random(new Rng(Rng.Mix(seed, (ulong)i))));
            if (run.Status == Status.Fail) return run;
        }
        return null;
    }
}

/// <summary>
/// 축소기. 모든 패스는 "후보 시퀀스를 만들고, 재생해서 여전히 실패하며 shortlex로 더 작으면 받아들인다"로 같다.
/// 싼 패스를 고정점까지 돌리고, 그래도 줄지 않으면 비싼 패스(쌍 단위)를 돌린다. 비싼 패스가 줄이면 다시 싼 패스로 간다.
/// </summary>
public sealed class Shrinker(Runner runner, Run initial, long budget)
{
    sealed class BudgetExceeded : Exception;

    readonly HashSet<string> seen = [];
    Run? lastAttempt;

    public Run Best { get; private set; } = initial;

    /// <summary>최종 결과를 처음 얻은 시점의 누적 호출 수(탐색 포함).</summary>
    public long CallsToBest { get; private set; } = runner.Calls;

    public bool BudgetHit { get; private set; }

    public Run Shrink()
    {
        try
        {
            while (true)
            {
                // 싼 패스는 최대 두 바퀴만 돌고 비싼 패스로 넘어간다. 한 번에 조금씩만 줄일 수 있는 경우(두 값의 차가 조건인 과제)에
                // 싼 패스만 수천 바퀴 돌며 한도를 다 쓰지 않게 한다(구현 일지 1).
                RunRounds(2, DeleteSpans, DeleteBlocks, ZeroSpans, ReplaceWithChild, MinimizeChoices, SortSiblings);
                var before = Best.Choices;
                LowerDuplicates();
                LowerPairs();
                MoveBetweenPairs();
                DeleteSpanAndDecrement();
                if (Shortlex.Compare(before, Best.Choices) == 0) break;
            }
        }
        catch (BudgetExceeded)
        {
            BudgetHit = true;
        }
        return Best;
    }

    void RunRounds(int maxRounds, params Action[] passes)
    {
        for (var round = 0; round < maxRounds; round++)
        {
            var before = Best.Choices;
            foreach (var pass in passes) pass();
            if (Shortlex.Compare(before, Best.Choices) == 0) return;
        }
    }

    /// <summary>후보를 재생해 보고, 실패를 유지하며 더 작으면 Best로 받아들인다.</summary>
    bool Consider(ulong[] candidate)
    {
        lastAttempt = null;
        if (Shortlex.Compare(candidate, Best.Choices) >= 0) return false;
        if (!seen.Add(string.Join(',', candidate))) return false;
        if (runner.Calls >= budget) throw new BudgetExceeded();
        var run = runner.Execute(Source.Replay(candidate));
        lastAttempt = run;
        if (run.Status != Status.Fail || Shortlex.Compare(run.Choices, Best.Choices) >= 0) return false;
        Best = run;
        CallsToBest = runner.Calls;
        return true;
    }

    // ---- 시퀀스 편집 도구 ----

    static ulong[] Remove(ulong[] xs, int start, int end) => [.. xs[..start], .. xs[end..]];

    static ulong[] Replace(ulong[] xs, int start, int end, ReadOnlySpan<ulong> with) => [.. xs[..start], .. with, .. xs[end..]];

    static ulong[] Set(ulong[] xs, int i, ulong v)
    {
        var c = (ulong[])xs.Clone();
        c[i] = v;
        return c;
    }

    List<Span> LabeledSpans() => [.. Best.Spans.Where(s => s.Label.Length > 0 && s.End > s.Start)];

    // ---- 싼 패스 ----

    /// <summary>1. 구간 삭제: 기록된 구간을 통째로 지운다. 큰 구간부터.</summary>
    void DeleteSpans()
    {
        for (var k = 0; ; )
        {
            var spans = LabeledSpans().OrderByDescending(s => s.Length).ThenBy(s => s.Start).ToList();
            if (k >= spans.Count) return;
            if (!Consider(Remove(Best.Choices, spans[k].Start, spans[k].End))) k++;
        }
    }

    /// <summary>2. 연속 삭제: 구조와 무관하게 연속한 선택 n개(8, 4, 2, 1)를 지운다.</summary>
    void DeleteBlocks()
    {
        foreach (var n in (int[])[8, 4, 2, 1])
            for (var i = 0; i + n <= Best.Choices.Length; )
                if (!Consider(Remove(Best.Choices, i, i + n))) i++;
    }

    /// <summary>3. 구간을 0으로: 같은 길이의 0으로 바꾸고, 실제로 덜 읽혔으면 그 길이로 다시 시도한다.</summary>
    void ZeroSpans()
    {
        for (var k = 0; ; k++)
        {
            var spans = Best.Spans;
            if (k >= spans.Length) return;
            var sp = spans[k];
            if (sp.Label.Length == 0 || sp.End <= sp.Start) continue;
            if (Best.Choices.AsSpan(sp.Start, sp.Length).IndexOfAnyExcept(0UL) < 0) continue;
            if (Consider(Replace(Best.Choices, sp.Start, sp.End, new ulong[sp.Length]))) continue;
            if (lastAttempt is { } a && k < a.Spans.Length && a.Spans[k].Start == sp.Start && a.Spans[k].End > sp.Start && a.Spans[k].Length < sp.Length)
                Consider(Replace(Best.Choices, sp.Start, sp.End, new ulong[a.Spans[k].Length]));
        }
    }

    /// <summary>4. 구간을 같은 이름의 하위 구간으로 바꾼다(트리를 하위 트리로). 짧은 하위 구간부터.</summary>
    void ReplaceWithChild()
    {
        for (var k = 0; ; )
        {
            var spans = Best.Spans;
            if (k >= spans.Length) return;
            var sp = spans[k];
            var improved = false;
            if (sp.Label.Length > 0)
            {
                var children = spans.Where((d, i) => i > k && d.Label == sp.Label && d.Start >= sp.Start && d.End <= sp.End && d.Depth > sp.Depth)
                    .OrderBy(d => d.Length).ToList();
                foreach (var d in children)
                    if (Consider(Replace(Best.Choices, sp.Start, sp.End, Best.Choices.AsSpan(d.Start, d.Length)))) { improved = true; break; }
            }
            if (!improved) k++;
        }
    }

    /// <summary>5. 값 낮추기: 선택 하나를 0부터 시도하고, 안 되면 이분 탐색으로 실패가 유지되는 가장 작은 값을 찾는다.</summary>
    void MinimizeChoices()
    {
        for (var i = 0; i < Best.Choices.Length; i++)
        {
            var v = Best.Choices[i];
            if (v == 0 || Consider(Set(Best.Choices, i, 0))) continue;
            ulong lo = 0, hi = v; // lo: 실패 유지 안 됨, hi: 유지됨
            while (lo + 1 < hi && i < Best.Choices.Length)
            {
                var mid = lo + (hi - lo) / 2;
                if (Consider(Set(Best.Choices, i, mid))) hi = mid; else lo = mid;
            }
        }
    }

    /// <summary>8. 정렬: 같은 부모 아래 같은 이름의 형제 구간들을 shortlex 순으로 정렬한다(정규화).</summary>
    void SortSiblings()
    {
        var groups = LabeledSpans().GroupBy(s => (s.Parent, s.Label)).Where(g => g.Count() > 1).Select(g => g.OrderBy(s => s.Start).ToList()).ToList();
        foreach (var group in groups)
        {
            var xs = Best.Choices;
            if (group[^1].End > xs.Length) continue;
            var sorted = group.Select(s => xs[s.Start..s.End]).OrderBy(c => c, Comparer<ulong[]>.Create((a, b) => Shortlex.Compare(a, b))).ToList();
            var result = new List<ulong>(xs[..group[0].Start]);
            for (var j = 0; j < group.Count; j++)
            {
                result.AddRange(sorted[j]);
                var gapEnd = j + 1 < group.Count ? group[j + 1].Start : xs.Length;
                result.AddRange(xs[group[j].End..gapEnd]);
            }
            Consider([.. result]);
        }
    }

    // ---- 비싼 패스 ----

    /// <summary>6. 같은 값 함께 낮추기: 같은 값을 가진 선택들을 함께 0으로, 안 되면 이분 탐색으로 함께 낮춘다.</summary>
    void LowerDuplicates()
    {
        var groups = Best.Choices.Select((v, i) => (v, i)).Where(x => x.v > 0).GroupBy(x => x.v).Where(g => g.Count() > 1)
            .Select(g => g.Select(x => x.i).ToArray()).ToList();
        foreach (var idx in groups)
        {
            var baseSeq = Best.Choices;
            if (idx[^1] >= baseSeq.Length) continue;
            var v = baseSeq[idx[0]];
            ulong[] With(ulong x)
            {
                var c = (ulong[])baseSeq.Clone();
                foreach (var i in idx) c[i] = x;
                return c;
            }
            if (Consider(With(0))) continue;
            ulong lo = 0, hi = v;
            while (lo + 1 < hi)
            {
                var mid = lo + (hi - lo) / 2;
                if (Consider(With(mid))) hi = mid; else lo = mid;
            }
        }
    }

    IEnumerable<(int I, int J)> Pairs()
    {
        var n = Best.Choices.Length;
        for (var i = 0; i < n; i++)
            for (var j = i + 1; j < n && j <= i + 16; j++)
                yield return (i, j);
    }

    /// <summary>6'. 두 선택을 같은 양만큼 함께 낮춘다(두 값의 차가 조건인 과제).</summary>
    void LowerPairs()
    {
        foreach (var (i, j) in Pairs().ToList())
        {
            var b = Best.Choices;
            if (j >= b.Length || b[i] == 0 || b[j] == 0) continue;
            var m = Math.Min(b[i], b[j]);
            ulong[] With(ulong d)
            {
                var c = (ulong[])b.Clone();
                c[i] -= d;
                c[j] -= d;
                return c;
            }
            if (Consider(With(m))) continue;
            ulong lo = 0, hi = m; // lo: 유지됨(0은 현재), hi: 유지 안 됨
            while (lo + 1 < hi)
            {
                var mid = lo + (hi - lo) / 2;
                if (Consider(With(mid))) lo = mid; else hi = mid;
            }
        }
    }

    /// <summary>7. 짝 옮기기: 앞의 값을 줄이고 뒤의 값을 같은 양만큼 늘린다(합이 조건인 과제).</summary>
    void MoveBetweenPairs()
    {
        foreach (var (i, j) in Pairs().ToList())
        {
            var b = Best.Choices;
            if (j >= b.Length || b[i] == 0) continue;
            var m = b[i];
            if (ulong.MaxValue - b[j] < m) continue;
            ulong[] With(ulong d)
            {
                var c = (ulong[])b.Clone();
                c[i] -= d;
                c[j] += d;
                return c;
            }
            if (Consider(With(m))) continue;
            ulong lo = 0, hi = m;
            while (lo + 1 < hi)
            {
                var mid = lo + (hi - lo) / 2;
                if (Consider(With(mid))) lo = mid; else hi = mid;
            }
        }
    }

    /// <summary>
    /// 1'. 구간을 지우면서 그 앞의 선택 하나를 1 낮춘다(길이를 먼저 뽑는 bind 생성기).
    /// 앞의 선택 후보는 지울 구간의 형제 구간 밖에 있고 같은 부모 안에 있는 것만 본다.
    /// </summary>
    void DeleteSpanAndDecrement()
    {
        for (var k = 0; ; )
        {
            var spans = LabeledSpans();
            if (k >= spans.Count) return;
            var sp = spans[k];
            var siblings = spans.Where(s => s.Parent == sp.Parent && s.Label == sp.Label).ToList();
            var parentStart = sp.Parent >= 0 && sp.Parent < Best.Spans.Length ? Best.Spans[sp.Parent].Start : 0;
            var improved = false;
            for (var j = sp.Start - 1; j >= parentStart && !improved; j--)
            {
                if (Best.Choices[j] == 0 || siblings.Any(s => s.Start <= j && j < s.End)) continue;
                var c = Remove(Best.Choices, sp.Start, sp.End);
                c[j] -= 1;
                improved = Consider(c);
            }
            if (!improved) k++;
        }
    }
}
