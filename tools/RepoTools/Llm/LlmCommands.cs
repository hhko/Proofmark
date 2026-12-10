using LlmRun;
using RepoTools.Core;

namespace RepoTools.Llm;

/// <summary>
/// LLM을 부르는 실험의 운영 명령. 실행 장치 자체는 tools/LlmRun(실험 하니스가 참조)에 있고, 여기는 저장소 쪽 검사와 기록이다.
/// llm check: 이 머신이 구독 로그인인지. llm outdated: 실험마다 평가 대상보다 새 모델이 있는지(네트워크).
/// </summary>
internal static class LlmCommands
{
    public const string HarnessProject = "tools/LlmRun/LlmRun.csproj";

    public static int Check(Args a)
    {
        a.Only();
        var problem = Live.SubscriptionProblem();
        Console.WriteLine(problem is null ? Msg.T("llm.subscriptionOk") : "✗ " + problem);
        return problem is null ? 0 : 1;
    }

    /// <summary>살아 있는(보관하지 않은) LLM 실험의 subjects.json 경로.</summary>
    static IEnumerable<(string Id, string Path)> SubjectFiles() =>
        Experiments.Experiments.LoadAll([]).Where(e => e.Llm && !e.Folder.Contains("/archive/", StringComparison.Ordinal))
            .Select(e => (e.Id, e.Folder + "/" + Subjects.FileName));

    /// <summary>실험마다 새 모델이 있는지 본다. 모두 최신이면 그 사실(checkedFor = 지금 마일스톤)을 subjects.json에 남긴다. 0 최신, 2 재평가 필요, 1 조회 실패.</summary>
    public static int Outdated(Args a)
    {
        a.Only();
        var current = Quality.Quality.LoadRoadmap().Current ?? "";
        var code = 0;
        foreach (var (id, path) in SubjectFiles())
        {
            var file = Subjects.Load(Repo.P(path));
            if (Subjects.Fetch(file.ModelsSource) is not { } page || Subjects.Latest(page).Count == 0)
            {
                Console.WriteLine("✗ " + Msg.T("llm.lookupFailed", ("id", id), ("url", file.ModelsSource)));
                code = Math.Max(code, 1);
                continue;
            }
            if (Subjects.Newer(file, page) is { } newer)
            {
                Console.WriteLine("  " + Msg.T("llm.newer", ("id", id), ("model", file.Current.Model), ("newer", newer)));
                if (code == 0) code = 2;
                continue;
            }
            Console.WriteLine("  " + Msg.T("llm.current", ("id", id), ("model", file.Current.Model)));
            Console.WriteLine("> write " + path + Msg.T("tool.checkedFor", ("field", "checkedFor"), ("value", current)));
            Subjects.Save(Repo.P(path), file with { CheckedFor = current });
        }
        return code;
    }

    /// <summary>release check의 닫기 의무: 살아 있는 LLM 실험마다 평가 대상을 그 마일스톤에서 다시 확인했나.</summary>
    public static IEnumerable<(string Id, string? CheckedFor)> SubjectsCheckedFor() =>
        SubjectFiles().Select(x => (x.Id, File.Exists(Repo.P(x.Path)) ? Subjects.Load(Repo.P(x.Path)).CheckedFor : null));

    /// <summary>실험 폴더의 코드와 프로젝트 파일(bin, obj 제외).</summary>
    public static IEnumerable<(string Path, string Text)> CodeFiles(string folder)
    {
        var dir = Repo.P(folder);
        if (!Directory.Exists(dir)) return [];
        return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
            .Select(Repo.Rel)
            .Where(f => !f.Split('/').Any(p => p is "bin" or "obj") && (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".csproj", StringComparison.Ordinal) || f.EndsWith("/" + Subjects.FileName, StringComparison.Ordinal)))
            .Order(StringComparer.Ordinal)
            .Select(f => (f, File.ReadAllText(Repo.P(f))));
    }

    /// <summary>
    /// LLM 실험의 규칙(순수 함수). claude를 부르는 코드가 있으면 llm: true여야 하고, llm: true면 subjects.json이 있고
    /// 프로젝트가 공용 실행 장치를 참조해야 한다. 그래서 구독 확인과 API 키 제거가 실험마다 다시 쓰이거나 빠지지 않는다.
    /// </summary>
    internal static IEnumerable<string> HarnessProblems(string id, bool llm, IEnumerable<(string Path, string Text)> files)
    {
        var list = files.ToList();
        var callsClaude = list.Any(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && f.Text.Contains("\"claude\"", StringComparison.Ordinal));
        if (callsClaude && !llm) yield return Rules.Tag(Rules.LlmHarness, Msg.T("llm.undeclared", ("id", id)));
        if (!llm) yield break;
        if (!list.Any(f => f.Path.EndsWith("/" + Subjects.FileName, StringComparison.Ordinal)))
            yield return Rules.Tag(Rules.LlmHarness, Msg.T("llm.noSubjects", ("id", id)));
        if (!list.Any(f => f.Path.EndsWith(".csproj", StringComparison.Ordinal) && f.Text.Replace('\\', '/').Contains("tools/LlmRun/LlmRun.csproj", StringComparison.Ordinal)))
            yield return Rules.Tag(Rules.LlmHarness, Msg.T("llm.noHarness", ("id", id), ("project", HarnessProject)));
    }
}
