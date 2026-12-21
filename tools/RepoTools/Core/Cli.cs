using System.Text;
using RepoTools.Commits;
using RepoTools.Experiments;
using RepoTools.Glossary;
using RepoTools.Ids;
using RepoTools.Interview;
using RepoTools.Layout;
using RepoTools.Matrix;
using RepoTools.Quality;
using RepoTools.Reference;
using RepoTools.Schemas;
using RepoTools.Tutorials;

namespace RepoTools.Core;

internal static class Cli
{
    public static Task<int> RunAsync(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        // 언어 파일은 무엇이든 출력하기 전에 읽는다. 깨졌으면 출력이 반쯤 나온 뒤가 아니라 처음에 멈춘다.
        try { Msg.Preload(); return Run(args); }
        catch (MessagesException e)
        {
            Console.Error.WriteLine("Error: " + e.Message);
            return Task.FromResult(1);
        }
    }

    static Task<int> Run(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            Console.WriteLine(Msg.T("cli.help"));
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
                "reference" when a.Sub() == "render" => ReferenceCommands.Render(a),
                "reference" when a.Sub() == "check" => ReferenceCommands.Check(a),
                "reference" when a.Sub() == "outdated" => MatrixCommands.Outdated(a),
                "matrix" when a.Sub() == "check" => MatrixCommands.Check(a),
                "matrix" when a.Sub() == "render" => MatrixCommands.Render(a),
                "commits" when a.Sub() == "check" => CommitsCommands.Check(a),
                "hooks" when a.Sub() == "commit-msg" => Hooks.CommitMsg(a),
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
                "interview" when a.Sub() == "check" => InterviewCommands.Check(a),
                "interview" when a.Sub() == "render" => InterviewCommands.Render(a),
                "interview" when a.Sub() == "add" => InterviewCommands.Add(a),
                "rules" => Rules.List(a),
                "llm" when a.Sub() == "check" => Llm.LlmCommands.Check(a),
                "github" when a.Sub() == "check" => Github.GithubCommands.Check(a),
                "llm" when a.Sub() == "outdated" => Llm.LlmCommands.Outdated(a),
                "messages" when a.Sub() == "check" => Msg.Check(a),
                "hooks" when a.Sub() == "install" => Hooks.Install(a),
                "hooks" when a.Sub() == "pre-commit" => Hooks.PreCommit(a),
                "hooks" when a.Sub() == "pre-push" => Hooks.PrePush(a),
                "hooks" when a.Sub() == "check" => Hooks.Check(a),
                "ssot" when a.Sub() == "validate" => SchemaCommands.Validate(a),
                "tutorial" when a.Sub() == "check" => TutorialCommands.Check(a),
                "tutorial" when a.Sub() == "run" => TutorialCommands.Run(a),
                "doctor" => Doctor(a),
                _ => Fail(Msg.T("cli.unknownCommand") + string.Join(' ', args) + Environment.NewLine + Msg.T("cli.help")),
            });
        }
        catch (ToolException e)
        {
            Console.Error.WriteLine(Msg.T("cli.error") + e.Message);
            return Task.FromResult(1);
        }
    }

    /// <summary>저장소 상태 종합 점검: 폴더 정책, 용어, 기준, 로드맵 문서, 기능 비교표, 실험, 항목 참조, 인터뷰 결정, 튜토리얼 코드 조각, 참조 소스, 도구 문장, 커밋 메시지. 하나라도 문제가 있으면 1.</summary>
    public static int Doctor(Args a) => Doctor(a, includeReference: true);

    /// <summary>includeReference: 참조 소스(reference/)는 이 머신의 상태라서 커밋 내용과 상관없다. 커밋 전 hook은 빼고 돈다.</summary>
    public static int Doctor(Args a, bool includeReference)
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
        var matrix = MatrixCommands.Check(a);
        Console.WriteLine();
        var experiments = ExperimentsCommands.Check(a);
        Console.WriteLine();
        var refs = IdsCommands.Check(a);
        Console.WriteLine();
        var interview = InterviewCommands.Check(a);
        Console.WriteLine();
        var tutorials = TutorialCommands.Check(a);
        Console.WriteLine();
        var sources = ReferenceCommands.Check(a);
        var reference = includeReference ? ReferenceCommands.Status(a) : 0;
        if (includeReference) Console.WriteLine();
        var messages = Msg.Check(a);
        Console.WriteLine();
        var commits = CommitsCommands.Check(a);
        Console.WriteLine();
        var setup = Hooks.Check(a);
        // 마지막 줄은 doctor 전체의 판정이다. 앞 검사의 마지막 줄("status: all good" 등)을 전체 판정으로 읽지 않게 한다.
        (string Name, int Code)[] parts = [("layout", layout), ("ssot validate", schemas), ("glossary", glossary), ("criteria", criteria), ("roadmap", roadmap), ("matrix", matrix),
            ("experiments", experiments), ("refs", refs), ("interview", interview), ("tutorial check", tutorials), ("reference check", sources), ("reference status", reference), ("messages", messages), ("commits", commits), ("hooks check", setup)];
        var failed = parts.Where(p => p.Code != 0).Select(p => p.Name).ToList();
        Console.WriteLine();
        Console.WriteLine(failed.Count == 0 ? Msg.T("doctor.pass") : Msg.T("doctor.fail", ("failed", string.Join(", ", failed))));
        return failed.Count == 0 ? 0 : 1;
    }

    static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 1;
    }

}
