namespace Proofmark.Cli;

/// <summary>
/// 답으로 만들지 못해 null을 준 형식(<see cref="BlankObjects"/>). 있으면 그 뒤에 떨어진 것은 거부로 세지 않는다(Q717): 답이 있는지만 묻는 약한 property도 null이면 떨어진다.
/// <para>엉뚱한 답은 빈 값을 먼저 만들고 그것을 바꾼다(<see cref="WrongAnswers.Of"/>). 바꾸었으면 null은 아무에게도 가지 않았으므로 그 부름이 적은 것만 지운다. 다른 메서드, 다른 스레드, 앞 사례가 적은 것은 남는다.</para>
/// </summary>
internal static class UnmadeAnswers
{
    static readonly Lock gate = new();

    /// <summary>아직 바꿀지 모르는 것과, 그것을 적은 부름.</summary>
    static readonly List<(object By, string Type)> open = [];

    static string? kept;

    /// <summary>이 스레드에서 마지막으로 시작한 엉뚱한 본문. 빈 물건을 만들다 제품의 다른 본문이 돌았으면 그 뒤의 것은 그 본문의 것으로 적혀 지워지지 않는다.</summary>
    [ThreadStatic] static object? current;

    /// <summary>만들지 못한 형식 하나. 없으면 null이다.</summary>
    public static string? First
    {
        get
        {
            lock (gate) return kept ?? (open.Count > 0 ? open[0].Type : null);
        }
    }

    public static void Begin(object by) => current = by;

    public static void Add(string type)
    {
        lock (gate)
        {
            if (kept is not null) return;
            if (current is null) kept = type;
            else open.Add((current, type));
        }
    }

    /// <summary><paramref name="by"/>가 지금까지 적은 것을 정한다. 엉뚱한 답으로 바꾸었으면 지우고, 빈 값을 그대로 주었으면 남긴다.</summary>
    public static void Settle(object by, bool isReplaced)
    {
        lock (gate)
        {
            if (open.Count == 0) return;
            if (!isReplaced) kept ??= open.Find(one => ReferenceEquals(one.By, by)).Type;
            open.RemoveAll(one => ReferenceEquals(one.By, by));
        }
    }
}
