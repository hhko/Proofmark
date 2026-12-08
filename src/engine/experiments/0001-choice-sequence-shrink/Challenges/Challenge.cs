using CsCheck;
using Exp0001.Engine;

namespace Exp0001.Challenges;

/// <summary>
/// 과제 하나. 두 엔진이 같은 property, 같은 크기 함수, 같은 출력 형식을 쓴다.
/// 생성기만 엔진마다 따로 쓰되 같은 값 공간을 만든다(README "과제" 표).
/// </summary>
public interface IChallenge
{
    string Id { get; }

    /// <summary>크기는 사전식으로 비교하는 수 배열. 크기의 앞 Minimal.Length개가 알려진 최소 이하면 "도달"이다.</summary>
    long[] Minimal { get; }

    /// <summary>알려진 최소보다 작은 반례가 나오면 과제 정의가 틀린 것이다. 최소가 여럿인 과제만 false.</summary>
    bool MinimalIsExact { get; }

    Func<Source, (bool? Holds, object? Value)> OurTest { get; }

    /// <summary>CsCheck로 돌려 (반례, 첫 실패 호출, 최종 결과 첫 등장 호출, 총 호출)을 낸다. 실패를 못 찾으면 반례는 null.</summary>
    CsResult RunCsCheck(long iter);

    long[] SizeOf(object value);

    string Show(object value);
}

public sealed record CsResult(object? Counterexample, long FirstFailCall, long CallsToBest, long TotalCalls);

public abstract class Challenge<T> : IChallenge where T : notnull
{
    public abstract string Id { get; }

    public abstract long[] Minimal { get; }

    public virtual bool MinimalIsExact => true;

    /// <summary>우리 엔진의 생성기.</summary>
    protected abstract T Generate(Source s);

    /// <summary>CsCheck 생성기(공개 API만).</summary>
    protected abstract CsCheck.Gen<T> CsGen { get; }

    /// <summary>true 성립, false 반례, null 전제 조건 불만족.</summary>
    protected abstract bool? Holds(T value);

    protected abstract long[] Size(T value);

    protected abstract string Format(T value);

    public Func<Source, (bool? Holds, object? Value)> OurTest => s =>
    {
        var v = Generate(s);
        return (SafeHolds(v), v);
    };

    bool? SafeHolds(T v)
    {
        try { return Holds(v); }
        catch (Exception e) when (e is not Overrun and not Rejected) { return false; }
    }

    public CsResult RunCsCheck(long iter)
    {
        long calls = 0, firstFail = 0;
        var firstSeen = new Dictionary<string, long>(StringComparer.Ordinal);
        T? reported = default;
        var found = false;
        try
        {
            CsCheck.Check.Sample(CsGen, v =>
            {
                calls++;
                var ok = SafeHolds(v) != false;
                if (!ok)
                {
                    if (firstFail == 0) firstFail = calls;
                    firstSeen.TryAdd(Format(v), calls);
                }
                return ok;
            }, iter: iter, threads: 1, print: v =>
            {
                reported = v;
                found = true;
                return Format(v);
            });
        }
        catch (Exception) when (found)
        {
            // CsCheck는 실패를 축소한 뒤 예외로 알린다. 반례는 print에서 받았다.
        }
        catch (Exception) when (firstFail > 0)
        {
            // print가 불리지 않는 경로: 받은 반례가 없으므로 기록할 수 없다.
        }
        if (!found || reported is null) return new CsResult(null, firstFail, 0, calls);
        var best = firstSeen.TryGetValue(Format(reported), out var at) ? at : calls;
        return new CsResult(reported, firstFail, best, calls);
    }

    public long[] SizeOf(object value) => Size((T)value);

    public string Show(object value) => Format((T)value);

    // ---- 과제들이 함께 쓰는 도구 ----

    protected static long AbsSum(IEnumerable<long> xs) => xs.Sum(x => Math.Abs(x));

    protected static string L(IEnumerable<long> xs) => "[" + string.Join(", ", xs) + "]";

    protected static string LL(IEnumerable<IEnumerable<long>> xs) => "[" + string.Join(", ", xs.Select(L)) + "]";

    protected static CsCheck.Gen<long> CsInt => CsCheck.Gen.Int.Select(x => (long)x);

    protected static CsCheck.Gen<List<long>> CsIntList => CsInt.List;
}
