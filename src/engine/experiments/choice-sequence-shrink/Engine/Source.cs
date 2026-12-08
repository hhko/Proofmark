namespace Exp0001.Engine;

/// <summary>재생할 선택이 모자라거나 선택 수 한도를 넘었다. 후보가 유효하지 않다는 뜻이다.</summary>
public sealed class Overrun : Exception
{
    public static readonly Overrun Instance = new();
}

/// <summary>생성기나 property가 이 입력을 받지 않는다(전제 조건 불만족).</summary>
public sealed class Rejected : Exception
{
    public static readonly Rejected Instance = new();
}

/// <summary>선택 시퀀스의 한 구간. 생성기가 하위 생성기를 부른 범위다(설계 노트 1절).</summary>
public readonly record struct Span(string Label, int Start, int End, int Depth, int Parent)
{
    public int Length => End - Start;
}

/// <summary>결정적 난수원(SplitMix64). 탐색 단계에서만 쓴다.</summary>
public sealed class Rng(ulong seed)
{
    ulong state = seed;

    public ulong Next()
    {
        var z = state += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>0..max(포함). 약간의 치우침은 탐색에서 문제가 되지 않는다.</summary>
    public ulong Below(ulong max) => max == ulong.MaxValue ? Next() : Next() % (max + 1);

    public double Unit() => (Next() >> 11) * (1.0 / (1UL << 53));

    public static ulong Mix(ulong a, ulong b) => new Rng(a * 0x9E3779B97F4A7C15UL ^ b).Next();
}

/// <summary>
/// 생성기가 선택을 꺼내는 곳. 탐색 모드는 난수에서, 재생 모드는 주어진 시퀀스에서 꺼낸다.
/// 꺼낸 값(상한으로 맞춘 값)과 구간을 기록한다.
/// </summary>
public sealed class Source
{
    public const int MaxChoices = 8192;

    readonly ulong[]? prefix;
    readonly Rng? rng;
    readonly List<ulong> choices = [];
    readonly List<Span> spans = [];
    readonly Stack<int> open = new();

    Source(ulong[]? prefix, Rng? rng)
    {
        this.prefix = prefix;
        this.rng = rng;
    }

    public static Source Random(Rng rng) => new(null, rng);

    public static Source Replay(ulong[] prefix) => new(prefix, null);

    public bool IsReplay => prefix is not null;

    /// <summary>
    /// 선택 하나(0..max). 재생 모드: 다음 값을 상한으로 클램프해 쓴다(나머지 연산이 아니다: 줄이던 값이 커지지 않게).
    /// 시퀀스가 끝나면 Overrun. 탐색 모드: sample이 있으면 그 분포로, 없으면 균등하게 뽑는다.
    /// </summary>
    public ulong Draw(ulong max, Func<Rng, ulong, ulong>? sample = null)
    {
        var i = choices.Count;
        if (i >= MaxChoices) throw Overrun.Instance;
        ulong v;
        if (prefix is not null)
        {
            if (i >= prefix.Length) throw Overrun.Instance;
            v = Math.Min(prefix[i], max);
        }
        else
        {
            v = Math.Min(sample is null ? rng!.Below(max) : sample(rng!, max), max);
        }
        choices.Add(v);
        return v;
    }

    /// <summary>하위 생성기 하나를 구간으로 기록한다.</summary>
    public T Span<T>(string label, Func<Source, T> body)
    {
        var (value, _) = SpanIf(label, s => (body(s), true));
        return value;
    }

    /// <summary>body가 keep=false를 돌려주면 구간을 기록하지 않는다(예: 리스트의 "그만" 플래그).</summary>
    public (T Value, bool Kept) SpanIf<T>(string label, Func<Source, (T Value, bool Keep)> body)
    {
        var index = spans.Count;
        var parent = open.Count == 0 ? -1 : open.Peek();
        spans.Add(new Span(label, choices.Count, -1, open.Count, parent));
        open.Push(index);
        (T Value, bool Keep) result;
        try
        {
            result = body(this);
        }
        finally
        {
            open.Pop();
        }
        if (result.Keep)
        {
            spans[index] = spans[index] with { End = choices.Count };
            return (result.Value, true);
        }
        // 버린 구간 뒤에 열린 구간은 없다(스택 순서). 마지막에 추가된 것들 중 index 이후를 지우면 부모 번호가 어긋나지 않는다.
        if (spans.Count - 1 == index) spans.RemoveAt(index);
        else spans[index] = spans[index] with { End = spans[index].Start, Label = "" };
        return (result.Value, false);
    }

    public ulong[] Choices => [.. choices];

    /// <summary>번호가 Parent와 맞도록 버린 구간 자리(Label "")도 그대로 둔다. 축소 패스는 Label이 빈 구간을 건너뛴다.</summary>
    public Span[] Spans => [.. spans];
}
