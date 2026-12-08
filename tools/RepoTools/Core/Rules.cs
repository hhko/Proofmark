namespace RepoTools.Core;

/// <summary>도구가 강제하는 규칙 하나. 키는 "명령#이름"이고, 그 규칙을 어긴 문제 메시지는 "[키] "로 시작한다.</summary>
internal sealed record Rule(string Key, string Reason)
{
    /// <summary>설명 문장은 Messages/&lt;언어&gt;.json의 "rule.&lt;키&gt;"에 있다.</summary>
    public string Text => Msg.T("rule." + Key);
}

/// <summary>
/// 도구가 강제하는 규칙의 목록(ADR 0010). 규칙의 주인은 이 코드이고, 설명은 `dotnet tasks.cs -- rules`가 보여 준다.
/// 규칙마다 selftest에 어기는 사례(반드시 이 키로 실패)와 지키는 사례(이 키로 실패하지 않음)가 하나 이상 있어야 한다.
/// 먼저 실패하는 것을 보지 못한 규칙은 강제된다고 말하지 않는다.
/// </summary>
internal static class Rules
{
    public static readonly Rule[] All =
    [
        new("refs check#prose-ref", "ADR 0008"),
        new("refs check#annotation", "ADR 0010"),
        new("refs check#decision-reason", "ADR 0009"),
        new("refs check#adr-file", "ADR 0009"),
        new("refs check#adr-relation", "ADR 0009"),
        new("refs check#adr-frozen", "ADR 0009"),
        new("refs check#snapshot", "ADR 0009"),
        new("layout check#root-registered", "ADR 0007"),
        new("layout check#record-append-only", "ADR 0006"),
        new("layout check#product-experiment", "ADR 0007"),
        new("experiments check#lifecycle", "ADR 0007"),
        new("criteria lint#file", "ADR 0006"),
        new("criteria lint#change", "ADR 0006"),
        new("roadmap check#generated", "ADR 0006"),
        new("release check#verdict", "ADR 0010"),
        new("ssot validate#schema", "커밋 9053111"),
        new("messages check#parity", "ADR 0010"),
    ];

    /// <summary>규칙을 어긴 문제 메시지. 등록되지 않은 키는 도구 버그다.</summary>
    public static string Tag(string key, string message) =>
        All.Any(r => r.Key == key) ? $"[{key}] {message}" : throw new InvalidOperationException(Msg.T("rules.unknownKey") + key);

    public static int List(Args a)
    {
        a.Only();
        foreach (var g in All.GroupBy(r => r.Key[..r.Key.IndexOf('#')]))
        {
            Console.WriteLine(g.Key);
            foreach (var r in g) Console.WriteLine(Msg.T("rules.line", ("p", r.Key[(r.Key.IndexOf('#') + 1)..]), ("text", r.Text), ("reason", r.Reason.StartsWith("커밋 ", StringComparison.Ordinal) ? Msg.T("rules.commit", ("hash", r.Reason[3..])) : r.Reason)));
        }
        Console.WriteLine(Msg.T("rules.summary", ("length", All.Length)));
        return 0;
    }
}
