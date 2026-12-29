using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Proofmark.Tests;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #315: 사용자의 폴더(문서, 음악 등)가 어디인지 묻는 <c>Environment.GetFolderPath</c>는, Create를 넘기면 없는 폴더를 .NET이 스스로 만든다. 부르는 코드에는 경로가 없다. 틀린 코드를 돌릴 때도 새로 생긴 폴더는 지우게 적고, 진짜 코드가 만든
/// 폴더는 이 실행의 빈 폴더로 시작하고, 허락한 폴더에는 새 폴더가 생기지 않아야 한다. 감싸는 쪽(<see cref="DiskProbe"/>)과 막는 쪽(엔진)이 함께 지키는 일이라, 작은 프로그램을 감싸 엔진과 함께 자식 프로세스로 돌린다.
/// 그 폴더의 자리를 환경 변수로 옮길 수 있는 Linux와 macOS에서만 돌린다. Windows에서 돌리면 이 컴퓨터 사용자의 진짜 폴더가 생긴다. 그래도 .NET이 다른 자리를 말하면 만들지 않고 그 자리를 답한다.
/// </summary>
[TestClass]
public sealed class SpecialFolderTests
{
    /// <summary>자식 프로그램. 어셈블리의 이름이 이 시험과 같아 엔진의 internal을 쓴다. 인자는 폴더의 이름과 자리를 번갈아 적은 것이다. 자리마다 답을 한 줄로 말한다.</summary>
    const string Program = """
        namespace Outside;

        using System.IO;
        using System.Linq;
        using System.Text.Json;

        static class Program
        {
            static void Main(string[] args)
            {
                // 생성된 모듈 초기화가 하는 일.
                StubRun.Prepare();
                for (var i = 0; i < args.Length; i += 2) Console.WriteLine($"{i / 2}\t{JsonEncodedText.Encode(Again(Enum.Parse<Environment.SpecialFolder>(args[i]), args[i + 1]))}");
            }

            // 보낸 것의 자리가 도중에 바뀌면 그 실행은 버리고 처음부터 다시 한다(엔진의 Judgement).
            static string Again(Environment.SpecialFolder folder, string place)
            {
                for (var shifts = 0; ; shifts++)
                {
                    StubRun.ForgetUnowned();
                    string answer;
                    try
                    {
                        answer = Work(folder, place);
                    }
                    catch (Exception error)
                    {
                        answer = StubBlockedException.In(error) is { } stopped ? $"stopped: {stopped.What}" : $"{error.GetType().Name}: {error.Message}";
                    }

                    if (shifts == StubShadow.MostShifts || !StubShadow.TakeShift()) return answer;
                    StubShadow.Renew();
                }
            }

            // 돌려받은 경로, 그 안에 있던 것, 거기에 새로 쓰고 다시 읽은 것.
            static string Work(Environment.SpecialFolder folder, string place)
            {
                // 사용자의 홈은 이 변수가 정한다.
                if (folder == Environment.SpecialFolder.UserProfile) Environment.SetEnvironmentVariable("HOME", place);
                if (Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify) is var at && at != place) return "elsewhere: " + at;
                var path = Environment.GetFolderPath(folder, Environment.SpecialFolderOption.Create);
                var found = string.Join(' ', Directory.GetFiles(path).Select(Path.GetFileName));
                File.WriteAllText(Path.Combine(path, "new"), "mine");
                return $"{path} [{found}] {File.ReadAllText(Path.Combine(path, "new"))}";
            }
        }
        """;

    /// <summary>
    /// 폴더의 자리와, Linux에서 그 자리를 가리키게 하는 이름 둘(.NET의 것과 user-dirs.dirs의 것). fresh의 것은 없던 폴더, old의 것은 이 명령 전부터 있던 폴더, born의 것은 진짜 코드가 만든 폴더, allowed는 테스트 프로젝트가 허락한 폴더다.
    /// 있던 폴더에는 file이 있다. 그다음은 보통 실행의 답과 틀린 코드를 돌리는 실행의 답이다. null이면 막는다.
    /// </summary>
    static readonly (string Place, Environment.SpecialFolder Folder, string Key, string Usual, string? Answer)[] Rows =
    [
        ("fresh/documents", Environment.SpecialFolder.MyDocuments, "DOCUMENTS", "[] mine", "[] mine"),
        ("fresh/deep/desktop", Environment.SpecialFolder.Desktop, "DESKTOP", "[] mine", "[] mine"),
        ("old/templates", Environment.SpecialFolder.Templates, "TEMPLATES", "[file] mine", "[file] mine"),
        ("born/music", Environment.SpecialFolder.MyMusic, "MUSIC", "[file] mine", "[] mine"),
        ("allowed/videos", Environment.SpecialFolder.MyVideos, "VIDEOS", "[file] mine", "[file] mine"),
        // 폴더는 .NET이 진짜 폴더에 만든다. 이 실행의 사본으로 보낼 수 없다.
        ("allowed/pictures", Environment.SpecialFolder.MyPictures, "PICTURES", "[] mine", null),
    ];

    static IEnumerable<(string Place, string Answer)> UsualRows => Rows.Select(static row => (row.Place, row.Usual));

    static IEnumerable<(string Place, string Answer)> StubRows => Rows.Where(static row => row.Answer is not null).Select(static row => (row.Place, row.Answer!));

    /// <summary>자식 프로세스 하나와 그것이 만나는 폴더들. 시각은 고치지 않고 차례로 만들어 가른다: Linux에서는 생긴 시각을 정할 수 없다.</summary>
    sealed class World
    {
        static readonly string[] Outside = ["fresh", "old", "born", "allowed", "home"];
        readonly Dictionary<int, string> answers = [];
        readonly string root = FolderCopy.Real(Directory.CreateTempSubdirectory("proofmark-special-folder-").FullName);
        readonly string said;

        /// <param name="isStub">틀린 코드를 돌리는 실행처럼 감싸고 엔진의 변수를 준다. 아니면 감싸지 않은 프로그램을 그대로 돌린다.</param>
        public World(bool isStub)
        {
            foreach (var folder in (string[])["copy", "original", "temporary", "sent", "config", .. Outside]) Directory.CreateDirectory(At(folder));
            File.WriteAllBytes(At("copy/Proofmark.Cli.Tests.dll"), isStub ? DiskProbe.Wrap(Image.Value, definitions: new([.. Definitions.Shared])) : Image.Value);
            File.Copy(typeof(Prop).Assembly.Location, At("copy/Proofmark.dll"));
            File.WriteAllText(At("copy/Proofmark.Cli.Tests.runtimeconfig.json"), "{\"runtimeOptions\":{\"framework\":{\"name\":\"Microsoft.NETCore.App\",\"version\":\"" + Environment.Version.ToString(3) + "\"}}}"); // glossary-ignore: .NET의 설정 파일
            File.WriteAllLines(At("config/user-dirs.dirs"), Rows.Select(row => $"XDG_{row.Key}_DIR=\"{At(row.Place)}\""));
            foreach (var row in Rows.Where(static row => row.Usual.Contains("file", StringComparison.Ordinal) && !row.Place.StartsWith("born", StringComparison.Ordinal))) Fill(row.Place);
            Thread.Sleep(30);
            var began = DateTime.UtcNow;
            Thread.Sleep(30);
            Fill("born/music");
            var before = Look();
            var (exitCode, stdout, errors) = Harness.Process("dotnet", ["exec", At("copy/Proofmark.Cli.Tests.dll"), .. Rows.SelectMany(row => (string[])[$"{(OperatingSystem.IsLinux() ? row.Folder : Environment.SpecialFolder.UserProfile)}", At(row.Place)])], Variables(isStub, began), root);
            foreach (var line in Encoding.UTF8.GetString(stdout).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => line.TrimEnd('\r').Split('\t')))
                if (line is [var index, var answer]) answers[int.Parse(index, CultureInfo.InvariantCulture)] = JsonDocument.Parse($"\"{answer}\"").RootElement.GetString()!;
            said = $"The program ended with {exitCode}.\n{errors}";
            var after = Look();
            Changed = string.Join("\n", before.Where(one => !after.TryGetValue(one.Key, out var now) || now != one.Value).Select(static one => one.Key));
            New = [.. after.Keys.Except(before.Keys)];
            Listed = isStub ? [.. File.ReadLines(At("made")).Select(line => NameOf(JsonDocument.Parse(line).RootElement.GetString()!))] : [];
        }

        /// <summary>프로그램이 돌기 전에 있던 것 가운데 달라지거나 없어진 것.</summary>
        public string Changed { get; }

        /// <summary>새로 생긴 것.</summary>
        public List<string> New { get; }

        /// <summary>CLI가 지우게 적은 것.</summary>
        public HashSet<string> Listed { get; }

        /// <summary>그 자리의 답. 경로는 이 안의 이름으로 적는다.</summary>
        public string Of(string place) => answers.TryGetValue(Array.FindIndex(Rows, row => row.Place == place), out var answer) ? answer.Replace(root + Path.DirectorySeparatorChar, "", StringComparison.Ordinal) : throw new AssertFailedException(said);

        public void Delete() => Directory.Delete(root, recursive: true);

        string At(string path) => Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));

        string NameOf(string path) => Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');

        void Fill(string place) => File.WriteAllText(Path.Combine(Directory.CreateDirectory(At(place)).FullName, "file"), "real");

        /// <summary>바깥의 폴더들에 있는 것의 이름과 내용.</summary>
        Dictionary<string, string> Look() => Outside.SelectMany(folder => new DirectoryInfo(At(folder)).EnumerateFileSystemInfos("*", SearchOption.AllDirectories)).ToDictionary(entry => NameOf(entry.FullName), static entry => entry is FileInfo ? File.ReadAllText(entry.FullName) : "folder", StringComparer.Ordinal);

        /// <summary>사용자의 폴더를 이 안으로 옮기는 것과, CLI가 stub 호스트에 주는 것(CLI의 HostRun).</summary>
        Dictionary<string, string?> Variables(bool isStub, DateTime began)
        {
            Dictionary<string, string?> variables = new(StringComparer.Ordinal) { ["HOME"] = At("home"), ["XDG_CONFIG_HOME"] = At("config"), ["TMPDIR"] = At("temporary") + "/" };
            foreach (var row in Rows) variables[$"XDG_{row.Key}_DIR"] = null;
            if (!isStub) return variables;
            FolderCopy.MakeStable(At("allowed"), At("master"), began);
            File.WriteAllText(At("shadows"), JsonSerializer.Serialize((string[])[At("allowed"), At("master")]) + "\n");
            File.WriteAllText(At("plan"), """{"single":false,"without":[],"products":{},"properties":[]}""");
            File.WriteAllText(At("left-before"), "");
            variables[ResultFormat.StubVariable] = "0";
            variables[ResultFormat.StubPlanVariable] = At("plan");
            variables[ResultFormat.StubDiskVariable] = string.Create(CultureInfo.InvariantCulture, $"{began.Ticks}\n{At("copy")}\n{At("original")}");
            variables[ResultFormat.StubPathsVariable] = $"{At("stops")}\n{At("made")}\n{At("left-before")}";
            variables[ResultFormat.StubAllowVariable] = "\n" + At("allowed");
            variables[ResultFormat.StubShadowVariable] = $"{At("sent")}\n{At("shadows")}\n";
            variables[ResultFormat.StubTemporaryVariable] = At("temporary");
            return variables;
        }
    }

    static readonly Lazy<byte[]> Image = new(static () =>
    {
        var compiled = Sample.Compilation([("/repo/Program.cs", Program)], "Proofmark.Cli.Tests");
        // 이 시험의 어셈블리는 이름이 같아 참조할 수 없다.
        compiled = compiled.WithReferences(compiled.References.Where(static one => Path.GetFileNameWithoutExtension(one.Display) != "Proofmark.Cli.Tests")).WithOptions(compiled.Options.WithOutputKind(OutputKind.ConsoleApplication));
        using var image = new MemoryStream();
        var emitted = compiled.Emit(image);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        return image.ToArray();
    });

    static readonly Lazy<World> Plain = new(static () => new(isStub: false)), Watched = new(static () => new(isStub: true));

    [TestInitialize]
    public void Skip_where_the_folders_cannot_be_moved()
    {
        if (OperatingSystem.IsWindows()) Assert.Inconclusive("Windows keeps the user's folders in the registry, so this would make real ones.");
    }

    [ClassCleanup]
    public static void Delete()
    {
        foreach (var world in (Lazy<World>[])[Plain, Watched])
            if (world.IsValueCreated) world.Value.Delete();
    }

    /// <summary>보통 실행의 답. 이것이 틀리면 아래의 시험은 아무것도 말하지 못한다.</summary>
    [TestMethod]
    [DynamicData(nameof(UsualRows))]
    public void Usual_run_answers_this(string place, string answer) => Assert.AreEqual($"{place} {answer}", Plain.Value.Of(place));

    /// <summary>틀린 코드를 돌릴 때도 같은 경로를 받고, 거기에 쓴 것이 다시 읽힌다. 진짜 코드가 남긴 것만 보이지 않는다.</summary>
    [TestMethod]
    [DynamicData(nameof(StubRows))]
    public void Stub_run_gets_the_same_folder(string place, string answer) => Assert.AreEqual($"{place} {answer}", Watched.Value.Of(place));

    [TestMethod]
    public void New_folder_is_not_made_in_an_allowed_folder()
    {
        var answer = Watched.Value.Of("allowed/pictures");
        Assert.StartsWith("stopped: ", answer);
        Assert.Contains("allowed/pictures", answer);
    }

    /// <summary>제자리에 새로 생긴 것은 CLI가 지우게 모두 적는다. 위의 폴더부터 만들었으면 그것도 적는다. 진짜 코드가 만든 폴더와 허락한 폴더에는 아무것도 생기지 않는다.</summary>
    [TestMethod]
    public void New_folders_are_listed_for_removal()
    {
        var world = Watched.Value;
        Assert.AreEqual("", string.Join("\n", world.New.Except(world.Listed)), "These would stay.");
        Assert.AreEqual("", string.Join("\n", world.New.Where(static name => name.Split('/')[0] is "born" or "allowed")), "These are in the real folders.");
        Assert.Contains("fresh/documents", world.Listed);
        Assert.Contains("fresh/deep", world.Listed);
        Assert.DoesNotContain("old/templates", world.Listed);
    }

    [TestMethod]
    public void Real_folders_stay_as_they_were() => Assert.AreEqual("", Watched.Value.Changed);
}
