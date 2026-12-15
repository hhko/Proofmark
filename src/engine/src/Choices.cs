namespace Proofmark.Choices;

/// <summary>선택 하나: 생성기가 0부터 <see cref="Max"/>까지에서 고른 값.</summary>
internal readonly record struct Choice(ulong Value, ulong Max);

/// <summary>한 갈래의 선택 순서에서 Draw 한 번이 읽은 구간 [Start, End)과 그 깊이.</summary>
internal readonly record struct Span(int Start, int End, int Depth);

/// <summary>사례를 버리는 이유.</summary>
internal enum DiscardReason
{
    /// <summary>선택 예산을 넘었거나, 재생할 기록이 모자랐다.</summary>
    Overrun,

    /// <summary>Where의 조건을 만족하는 값을 찾지 못했다.</summary>
    Unsatisfied,
}

/// <summary>이 사례는 판정에 쓰지 않는다. 실패가 아니다.</summary>
internal sealed class DiscardedCaseException(DiscardReason reason) : Exception($"Case discarded: {reason}")
{
    public DiscardReason Reason { get; } = reason;
}

/// <summary>선택 기록: 갈래(lane)마다 선택의 순서와 Draw의 구간을 담는다.</summary>
internal sealed class ChoiceRecord(IReadOnlyDictionary<int, IReadOnlyList<Choice>> lanes, IReadOnlyDictionary<int, IReadOnlyList<Span>> spans)
{
    /// <summary>구간 없이 선택만 담은 기록. 재생은 구간을 다시 만든다.</summary>
    public ChoiceRecord(IReadOnlyDictionary<int, IReadOnlyList<Choice>> lanes) : this(lanes, NoSpans) { }

    static readonly IReadOnlyDictionary<int, IReadOnlyList<Span>> NoSpans = System.Collections.ObjectModel.ReadOnlyDictionary<int, IReadOnlyList<Span>>.Empty;

    internal IReadOnlyDictionary<int, IReadOnlyList<Choice>> Choices { get; } = lanes;

    internal IReadOnlyDictionary<int, IReadOnlyList<Span>> SpanTable { get; } = spans;

    public IEnumerable<int> Lanes => throw new NotImplementedException();

    public IReadOnlyList<Choice> Lane(int lane) => throw new NotImplementedException();

    public IReadOnlyList<Span> Spans(int lane) => throw new NotImplementedException();
}

/// <summary>생성기가 선택을 얻는 곳. 난수에서 새로 뽑거나 기록을 재생하고, 어느 쪽이든 내린 선택을 기록한다.</summary>
internal sealed class ChoiceSource
{
    public const int MainLane = 0;

    public static ChoiceSource Random(ulong seed, int budget = 0) => throw new NotImplementedException();

    public static ChoiceSource Replay(ChoiceRecord record, int budget = 0) => throw new NotImplementedException();

    public ChoiceRecord Record => throw new NotImplementedException();

    public ulong Choose(int lane, ulong max) => throw new NotImplementedException();
}
