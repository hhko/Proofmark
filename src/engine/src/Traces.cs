using System.Collections.Concurrent;

namespace Proofmark;

/// <summary>
/// property 하나나, 어느 property의 것도 아닌 코드(픽스처, 정적 초기화)가 한 코드에서 돌며 본 것. 하나라도 있으면 그 실패가 틀린 답 때문인지 알 수 없다. 틀린 코드마다 따로 담는다: 한 틀린 코드에서 막힌
/// property도 다른 틀린 코드에서는 막히지 않고 거부할 수 있고, 적는 까닭은 적는 실행의 것이어야 한다.
/// </summary>
internal sealed class Traces
{
    /// <summary>처음 본, 앞 실행이 디스크에 남긴 것의 경로.</summary>
    public string? Leftover { get; private set; }

    /// <summary>처음 막힌 일.</summary>
    public string? Blocked { get; private set; }

    /// <summary><see cref="Blocked"/>을 허락하려면 테스트 프로젝트에 적을 속성("이름=값"). 허락할 수 없는 일이면 null.</summary>
    public string? Place { get; private set; }

    /// <summary>
    /// 처음 읽으려 한, 원본에는 있지만 이 실행에는 없는 것의 경로(<see cref="StubShadow.Lacks"/>). 그것 없이도 원래 코드가 통과하면 견주는 데 지장이 없다. 통과하지 못할 때만 까닭이 된다.
    /// </summary>
    public string? Withheld { get; private set; }

    /// <summary>
    /// 런타임이 코드를 불러오거나 컴파일하지 못해 던진 예외의 형식 이름. stub의 IL이 잘못됐으면 이것이 나오고, 테스트가 잡으면 단언의 실패로만 보인다.
    /// </summary>
    public ConcurrentDictionary<string, byte> Faults { get; } = [with(StringComparer.Ordinal)];

    public bool IsClean => Leftover is null && Blocked is null && Faults.IsEmpty;

    public void Left(string path) => Leftover ??= path;

    public void Withhold(string path) => Withheld ??= path;

    public void Block(string what, string? place)
    {
        lock (Faults)
            if (Blocked is null) (Blocked, Place) = (what, place);
    }

    /// <summary>여기에 다른 데서 본 것을 더한 새것. <paramref name="blocks"/>가 거짓이면 다른 데서 막힌 일은 뺀다.</summary>
    public Traces With(bool blocks, params ReadOnlySpan<Traces> others)
    {
        Traces all = new() { Leftover = Leftover, Blocked = Blocked, Place = Place, Withheld = Withheld };
        foreach (var fault in Faults.Keys) all.Faults[fault] = 0;
        foreach (var other in others)
        {
            all.Leftover ??= other.Leftover;
            all.Withheld ??= other.Withheld;
            if (blocks && other.Blocked is { } what) all.Block(what, other.Place);
            foreach (var fault in other.Faults.Keys) all.Faults[fault] = 0;
        }

        return all;
    }
}
