// idea: reference/copyleft/hypothesis
// 선택 기록과 재생은 ADR 0003과 그 실험의 설계 노트(src/engine/experiments/archive/choice-sequence-shrink/README.md)만 보고 썼다.
// 원본 소스는 열지 않았다. 원본과의 비교는 Choices.similarity.md에 있다.
using System.Collections.ObjectModel;

namespace Proofmark.Choices;

/// <summary>선택 하나: 생성기가 0부터 <see cref="Max"/>까지에서 고른 값. 0이 가장 단순한 선택이다.</summary>
internal readonly record struct Choice(ulong Value, ulong Max);

/// <summary>한 갈래의 선택 순서에서 Draw 한 번이 읽은 구간 [Start, End)과 그 깊이(바깥 Draw가 0).</summary>
internal readonly record struct DrawRange(int Start, int End, int Depth);

/// <summary>사례를 버리는 이유.</summary>
internal enum DiscardReason
{
    /// <summary>선택 예산을 넘었거나, 재생할 기록이 모자랐다.</summary>
    Exhausted,

    /// <summary>Where의 조건을 만족하는 값을 찾지 못했다.</summary>
    Unsatisfied,
}

/// <summary>이 사례는 판정에 쓰지 않는다. 실패가 아니다.</summary>
internal sealed class DiscardedCaseException(DiscardReason reason) : Exception($"Case discarded: {reason}")
{
    public DiscardReason Reason { get; } = reason;
}

/// <summary>
/// 선택 기록: 갈래(lane)마다 선택의 순서와 Draw의 구간을 담는다. 한 줄짜리 순서만 가정하지 않으므로,
/// 병렬 테스트의 스케줄 결정 같은 다른 종류의 선택이 같은 기록의 다른 갈래에 들어갈 수 있다(ADR 0024).
/// </summary>
internal sealed class ChoiceRecord(IReadOnlyDictionary<int, IReadOnlyList<Choice>> lanes, IReadOnlyDictionary<int, IReadOnlyList<DrawRange>> ranges)
{
    static readonly IReadOnlyDictionary<int, IReadOnlyList<DrawRange>> NoRanges = ReadOnlyDictionary<int, IReadOnlyList<DrawRange>>.Empty;

    /// <summary>구간 없이 선택만 담은 기록. 재생하면 구간을 다시 만든다.</summary>
    public ChoiceRecord(IReadOnlyDictionary<int, IReadOnlyList<Choice>> lanes) : this(lanes, NoRanges) { }

    internal IReadOnlyDictionary<int, IReadOnlyList<Choice>> Choices { get; } = lanes;

    internal IReadOnlyDictionary<int, IReadOnlyList<DrawRange>> RangeTable { get; } = ranges;

    /// <summary>선택이 있는 갈래, 번호 순.</summary>
    public IEnumerable<int> Lanes => Choices.Keys.Order();

    public IReadOnlyList<Choice> Lane(int lane) => Choices.TryGetValue(lane, out var choices) ? choices : [];

    public IReadOnlyList<DrawRange> Ranges(int lane) => RangeTable.TryGetValue(lane, out var found) ? found : [];
}

/// <summary>
/// 결정적 난수원(SplitMix64). System.Random의 알고리즘은 런타임 버전에 따라 바뀔 수 있으므로 직접 둔다.
/// 같은 상태에서 OS와 런타임에 관계없이 같은 수열을 낸다.
/// </summary>
internal sealed class SplitMix64(ulong state)
{
    ulong state = state;

    public ulong Next()
    {
        state += 0x9E3779B97F4A7C15UL;
        var z = state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>0부터 max까지 고르게 하나. 나머지 연산의 치우침은 거절 표본으로 없앤다.</summary>
    public ulong UpTo(ulong max)
    {
        if (max == ulong.MaxValue) return Next();
        var count = max + 1;
        var threshold = (0UL - count) % count;
        while (true)
        {
            var r = Next();
            if (r >= threshold) return r % count;
        }
    }
}

/// <summary>
/// 생성기가 선택을 얻는 곳. 난수에서 새로 뽑거나 기록을 재생하고, 어느 쪽이든 실제로 쓴 선택을 갈래별로 기록한다.
/// 갈래마다 난수 흐름이 따로라서, 한 갈래에서 뽑는 일이 다른 갈래의 값을 바꾸지 않는다.
/// </summary>
internal sealed class ChoiceSource
{
    public const int MainLane = 0;

    /// <summary>갈래 하나에서 사례 하나가 쓸 수 있는 선택의 수. 끝없이 뽑는 생성기를 멈춘다. 값은 가설이다. 축소 벤치마크에서는 1024와 65536도 결과가 같아 정할 근거가 되지 않았다(Q482). 다시 정할 때는 #156에서 본다.
    /// 단위는 다르지만(우리는 선택 개수) Hypothesis의 버퍼 크기와 같은 값이라는 것을 비교 기록이 짚었다. 다시 정할 때 함께 본다.</summary>
    public const int DefaultBudget = 8192;

    sealed class LaneState(SplitMix64 random)
    {
        public SplitMix64 Random { get; } = random;
        public List<Choice> Choices { get; } = [];
        public List<DrawRange> Ranges { get; } = [];
        public List<Type?> Kinds { get; } = [];
        public Stack<int> Open { get; } = [];
    }

    readonly ulong seed;
    readonly IReadOnlyDictionary<int, IReadOnlyList<Choice>>? replay;
    readonly int budget;
    readonly SortedDictionary<int, LaneState> lanes = [];

    ChoiceSource(ulong seed, IReadOnlyDictionary<int, IReadOnlyList<Choice>>? replay, int budget)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(budget);
        this.seed = seed;
        this.replay = replay;
        this.budget = budget;
    }

    /// <summary>seed에서 새로 뽑는다.</summary>
    public static ChoiceSource Random(ulong seed, int budget = DefaultBudget) => new(seed, null, budget);

    /// <summary>기록을 재생한다. 기록이 모자라면 사례를 버린다(Exhausted).</summary>
    public static ChoiceSource Replay(ChoiceRecord record, int budget = DefaultBudget)
    {
        ArgumentNullException.ThrowIfNull(record);
        return new(0, record.Choices, budget);
    }

    /// <summary>지금까지 실제로 쓴 선택과 닫힌 구간.</summary>
    public ChoiceRecord Record => new(
        lanes.ToDictionary(lane => lane.Key, lane => (IReadOnlyList<Choice>)[.. lane.Value.Choices]),
        lanes.ToDictionary(lane => lane.Key, lane => (IReadOnlyList<DrawRange>)[.. lane.Value.Ranges]));

    /// <summary>
    /// 0부터 max까지에서 선택 하나. 새로 뽑을 때는 <paramref name="sample"/>(없으면 고르게)로 뽑고,
    /// 재생할 때는 기록된 값을 쓰되 상한을 넘으면 상한으로 줄인다.
    /// </summary>
    public ulong Choose(int lane, ulong max, Func<SplitMix64, ulong>? sample = null)
    {
        var state = State(lane);
        var index = state.Choices.Count;
        if (index >= budget) throw new DiscardedCaseException(DiscardReason.Exhausted);

        ulong value;
        if (replay is null)
        {
            value = Math.Min(sample is null ? state.Random.UpTo(max) : sample(state.Random), max);
        }
        else
        {
            var recorded = replay.TryGetValue(lane, out var choices) ? choices : [];
            if (index >= recorded.Count) throw new DiscardedCaseException(DiscardReason.Exhausted);
            value = Math.Min(recorded[index].Value, max);
        }

        state.Choices.Add(new(value, max));
        return value;
    }

    /// <summary>Draw 하나의 구간을 연다.</summary>
    public void OpenRange(int lane)
    {
        var state = State(lane);
        state.Open.Push(state.Choices.Count);
    }

    /// <summary>
    /// 가장 안쪽의 열린 구간을 닫는다. 깊이는 닫은 뒤 남은 열린 구간의 수다. <paramref name="kind"/>는 그 Draw가 낸 값의 형식이고, 축소가 구간을
    /// 같은 형식의 안쪽 구간으로 바꾸거나 형제끼리 정렬할 때 본다.
    /// </summary>
    public void CloseRange(int lane, Type? kind = null)
    {
        var state = State(lane);
        var start = state.Open.Pop();
        state.Ranges.Add(new(start, state.Choices.Count, state.Open.Count));
        state.Kinds.Add(kind);
    }

    /// <summary>한 갈래에서 지금까지 실제로 쓴 선택의 값과 닫힌 구간(닫힌 순서). 축소가 후보를 만드는 재료다.</summary>
    public Trial Trial(int lane)
    {
        if (!lanes.TryGetValue(lane, out var state)) return new([], []);
        var regions = new Region[state.Ranges.Count];
        for (var i = 0; i < regions.Length; i++)
        {
            var range = state.Ranges[i];
            regions[i] = new(range.Start, range.End, range.Depth, state.Kinds[i]);
        }

        return new([.. state.Choices.Select(c => c.Value)], regions);
    }

    LaneState State(int lane)
    {
        if (!lanes.TryGetValue(lane, out var state))
        {
            // 갈래마다 seed와 갈래 번호에서 따로 흐름을 만든다. 갈래를 더해도 다른 갈래의 수열이 그대로다.
            state = new(new SplitMix64(new SplitMix64(seed ^ ((ulong)lane * 0xD1B54A32D192ED03UL)).Next()));
            lanes[lane] = state;
        }

        return state;
    }
}
