namespace RepoTools.Core;

internal static class Repo
{
    /// <summary>저장소 루트. 커밋 전 hook은 스테이징한 내용을 꺼낸 임시 작업 트리로 잠시 바꾼다(Hooks.StagedDoctor).</summary>
    public static string Root
    {
        get => field ??= Environment.GetEnvironmentVariable("REPOTOOLS_ROOT") ?? FindRoot();
        set;
    }

    /// <summary>
    /// tasks.cs로 실행하면 실행 파일이 임시 캐시 폴더에 있으므로 진입 파일의 폴더(EntryPointFileDirectoryPath)를 먼저 본다.
    /// 그다음 현재 폴더, 실행 파일 위치 순.
    /// </summary>
    static string FindRoot()
    {
        string?[] starts = [AppContext.GetData("EntryPointFileDirectoryPath") as string, Environment.CurrentDirectory, AppContext.BaseDirectory];
        foreach (var start in starts.OfType<string>())
            for (var d = new DirectoryInfo(start); d is not null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "tasks.cs")) && File.Exists(Path.Combine(d.FullName, "global.json")))
                    return d.FullName;
        throw new ToolException(Msg.T("repo.rootNotFound"));
    }

    public static string P(params string[] parts) => Path.Combine([Root, .. parts]);
    public static string Rel(string full) => Path.GetRelativePath(Root, full).Replace(Path.DirectorySeparatorChar, '/');
}
