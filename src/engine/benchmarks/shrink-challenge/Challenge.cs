using System.Globalization;

namespace Proofmark.Benchmarks.ShrinkChallenge;

/// <summary>과제 하나를 한 라이브러리로 한 seed에 돈 결과. 반례를 찾지 못했으면 Size와 Shown이 null이다.</summary>
/// <param name="Size">반례의 크기(사전식으로 비교하는 수 배열).</param>
/// <param name="Shown">반례를 과제의 형식으로 쓴 글자.</param>
/// <param name="FirstFailure">처음 실패한 property 호출의 번호(1부터). 찾지 못했으면 0.</param>
/// <param name="Calls">이 실행이 부른 property의 총 횟수(탐색, 축소, 보일 반례의 반복 모두).</param>
/// <param name="Reached">반례가 알려진 최소에 도달했다.</param>
/// <param name="BelowMinimal">반례가 알려진 최소보다 작다. 알려진 최소가 틀렸다는 뜻이므로 장비가 멈춘다.</param>
public sealed record Outcome(long[]? Size, string? Shown, long FirstFailure, long Calls, bool Reached, bool BelowMinimal)
{
    public bool Found => Size is not null;

    public static Outcome Missed(long calls) => new(null, null, 0, calls, false, false);
}

/// <summary>
/// 과제 하나: 참이 되어야 하는(그러나 틀린) property, 크기 함수, 알려진 최소, 두 라이브러리의 생성기. 두 라이브러리가 같은 property(<see cref="Holds"/>),
/// 같은 크기 함수, 같은 도달 판정을 쓰고, 생성기만 라이브러리마다 따로 쓰되 같은 값 공간을 만든다.
/// 과제 정의의 출처: jlink/shrinking-challenge@54c577b의 challenges/ (라이선스 없음, 인용만 한다). 과제를 우리 말로 다시 쓴 원본은
/// 실험 README(태그 exp/choice-sequence-shrink, src/engine/experiments/choice-sequence-shrink/README.md의 "과제" 표)다.
/// </summary>
public interface IChallenge
{
    string Id { get; }

    /// <summary>알려진 최소의 크기. 반례 크기의 앞 Minimal.Length개가 사전식으로 이 값 이하면 도달이다.</summary>
    IReadOnlyList<long> Minimal { get; }

    /// <summary>Proofmark로 돈다. <paramref name="examples"/>가 null이면 제품 기본값(사용자가 받는 설정) 그대로다.</summary>
    Outcome RunProofmark(ulong seed, int? examples);

    Outcome RunCsCheck(ulong seed, long iter);
}

/// <summary>과제의 공통 부분. 과제마다 생성기, property, 크기, 알려진 최소를 채운다.</summary>
public abstract class Challenge<T> : IChallenge
{
    public abstract string Id { get; }

    public abstract IReadOnlyList<long> Minimal { get; }

    /// <summary>알려진 최소가 하나의 크기로 정확히 정해지는가. 최소가 여럿이라 크기의 상한으로만 적은 과제는 false(그 아래 크기는 오류가 아니다).</summary>
    protected virtual bool MinimalIsExact => true;

    /// <summary>property. true면 성립, false면 반례. 전제 조건을 만족하지 않는 값은 성립으로 본다(두 라이브러리가 같다).</summary>
    public abstract bool Holds(T value);

    /// <summary>반례의 크기. 사전식으로 비교한다.</summary>
    public abstract long[] Size(T value);

    public abstract string Show(T value);

    /// <summary>Proofmark property를 돈다. 과제마다 [Proposition] 메서드 하나를 부른다(소스 생성기가 그 호출을 가로챈다).</summary>
    protected abstract void Property(Probe<T> probe);

    /// <summary>CsCheck 생성기(공개 API만).</summary>
    protected abstract CsCheck.Gen<T> CsCheckGen { get; }

    public Outcome RunProofmark(ulong seed, int? examples) => ProofmarkRun.Run(this, Property, seed, examples);

    public Outcome RunCsCheck(ulong seed, long iter) => CsCheckRun.Run(this, CsCheckGen, seed, iter);

    /// <summary>반례 하나의 결과.</summary>
    internal Outcome Judge(T counterexample, long firstFailure, long calls)
    {
        var size = Size(counterexample);
        var order = Lexicographic(size.AsSpan(0, Math.Min(size.Length, Minimal.Count)), [.. Minimal]);
        return new(size, Show(counterexample), firstFailure, calls, order <= 0, MinimalIsExact && order < 0);
    }

    static int Lexicographic(ReadOnlySpan<long> a, ReadOnlySpan<long> b)
    {
        for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
        {
            if (a[i] != b[i]) return a[i].CompareTo(b[i]);
        }

        return a.Length.CompareTo(b.Length);
    }

    // ---- 과제들이 함께 쓰는 도구 ----

    /// <summary>Proofmark의 32비트 정수 전체. 과제 설명의 "정수"다.</summary>
    protected static Gen<int> AnyInt { get; } = Gen.Int(int.MinValue, int.MaxValue);

    protected static long AbsSum(IEnumerable<int> values) => values.Sum(v => Math.Abs((long)v));

    protected static string List(IEnumerable<int> values) => "[" + string.Join(", ", values.Select(v => v.ToString(CultureInfo.InvariantCulture))) + "]";

    protected static string Lists(IEnumerable<IEnumerable<int>> lists) => "[" + string.Join(", ", lists.Select(List)) + "]";
}

/// <summary>
/// Proofmark property 본문이 값마다 부르는 것. 호출을 세고, 처음 실패한 호출과 그 값을 적고, 실패면 예외를 던진다.
/// 실행 하나가 하나를 만들고 함께 쓰지 않는다.
/// </summary>
public sealed class Probe<T>(Challenge<T> challenge, PropertyOptions options)
{
    static readonly AsyncLocal<Probe<T>?> current = new();

    public PropertyOptions Options { get; } = options;

    /// <summary>
    /// 지금 도는 과제의 탐침. [Proposition] 메서드는 매개변수를 받지 못하므로(PMG012) 과제가 <see cref="Using"/>로 흐름에 실어 넘긴다.
    /// </summary>
    public static Probe<T> Current => current.Value ?? throw new InvalidOperationException("No probe is set; run the challenge through Runs.");

    /// <summary><paramref name="probe"/>를 지금 탐침으로 두고 <paramref name="run"/>을 돌린다.</summary>
    public static void Using(Probe<T> probe, Action run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var saved = current.Value;
        current.Value = probe;
        try
        {
            run();
        }
        finally
        {
            current.Value = saved;
        }
    }

    public long Calls { get; private set; }

    /// <summary>처음 실패한 호출의 번호(1부터). 실패가 없으면 0.</summary>
    public long FirstFailure { get; private set; }

    /// <summary>처음 실패한 호출의 값.</summary>
    public T? FirstFailing { get; private set; }

    public void Check(T value)
    {
        Calls++;
        if (challenge.Holds(value)) return;
        if (FirstFailure == 0) (FirstFailure, FirstFailing) = (Calls, value);
        throw new Refuted();
    }
}

/// <summary>property가 반증되었다. 메시지는 고정 문자열이다.</summary>
public sealed class Refuted() : Exception("the property does not hold");
