using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Proofmark.Tests;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #226: 사용자의 테스트가 끝나면 <see cref="TestHosts"/>는 듣는 스레드에게 끝났다고 알리고 곧 끝난다. 이 신호가 사라지면 듣는 스레드가 오지 않을 앱을 기다리고, 도구는 한도(10초)를 다 쓴 뒤에야 다음 일로 간다. 판정은 같으므로 시간을
/// 재지 않으면 보이지 않는다.
/// 신호가 사라지던 때는 듣는 스레드가 새 파이프를 만들고 기다리기 시작하기 전이다. 코어가 넉넉하면 백 번에 한 번쯤이고, 코어가 하나면 끝내려고 기다리던 쪽이 바로 그 순간에 깨어나 앞지르므로 거의 매번이다. 그래서 운에 기대지 않게
/// 코어 하나만 쓰는 작은 프로그램을 따로 띄워 그 안에서 되풀이한다. 이 프로세스의 코어를 줄이면 함께 도는 다른 시험이 느려진다.
/// </summary>
[TestClass]
public sealed class TestHostsEndTests
{
    /// <summary>자식 프로그램. 어셈블리의 이름이 이 시험과 같아 CLI의 internal을 쓴다. 인자는 되풀이할 수, 그만둘 시간(ms), 앱마다의 연락이다. 바퀴마다 걸린 시간과 들은 앱의 수, 문제를 한 줄로 말한다.</summary>
    const string Program = """
        namespace Outside;

        using System.Diagnostics;
        using System.Globalization;
        using System.IO.Pipes;
        using System.Text;
        using Proofmark.Cli;

        static class Program
        {
            static void Main(string[] args)
            {
                using var process = Process.GetCurrentProcess();
                // 다른 프로그램이 같은 코어를 쓰느라 늦어지는 시간은 빼고 잰다. Unix에서는 권한이 있어야 앞설 수 있다.
                if (OperatingSystem.IsWindows()) process.PriorityClass = ProcessPriorityClass.High;
                // macOS는 쓸 코어를 정하지 못한다.
                if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
                {
                    var allowed = process.ProcessorAffinity;
                    process.ProcessorAffinity = allowed & -allowed;
                }

                var (rounds, most) = (int.Parse(args[0], CultureInfo.InvariantCulture), int.Parse(args[1], CultureInfo.InvariantCulture));
                for (var round = 0; round < rounds; round++)
                {
                    using TestHosts hosts = new();
                    foreach (var notice in args[2..]) Tell(hosts.Pipe, notice);
                    var clock = Stopwatch.StartNew();
                    var (found, problems) = hosts.Finish();
                    hosts.Dispose();
                    var took = clock.ElapsedMilliseconds;
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{took}\t{found.Count}\t{string.Join("; ", problems)}"));
                    if (took > most) break;
                }
            }

            // 엔진이 앱이 뜰 때 하는 그대로다: 두 방향으로 잇고, 한 줄을 쓰고, 도구가 닫을 때까지 기다린다.
            static void Tell(string pipe, string notice)
            {
                using NamedPipeClientStream stream = new(".", pipe, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
                stream.Connect(10_000);
                stream.Write(Encoding.UTF8.GetBytes(notice + "\n"));
                stream.Flush();
                stream.ReadByte();
            }
        }
        """;

    /// <summary>되풀이하는 수. 고치기 전의 코드는 첫 바퀴에서 떨어졌다.</summary>
    const int Rounds = 100;

    /// <summary>한 바퀴의 한도. 도구의 한도(10초)보다 넉넉히 짧고, 바쁜 컴퓨터에서 가장 오래 걸린 바퀴(0.3초)보다 넉넉히 길다.</summary>
    static readonly TimeSpan Most = TimeSpan.FromSeconds(3);

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(0, DisplayName = "no app told anything")]
    [DataRow(1, DisplayName = "one app told")]
    [DataRow(3, DisplayName = "three apps told")]
    public void Listening_ends_soon_after_the_tests_end(int apps)
    {
        var folder = Directory.CreateTempSubdirectory("proofmark-end-").FullName;
        try
        {
            var program = Path.Combine(folder, "Proofmark.Cli.Tests.dll");
            File.WriteAllBytes(program, Image.Value);
            foreach (var used in (Type[])[typeof(TestHosts), typeof(Prop)]) File.Copy(used.Assembly.Location, Path.Combine(folder, Path.GetFileName(used.Assembly.Location)));
            File.WriteAllText(Path.ChangeExtension(program, "runtimeconfig.json"), "{\"runtimeOptions\":{\"framework\":{\"name\":\"Microsoft.NETCore.App\",\"version\":\"" + Environment.Version.ToString(3) + "\"}}}"); // glossary-ignore: .NET의 설정 파일

            var (exitCode, stdout, errors) = Harness.Process("dotnet", ["exec", program, $"{Rounds}", string.Create(CultureInfo.InvariantCulture, $"{Most.TotalMilliseconds:0}"), .. Enumerable.Range(0, apps).Select(Notice)], workingDirectory: folder);

            Assert.AreEqual(0, exitCode, errors);
            List<string[]> rounds = [.. Encoding.UTF8.GetString(stdout).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => line.TrimEnd('\r').Split('\t'))];
            var longest = rounds.Max(static round => TimeSpan.FromMilliseconds(int.Parse(round[0], CultureInfo.InvariantCulture)));
            Assert.IsLessThan(Most, longest, $"Round {rounds.Count} of {Rounds} waited for an app that never comes.");
            Assert.HasCount(Rounds, rounds);
            // 빨리 끝나려고 이미 들은 것을 버리지 않는다.
            Assert.AreEqual($"{apps} ", string.Join("\n", rounds.Select(static round => $"{round[1]} {round[2]}").Distinct()));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    static string Notice(int app) => JsonSerializer.Serialize(new Dictionary<string, object>
    {
        ["host"] = Guid.NewGuid().ToString("N"),
        ["stubRuns"] = 1,
        ["build"] = Guid.NewGuid(),
        ["run"] = Guid.NewGuid(),
        ["location"] = $"/apps/App{app}/App{app}.dll",
        ["process"] = "/usr/bin/dotnet",
        ["entry"] = $"App{app}",
        ["started"] = DateTime.UtcNow.Ticks,
        ["directory"] = "/apps",
        ["base"] = $"/apps/App{app}",
        ["deps"] = "",
        ["arguments"] = new[] { "--no-progress" },
        ["environment"] = new Dictionary<string, string> { ["PATH"] = "/usr/bin" },
    });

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
}
