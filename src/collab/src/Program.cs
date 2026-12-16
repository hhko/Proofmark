namespace Proofmark.Cli;

/// <summary>
/// CLI 진입점. <c>report --results &lt;폴더&gt;</c>는 그 폴더의 ID 목록과 같은 빌드의 결과 파일을 모아 JSON 리포트 하나를
/// 표준 출력에 쓰고, 종료 코드로 판정을 알린다: 0 통과, 1 실패, 2 남은 작업. 진단은 표준 오류에 쓴다.
/// </summary>
public static class Program
{
    public static int Main(string[] args) => Run(args, Console.Out, Console.Error);

    /// <summary>명령 하나를 실행하고 종료 코드를 돌려준다. 테스트가 프로세스를 띄우지 않고 부른다.</summary>
    public static int Run(IReadOnlyList<string> args, TextWriter stdout, TextWriter stderr) => throw new NotImplementedException();
}
