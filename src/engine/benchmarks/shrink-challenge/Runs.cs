using System.Reflection;
using CsCheck;

namespace Proofmark.Benchmarks.ShrinkChallenge;

/// <summary>
/// 과제 하나를 Proofmark로 한 seed에 돈다. 엔진이 알린 반례는 실패의 재현 토큰으로 한 번 더 돌려 얻는다. 엔진이 축소하든 않든 토큰이 가리키는 것이
/// 엔진이 보고한 반례이고, 그 재생의 첫 사례가 토큰의 기록이다. 호출 수는 첫 실행의 것만 센다(재생은 측정이 아니다).
/// 사례 수를 주지 않으면 seed 말고는 제품 기본 설정이다(Q445).
/// </summary>
internal static class ProofmarkRun
{
    public static Outcome Run<T>(Challenge<T> challenge, Action<Probe<T>> property, ulong seed, int? examples)
    {
        PropertyOptions options = new() { Seed = seed };
        if (examples is { } count) options = options with { Examples = count };
        var probe = new Probe<T>(challenge, options);
        string token;
        try
        {
            property(probe);
            return Outcome.Missed(probe.Calls);
        }
        catch (PropertyFailedException failure) when (failure.ReplayToken is { } found)
        {
            token = found;
        }
        catch (PropertyFailedException)
        {
            // 검사한 사례가 없다(모두 버림). 반례를 찾지 못한 것이다.
            return Outcome.Missed(probe.Calls);
        }

        var replay = new Probe<T>(challenge, new() { Replay = token });
        try
        {
            property(replay);
        }
        catch (PropertyFailedException)
        {
        }

        return replay.FirstFailure == 1
            ? challenge.Judge(replay.FirstFailing!, probe.FirstFailure, probe.Calls)
            : throw new InvalidOperationException($"The replay token of {challenge.Id} seed {seed} did not fail on its first case, so the reported counterexample is unknown.");
    }
}

/// <summary>
/// 과제 하나를 CsCheck로 한 seed에 돈다. CsCheck는 실패를 찾은 뒤에도 iter만큼 계속 뽑아 더 작은 실패를 찾는 방식으로 줄이고, 마지막에 가장 작은 반례를
/// print로 넘긴 뒤 예외를 던진다. 실험 하니스와 같이 그 print의 값을 반례로 쓴다.
/// </summary>
internal static class CsCheckRun
{
    /// <summary>기준선의 CsCheck 버전(release-criteria.json의 baseline).</summary>
    static readonly Version Baseline = new(5, 0, 2);

    /// <summary>
    /// CsCheck가 스레드마다 쓰는 난수원. CsCheck의 seed 인자는 첫 반복만 정하고(패키지의 XML 문서: "The initial seed to use for the first iteration"),
    /// 나머지 반복은 스레드의 난수원에서 뽑으며 그 난수원은 시각으로 초기화된다. 같은 커밋이 같은 출력을 내도록, 실행마다 이 스레드의 난수원을
    /// seed에서 만든 PCG로 바꾼다. 공개 API가 없어 이 비공개 필드를 쓴다. 5.0.2에서 확인했고, 필드가 없으면 장비가 멈춘다.
    /// </summary>
    static readonly FieldInfo ThreadRandom = typeof(CsCheck.PCG).GetField("threadPCG", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("CsCheck.PCG has no threadPCG field, so CsCheck cannot be seeded. Check the CsCheck version.");

    /// <summary>패키지가 기준선 버전인지 본다. 아니면 문제를 돌려준다.</summary>
    public static string? VersionProblem()
    {
        var version = typeof(CsCheck.Gen).Assembly.GetName().Version;
        return version is not null && version.Major == Baseline.Major && version.Minor == Baseline.Minor && version.Build == Baseline.Build
            ? null
            : $"the CsCheck assembly is {version}, not the baseline {Baseline}";
    }

    public static Outcome Run<T>(Challenge<T> challenge, CsCheck.Gen<T> gen, ulong seed, long iter)
    {
        // threads: 1이면 CsCheck는 부른 스레드에서 돈다. 본문이 다른 스레드에서 불리면 이 난수원을 쓰지 않은 것이므로 멈춘다.
        ThreadRandom.SetValue(null, new CsCheck.PCG(0u, seed));
        var thread = Environment.CurrentManagedThreadId;
        var otherThread = false;
        long calls = 0, firstFailure = 0;
        var reported = false;
        T? counterexample = default;
        try
        {
            gen.Sample(value =>
            {
                otherThread |= Environment.CurrentManagedThreadId != thread;
                calls++;
                var holds = challenge.Holds(value);
                if (!holds && firstFailure == 0) firstFailure = calls;
                return holds;
            }, seed: null, iter: iter, time: -1, threads: 1, print: value =>
            {
                (reported, counterexample) = (true, value);
                return challenge.Show(value);
            });
        }
        catch (CsCheck.CsCheckException) when (reported)
        {
            // CsCheck는 줄인 반례를 print로 넘긴 뒤 예외로 알린다.
        }
        finally
        {
            ThreadRandom.SetValue(null, null);
        }

        if (otherThread) throw new InvalidOperationException($"CsCheck ran {challenge.Id} seed {seed} on another thread, so its random source was not the seeded one.");
        if (!reported) return firstFailure == 0 ? Outcome.Missed(calls) : throw new InvalidOperationException($"CsCheck found a failure of {challenge.Id} seed {seed} but reported none.");
        return challenge.Holds(counterexample!)
            ? throw new InvalidOperationException($"CsCheck reported a counterexample of {challenge.Id} seed {seed} that holds.")
            : challenge.Judge(counterexample!, firstFailure, calls);
    }
}
