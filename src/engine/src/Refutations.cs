using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

namespace Proofmark;

/// <summary>사례 하나를 도는 동안 본 것. 그 사례에 NotImplementedException이 있었는가, 사례가 끝났는가.</summary>
internal sealed class CaseObservation
{
    volatile bool sawMissing;
    volatile bool ended;

    public bool SawMissing => sawMissing;

    public bool Ended => ended;

    public void Missing() => sawMissing = true;

    public void End() => ended = true;
}

/// <summary>
/// 실패가 단언으로 반증된 것인가(`ADR 0023`: red는 단언으로 반증된 실패만 센다). 엔진은 테스트 프레임워크와 무관하므로
/// 단언 예외를 형식의 전체 이름으로 알아본다. 던진 예외의 형식이나 그 기반 형식이 아래 이름 중 하나이거나, xUnit의 표식 인터페이스
/// Xunit.Sdk.IAssertionException을 구현하면 단언이다. 건너뜀, 판정 보류, 성공을 알리는 프레임워크 예외는 이 목록에 없다. xUnit v3의 건너뜀
/// (Xunit.Sdk.SkipException, 메시지가 $XunitDynamicSkip$로 시작)은 표식을 지니지만 단언이 아니다.
/// 단언이라도 구현이 없어서 생긴 실패는 세지 않는다: 안쪽 예외 사슬(AggregateException의 모든 안쪽 예외 포함)에 NotImplementedException이
/// 있거나, 그 사례를 도는 동안 그 실행 문맥에서 NotImplementedException이 던져졌으면(단언이 잡아 메시지로만 남긴 경우) red가 아니다.
/// 사례는 AsyncLocal로 가른다. 동시에 도는 다른 property의 예외는 그 property의 사례에만 남는다. 어느 사례에도 속하지 않는 예외(실행 문맥을
/// 넘기지 않는 테스트 서버, 사례 전에 띄운 작업 스레드, 끝난 사례의 문맥)는 그때 도는 모든 사례에 남긴다. red를 덜 세는 쪽이 안전하다.
/// 여기서는 실패 하나의 모양만 본다. 같은 값으로 다시 실패했는지(Q484)는 <see cref="PropertyRun"/>이 보고, 둘 다 맞아야 red다.
/// </summary>
internal static class Refutations
{
    /// <summary>단언 예외의 기반 형식 이름: MSTest, NUnit(둘), TUnit.</summary>
    static readonly HashSet<string> AssertionTypes =
    [
        with(StringComparer.Ordinal),
        "Microsoft.VisualStudio.TestTools.UnitTesting.AssertFailedException",
        "NUnit.Framework.AssertionException",
        "NUnit.Framework.MultipleAssertException",
        "TUnit.Assertions.Exceptions.BaseAssertionException",
    ];

    /// <summary>xUnit이 단언 실패에 붙이는 표식 인터페이스. 다른 단언 라이브러리도 xUnit에 알리려고 붙인다.</summary>
    const string AssertionMarker = "Xunit.Sdk.IAssertionException";

    /// <summary>표식을 지녀도 단언이 아닌 형식 이름과, xUnit이 동적 건너뜀 메시지에 붙이는 머리.</summary>
    const string SkipType = "Xunit.Sdk.SkipException";
    const string SkipPrefix = "$XunitDynamicSkip$";

    /// <summary>안쪽 예외를 따라 내려갈 최대 깊이. 고리를 이룬 사슬에서 멈추려는 값이고, 값은 가설이다.</summary>
    const int MaxDepth = 64;

    static readonly AsyncLocal<CaseObservation?> Current = new();

    /// <summary>지금 도는 사례들. 어느 사례에도 속하지 않는 NotImplementedException을 이 모두에 남긴다.</summary>
    static readonly ConcurrentDictionary<CaseObservation, byte> Running = [];

    static Refutations() => AppDomain.CurrentDomain.FirstChanceException += static (_, e) =>
    {
        StubRun.Observe(e.Exception);
        if (e.Exception is not NotImplementedException) return;
        if (Current.Value is { Ended: false } observation) observation.Missing();
        else
            foreach (var running in Running.Keys) running.Missing();
    };

    /// <summary>던져지는 예외를 지켜보기 시작한다. 첫 사례보다 먼저 도는 코드(정적 초기화, 픽스처)의 것도 보려고 일찍 부른다.</summary>
    public static void Watch()
    {
    }

    /// <summary>
    /// 사례 하나를 시작한다. 이 실행 문맥(과 그 안에서 시작한 비동기 흐름)에서 던져지는 예외를 이 사례에 남긴다. 같은 문맥의 앞 사례는 끝난다.
    /// </summary>
    public static CaseObservation BeginCase()
    {
        Finish(Current.Value);
        var observation = new CaseObservation();
        Running[observation] = 0;
        Current.Value = observation;
        return observation;
    }

    /// <summary>property 실행을 마친다. 마지막 사례를 끝내고, 동기 실행이 부른 쪽의 문맥에 사례를 남기지 않는다.</summary>
    public static void EndCase()
    {
        Finish(Current.Value);
        Current.Value = null;
    }

    static void Finish(CaseObservation? observation)
    {
        if (observation is null) return;
        observation.End();
        Running.TryRemove(observation, out _);
    }

    /// <summary>사례의 실패 <paramref name="cause"/>가 단언으로 반증된 것인가.</summary>
    public static bool ByAssertion(Exception cause, CaseObservation? observed) =>
        IsAssertion(cause) && observed?.SawMissing != true && !HoldsMissing(cause, 0);

    static bool IsAssertion(Exception exception)
    {
        var type = exception.GetType();
        var marked = false;
        for (var t = type; t is not null; t = t.BaseType)
        {
            if (t.FullName == SkipType) return false;
            if (t.FullName is { } name && AssertionTypes.Contains(name)) marked = true;
        }

        if (exception.Message.StartsWith(SkipPrefix, StringComparison.Ordinal)) return false;
        return marked || Interfaces(type).Any(i => i.FullName == AssertionMarker);
    }

    /// <summary>
    /// 예외 형식이 구현하는 인터페이스. 트리밍이 쓰지 않는 인터페이스 구현을 지웠다면 그 표식을 보는 코드(xUnit)도 없으므로 단언으로 볼 까닭이 없다.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "A marker interface removed by trimming is one nothing checks, so the failure is not an assertion.")]
    static Type[] Interfaces(Type type) => type.GetInterfaces();

    static bool HoldsMissing(Exception? exception, int depth)
    {
        if (exception is null || depth > MaxDepth) return false;
        if (exception is NotImplementedException) return true;
        if (exception is AggregateException aggregate) return aggregate.InnerExceptions.Any(inner => HoldsMissing(inner, depth + 1));
        return HoldsMissing(exception.InnerException, depth + 1);
    }
}
