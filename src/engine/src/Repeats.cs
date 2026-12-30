using System.Security.Cryptography;

namespace Proofmark;

/// <summary>되풀이 한 토막이 도는 코드.</summary>
internal enum StepCode
{
    Original,
    Wrong,
}

/// <summary>
/// 되풀이 한 토막: 어느 코드에서 몇 번. 원래 코드에서는 모두 통과해야 하고, 틀린 코드에서는 모두 처음처럼 실패해야 한다. 틀린 코드에서는 <paramref name="Luck"/>번까지 통과해도 된다. 그 통과는 세지
/// 않으므로 토막의 마지막은 늘 실패다.
/// </summary>
internal readonly record struct Step(StepCode Code, int Count, int Luck = 0);

/// <summary>
/// 붙잡은 실패(<see cref="HeldFailure"/>)를 어느 코드에서 몇 번 되풀이할지(#268). 모두 결과를 보기 전에 정한다. 처음 실패한 사례가 걸린 시간과 사례 수와 property가 닿을 수 있는 것만 본다. 될
/// 때까지 다시 하면 가끔 실패하는 property가 언젠가 증명된다.
/// <para>
/// 세 가지를 차례로 거친다. 저마다 다른 약한 property를 거른다.
/// <list type="number">
/// <item>온 프로그램이 틀린 데서 몇 번(<see cref="On"/>): 저절로 가끔 실패하는 것, 앞에서 받아 둔 답과 지금의 답이 같은지만 보는 것.</item>
/// <item>준비는 원래 코드가 한 데서, 원래, 틀림, 원래의 차례로(<see cref="Pair"/>): 몇 번째 호출부터 늘 실패하는 것, 이웃이 남긴 것 때문에 실패하는 것, 틀린 답을 보지 않는 것.</item>
/// <item>둘째에서 갈리지 않은 것만, 새 상태마다 혼자(<see cref="Orders"/>).</item>
/// </list>
/// </para>
/// </summary>
internal static class Repeats
{
    /// <summary>
    /// 되풀이하는 수의 한도. 절반의 확률로 실패하는 약한 property가 한 stub에서 우연히 갈리는 일이 십만 번에 한 번쯤이 되는 수다.
    /// </summary>
    const int Most = 20;

    /// <summary>
    /// 되풀이하는 수의 하한. 실행마다 달라지는 값에 닿지 않으면 한 번씩으로 정해지므로 가장 짧은 차례면 된다. 닿으면 그런 property가 우연히 갈리는 일이 한 stub에서 250번에 한 번쯤이 되는 수다.
    /// </summary>
    const int Least = 3, LeastVarying = 7;

    /// <summary>새 상태에서 틀린 코드와 원래 코드를 하나씩 돌린 뒤, 실행마다 달라지는 것만 무작위로 더 돌리는 수. 가설이다.</summary>
    const int More = 8;

    /// <summary>모두 되풀이해도 이만큼이면 사례 수와 상관없이 끝까지 한다. 가설이다.</summary>
    static readonly TimeSpan Free = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// 느린 사례를 되풀이하는 데 쓸 시간. 하한만큼은 이보다 길어도 한다. 가설이다. 제 한도까지 기다린 뒤 거부하는 property는 틀린 코드에서만 느리므로, 구현의 사례가 많았다고 많이 되풀이하면 명령이 사용자의 테스트보다
    /// 훨씬 오래 걸린다.
    /// </summary>
    static readonly TimeSpan Worth = TimeSpan.FromSeconds(10);

    /// <summary>
    /// 되풀이할 수. 느린 사례는 <paramref name="examples"/>를 stub 둘이 나눠 쓴다: 되풀이가 구현의 사례보다 오래 걸리지 않는다. 틀린 코드에서만 느린 것이 있으므로 시간에도 한도를 둔다(<see cref="Worth"/>).
    /// </summary>
    public static int Count(int examples, TimeSpan took, PropertyReach reach) => took * Most <= Free ? Most : Math.Clamp(Math.Min(examples / 2, (int)(Worth / took)), reach.HasFlag(PropertyReach.Varies) ? LeastVarying : Least, Most);

    /// <summary>
    /// 처음 실패한 틀린 코드에서 되풀이할 토막. 테스트가 뽑은 무작위 값이 틀린 답과 우연히 맞을 수 있으므로, 실행마다 달라지는 값에 닿는 것은 여러 번 할 때 몇 번 통과해도 된다.
    /// </summary>
    public static Step On(HeldFailure held) => (Varies(held), held.Trials) switch
    {
        (true, >= Most) => new(StepCode.Wrong, 10, Luck: 2),
        (true, >= 10 and var all) => new(StepCode.Wrong, (all - 1) / 2, Luck: 1),
        var (_, all) => new(StepCode.Wrong, ((all + 1) / 2) - 1),
    };

    /// <summary>한 상태에서 이어 돌릴 토막들. 원래 코드로 시작하고 끝낸다: 틀린 코드에서만 실패하고, 그 앞뒤에서는 통과해야 한다.</summary>
    public static IReadOnlyList<Step> Pair(HeldFailure held)
    {
        var rest = held.Trials - On(held).Count - 1;
        return (Varies(held), held.Trials) switch
        {
            (true, >= Most) => [new(StepCode.Original, 1), new(StepCode.Wrong, 2, Luck: 1), new(StepCode.Original, rest)],
            (true, >= 10) => [new(StepCode.Original, 1), new(StepCode.Wrong, 1), new(StepCode.Original, rest - 1)],
            _ => [new(StepCode.Original, 1), new(StepCode.Wrong, 1), new(StepCode.Original, rest)],
        };
    }

    /// <summary>
    /// 새 상태마다 어느 코드에서 돌릴지. 먼저 하나씩이다. 실행마다 달라지는 값이나 시간에 닿는 것은 무작위로 더 돌린다. 틀린 코드가 셋 이상이고 원래 코드가 하나 이상인 줄 가운데 어느 것이나 같은
    /// 확률이다. 수를 정해 두면 남은 수로 다음 차례를 맞힐 수 있다.
    /// </summary>
    public static List<StepCode> Orders(HeldFailure held)
    {
        List<StepCode> order = [StepCode.Wrong, StepCode.Original];
        if (!Varies(held) && !held.IsTimed) return order;
        List<StepCode> drawn;
        do drawn = [.. Enumerable.Range(0, More).Select(static _ => (StepCode)RandomNumberGenerator.GetInt32(2))];
        while (drawn.Count(static code => code == StepCode.Wrong) < 3 || !drawn.Contains(StepCode.Original));
        return [.. order, .. drawn];
    }

    static bool Varies(HeldFailure held) => held.Reach.HasFlag(PropertyReach.Varies);
}
