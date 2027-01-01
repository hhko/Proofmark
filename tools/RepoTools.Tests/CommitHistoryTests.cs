using RepoTools.Commits;
using RepoTools.Core;

namespace RepoTools.Tests;

/// <summary>commits check가 읽는 이력. 커밋이 늘어도 git을 부르는 수는 같고, 답은 커밋마다 따로 물은 것과 같다.</summary>
[TestClass]
public sealed class CommitHistoryTests
{
    static readonly string Folder = Directory.CreateTempSubdirectory("repotools-history-").FullName;

    static (int Code, string Out, string Err) Git(params string[] args) =>
        Proc.Capture("git", ["-C", Folder, "-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgSign=false", .. args]);

    static void Do(params string[] args)
    {
        var (code, output, error) = Git(args);
        Assert.AreEqual(0, code, string.Join(' ', args) + "\n" + output + error);
    }

    static void Write(string path, string text)
    {
        path = Path.Combine(Folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    static void Commit(params string[] message)
    {
        Do("add", "-A");
        Do(["commit", "--quiet", "--allow-empty", .. message.SelectMany(m => new[] { "-m", m })]);
    }

    /// <summary>첫 커밋, 이름을 바꾼 파일, 지운 파일, 빈 커밋, 이름에 한글이 든 파일, 병합 커밋이 있는 이력.</summary>
    [ClassInitialize]
    public static void Build(TestContext _)
    {
        // 커밋 hook 안에서 돌면 git이 GIT_DIR과 GIT_INDEX_FILE을 물려준다. 그대로 두면 아래 명령이 임시 폴더가 아니라 커밋하는 저장소를 고친다.
        foreach (var name in Environment.GetEnvironmentVariables().Keys.Cast<string>().Where(n => n.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToList())
            Environment.SetEnvironmentVariable(name, null);
        Do("init", "--quiet", "--initial-branch=main");
        Assert.AreEqual(".git", Git("rev-parse", "--git-dir").Out.Trim());
        // 답을 바꿀 수 있는 사용자의 설정
        Do("config", "log.showRoot", "false");
        Do("config", "diff.renames", "copies");
        var record = string.Concat(Enumerable.Repeat("{\"run\": 1}\n", 40));
        Write("experiments/old/results/a.jsonl", record);
        Write("docs/plain.md", "하나\n");
        Commit("feat: start");
        Do("mv", "experiments/old", "experiments/new");
        Commit("refactor: rename a record", "본문 첫 줄\n둘째 줄\n\n또 한 문단", "Refs #1\nCo-Authored-By: t <t@example.invalid>");
        Do("rm", "--quiet", "docs/plain.md");
        Commit("docs: remove a page");
        Commit("chore: change nothing");
        Do("switch", "--quiet", "-c", "side");
        Write("docs/한글 이름.md", "둘\n");
        Commit("docs: add a page");
        Do("switch", "--quiet", "main");
        Write("docs/other.md", "셋\n");
        Commit("docs: add another page");
        Do("merge", "--quiet", "--no-ff", "-m", "Merge side", "side");
    }

    [ClassCleanup]
    public static void Remove()
    {
        foreach (var file in Directory.EnumerateFiles(Folder, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(Folder, recursive: true);
    }

    /// <summary>커밋마다 git을 부르면 이력이 길어지는 만큼 커밋이 느려진다.</summary>
    [TestMethod]
    public void ReadsTheWholeHistoryWithOneCall()
    {
        var calls = 0;
        var history = CommitsCommands.History(args =>
        {
            calls++;
            return Git(args);
        });
        Assert.HasCount(6, history!);
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public void GivesTheSameAnswerAsAskingAboutEachCommit()
    {
        static string[] Words(string output) => output.Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        static string[] Lines(string output) => output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var history = CommitsCommands.History(Git)!;
        CollectionAssert.AreEqual(Words(Git("rev-list", "--no-merges", "HEAD").Out), history.Select(c => c.Hash).ToArray());
        foreach (var commit in history)
        {
            Assert.AreEqual(Words(Git("rev-list", "--parents", "-n", "1", commit.Hash).Out).Skip(1).FirstOrDefault(), commit.Parent);
            CollectionAssert.AreEqual(Lines(Git("diff-tree", "--no-commit-id", "--name-only", "-r", "--root", commit.Hash).Out), commit.Changed, commit.Message);
            Assert.AreEqual(Git("show", "--no-patch", "--format=%B", commit.Hash).Out.TrimEnd(), commit.Message.TrimEnd());
        }
    }

    /// <summary>GitHub는 PR을 main과 합친 커밋에서 검사한다. 거기서도 main에 없는 커밋만, 오래된 것부터 본다.</summary>
    [TestMethod]
    public void ReadsOnlyWhatMainDoesNotHave()
    {
        Assert.IsEmpty(CommitsCommands.Unmerged(Git));
        Do("update-ref", "refs/remotes/origin/main", "HEAD^1~2");
        try
        {
            var messages = CommitsCommands.Unmerged(Git).Select(c => c.Message.Trim()).ToList();
            CollectionAssert.AreEquivalent((string[])["chore: change nothing", "docs: add a page", "docs: add another page"], messages);
            Assert.AreEqual("chore: change nothing", messages[0]);
        }
        finally
        {
            Do("update-ref", "-d", "refs/remotes/origin/main");
        }
    }

    [TestMethod]
    public void NothingToReadOutsideARepository() => Assert.IsNull(CommitsCommands.History(_ => (128, "", "fatal: not a git repository")));
}
