namespace Proofmark.Cli;

/// <summary>
/// 테스트와 측정 장비만 쓰는 진입점(Q507 수정). 명령줄로는 닿지 않고 internal이다(InternalsVisibleTo: Proofmark.Cli.Tests, Proofmark.Verdict.Tests,
/// Proofmark.Benchmarks.Determinism). 작업대는 세션을 손으로 정하고 엔진을 프로세스 안에서 돌린다. 그런 세션은 봉인이 없으므로 report --session이 판정하지
/// 않는다. 그래서 proofmark test가 dotnet test 뒤에 하는 두 일(봉인과 제 세션의 판정)을 따로 연다. 패키지의 공개 API로는 봉인하지 않은 세션을 증명할 수 없다.
/// </summary>
internal static class HarnessEntry
{
    /// <summary>
    /// proofmark test가 제 세션에 내리는 판정과 같다. 증명됨과 0을 낼 수 있다. 인자는 report의 것과 같다:
    /// <c>--results &lt;폴더&gt; --session &lt;값&gt; [--project &lt;테스트 프로젝트&gt; [--record [--retrofit]]] [--no-gates]</c>. 사용법 오류도 report처럼 64다.
    /// 세션을 봉인하지 않고, 봉인했는지 보지도 않는다. 그래서 판정한 뒤에도 같은 세션으로 더 돌릴 수 있다(작업대의 Peek).
    /// </summary>
    public static int Judge(IReadOnlyList<string> arguments, TextWriter stdout, TextWriter stderr)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);
        return Program.ReportOptionsOf(arguments, stderr, out var options) ?? Report.Run(options, stdout, stderr);
    }

    /// <summary>
    /// proofmark test가 dotnet test 뒤에 하는 것처럼 결과 폴더 <paramref name="results"/>의 세션 <paramref name="session"/>을 봉인한다. 이미 봉인했으면
    /// 그대로 둔다. 봉인 전에 들어간 쓰기가 끝나기를 기다린 뒤 돌아온다(#214). 봉인한 세션에 엔진은 결과를 더하지 않고, report --session은 그 세션을
    /// 다시 판정할 수 있다(증명됨과 0은 내지 않는다).
    /// </summary>
    public static void Seal(string results, string session)
    {
        ArgumentException.ThrowIfNullOrEmpty(results);
        ArgumentException.ThrowIfNullOrEmpty(session);
        TestCommand.Seal(results, session);
    }

    /// <summary>
    /// proofmark test가 stub을 돌리기 전에 하는 것처럼, 결과 폴더 <paramref name="results"/>의 세션 <paramref name="session"/>에서 테스트 어셈블리의 빌드
    /// <paramref name="build"/>(MVID)가 거부해야 할 엔진 stub 묶음의 이름을 적는다(#226). 판정은 이 묶음이 전체 stub이다. 적힌 stub의 실행 결과가 없으면
    /// 거부하지 못한 것이다. 같은 빌드를 다시 적으면 이름을 합친다(겹친 이름은 하나). 묶음을 적지 않은 빌드는 stub이 0개라 증명되지 않는다.
    /// stub 실행은 같은 세션, 같은 빌드를 PROOFMARK_STUB(<see cref="ResultFormat.StubVariable"/>)에 stub 이름을 둔 채 돌린 것이다.
    /// </summary>
    public static void DeclareStubs(string results, string session, Guid build, IReadOnlyList<string> stubs)
    {
        ArgumentException.ThrowIfNullOrEmpty(results);
        ArgumentException.ThrowIfNullOrEmpty(session);
        ArgumentNullException.ThrowIfNull(stubs);
        StubDeclarations.Write(results, session, build, stubs);
    }

    /// <summary>
    /// 이미 빌드한 출력을 다시 빌드하지 않고 proofmark test처럼 돌려 봉인하고 판정한다(#188). proofmark test는 <c>--no-build</c>를 거부하지만, 한 번 빌드한
    /// 솔루션을 여러 번 돌리는 테스트는 매번 빌드할 까닭이 없다. 인자는 명령 이름을 뺀 test의 것과 같고, <c>--no-build</c>는 이 길에서만 더한다. 빌드하지 않아
    /// 빌드 기록이 없으므로 지금의 소스에서 나왔는지는 보지 않는다(<see cref="ThisBuild"/>). 그 밖의 거부와 판정은 proofmark test와 같다.
    /// </summary>
    public static int TestBuilt(IReadOnlyList<string> arguments, TextWriter stdout, TextWriter stderr)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);
        return Program.TestOptionsOf(arguments, stderr, out var options) ?? TestCommand.Run(options with { Built = true }, stdout, stderr);
    }
}
