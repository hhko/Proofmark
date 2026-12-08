using System.Text;
using RepoTools.Experiments;
using RepoTools.Glossary;
using RepoTools.Ids;
using RepoTools.Layout;
using RepoTools.Quality;
using RepoTools.Reference;
using RepoTools.Schemas;

namespace RepoTools.Core;

internal static class Cli
{
    /// <summary>규칙 줄의 (검사: …)에 쓸 수 있는 명령. doctor가 돌리는 검사와 출시 판정.</summary>
    public static readonly string[] Checks =
        ["layout check", "ssot validate", "glossary check", "criteria lint", "roadmap check", "experiments check", "refs check", "reference status", "release check", "doctor"];

    public static Task<int> RunAsync(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            Console.WriteLine(Help);
            return Task.FromResult(0);
        }
        var a = new Args(args.Skip(1));
        try
        {
            return Task.FromResult(args[0] switch
            {
                "reference" when a.Sub() == "fetch" => ReferenceCommands.Fetch(a),
                "reference" when a.Sub() == "status" => ReferenceCommands.Status(a),
                "reference" when a.Sub() == "index" => ReferenceCommands.Index(a),
                "layout" when a.Sub() == "check" => LayoutCommands.Check(a),
                "layout" when a.Sub() == "render" => LayoutCommands.Render(a),
                "glossary" when a.Sub() == "check" => GlossaryCommands.Check(a),
                "glossary" when a.Sub() == "render" => GlossaryCommands.Render(a),
                "roadmap" when a.Sub() == "render" => QualityCommands.RoadmapRender(a),
                "roadmap" when a.Sub() == "check" => QualityCommands.RoadmapCheck(a),
                "criteria" when a.Sub() == "lint" => QualityCommands.CriteriaLint(a),
                "release" when a.Sub() == "check" => QualityCommands.ReleaseCheck(a),
                "experiments" when a.Sub() == "check" => ExperimentsCommands.Check(a),
                "experiments" when a.Sub() == "render" => ExperimentsCommands.Render(a),
                "refs" when a.Sub() == "check" => IdsCommands.Check(a),
                "refs" when a.Sub() == "fix" => IdsCommands.Fix(a),
                "refs" when a.Sub() == "render" => IdsCommands.Render(a),
                "adr" when a.Sub() == "accept" => IdsCommands.Accept(a),
                "ssot" when a.Sub() == "validate" => SchemaCommands.Validate(a),
                "doctor" => Doctor(a),
                _ => Fail("알 수 없는 명령: " + string.Join(' ', args) + Environment.NewLine + Help),
            });
        }
        catch (ToolException e)
        {
            Console.Error.WriteLine("오류: " + e.Message);
            return Task.FromResult(1);
        }
    }

    /// <summary>저장소 상태 종합 점검: 폴더 정책, 용어, 기준, 로드맵 문서, 실험, 항목 참조, 참조 소스. 하나라도 문제가 있으면 1.</summary>
    static int Doctor(Args a)
    {
        a.Only();
        var layout = LayoutCommands.Check(a);
        Console.WriteLine();
        var schemas = SchemaCommands.Validate(a);
        Console.WriteLine();
        var glossary = GlossaryCommands.Check(a);
        Console.WriteLine();
        var criteria = QualityCommands.CriteriaLint(a);
        var roadmap = QualityCommands.RoadmapCheck(a);
        Console.WriteLine();
        var experiments = ExperimentsCommands.Check(a);
        Console.WriteLine();
        var refs = IdsCommands.Check(a);
        Console.WriteLine();
        var reference = ReferenceCommands.Status(a);
        return layout == 0 && schemas == 0 && glossary == 0 && criteria == 0 && roadmap == 0 && experiments == 0 && refs == 0 && reference == 0 ? 0 : 1;
    }

    static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 1;
    }

    const string Help = """
        RepoTools: 저장소 작업의 단일 진입점(플랫폼 독립, .NET 11 파일 기반 앱)
        실행: dotnet tasks.cs -- <명령>   (Linux, macOS: ./tasks.cs <명령>)
        외부 명령을 돌리는 명령은 실행할 명령을 먼저 출력하고, --dry-run이면 출력만 합니다.

        참조 소스 (ssot/references.json이 SSOT)
          reference fetch  [--only a,b] [--dry-run]   고정 커밋으로 받기 + _LICENSE_POLICY.md 기록
          reference status [--only a,b]               커밋 일치, 라이선스 파일, 정책 표식, 미등록 폴더 검사
          reference index  [--only a,b] [--dry-run]   codebase-memory-mcp로 인덱싱

        폴더 정책 (ssot/layout.json이 SSOT)
          layout check                                루트 항목 등록, .gitignore 일치, 생성 문서 일치 검사
          layout render    [--dry-run]                docs/repo-layout.md 생성

        용어집 (ssot/glossary.json이 SSOT)
          glossary check                              사용 금지어(그 줄에 glossary-ignore가 있으면 허용), 생성 문서 일치 검사
          glossary render  [--dry-run]                docs/glossary.md 생성

        로드맵과 출시 기준 (ssot/roadmap.json, ssot/release-criteria.json이 SSOT)
          roadmap render   [--dry-run]                ssot/roadmap.md의 생성 구역 채우기
          roadmap check                               생성 구역이 원본과 같은지 검사
          criteria lint                               기준 규칙 + 마지막 커밋 대비 변경 규칙 검사
          release check    [--milestone 0.1]          마일스톤까지의 기준 판정 (0 통과, 1 실패, 2 남은 작업)

        실험 (*/experiments/<id>/experiment.json이 원본, 보관하면 */experiments/archive/<id>/)
          experiments check                           식별자, 상태, 기한, 결론 요건, 보관 위치와 태그, 색인 일치 검사
          experiments render [--dry-run]              docs/experiments.md 생성

        원본 JSON 스키마 (ssot/schemas)
          ssot validate                               ssot/*.json과 experiment.json을 각자의 $schema로 검증

        항목 식별자와 참조 (ssot/item-types.json이 등록부, ADR 0008)
          refs check                                  ADR 번호·관계·동결, 결정의 이유 표시, 식별자 유일성, 문서 속 참조 실재, 옛 이름과 ADR 경로, 결정 색인 일치 검사
          refs fix         [--dry-run]                옛 이름과 ADR 경로를 정식 표기로 고치기
          refs render      [--dry-run]                docs/decisions.md(결정 색인)와 옛 ADR의 대체·보완 표시 생성
          adr accept <slug> [--dry-run]               초안 ssot/adr/draft-<slug>.md에 다음 번호를 주고 참조를 고치기(병합 직전)

          doctor                                      layout + ssot validate + glossary + criteria + roadmap + experiments + refs + reference 검사
        """;
}
