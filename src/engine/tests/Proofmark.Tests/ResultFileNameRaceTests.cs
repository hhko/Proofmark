using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;

namespace Proofmark.Tests;

/// <summary>
/// 결과 폴더의 새 이름 잡기(#187, PR #216). 이름이 같은 두 테스트 어셈블리가 함께 돌면 같은 세션의 같은 키로 새 파일을 동시에 만든다. 둘은 같은 번호를
/// 고르고, 하나만 그 이름을 얻고 다른 하나는 다음 번호로 가야 한다. 한쪽이 다른 쪽의 파일을 덮으면 그 목록이나 결과가 사라지고, 돌아서 통과한 property가
/// not-run이 된다.
/// 만드는 쪽마다 엔진 어셈블리를 따로 불러온 문맥에서 부른다. 프로세스 안의 잠금(<c>ResultFiles</c>의 경로별 잠금)이 문맥마다 따로라서, 다른 프로세스끼리
/// 겨루는 것과 같다. 한 문맥의 스레드끼리는 그 잠금이 줄을 세워 경쟁이 드러나지 않는다.
/// 덮어쓰지 않는 File.Move는 Windows에서 원자적이라 이 테스트는 Windows에서 늘 통과한다. Linux에서는 원자적이지 않다(WSL에서 두 스레드가 3000번 중
/// 810번 둘 다 성공). 그래서 red는 Linux CI에서만 보인다. 시드와 바퀴 수는 고정이다.
/// </summary>
[TestClass]
public sealed class ResultFileNameRaceTests
{
    const int Creators = 4;
    const int Rounds = 300;
    const int Seed = 216;

    /// <summary>
    /// 만드는 쪽 넷이 같은 키, 같은 세션, 같은 꼬리로 동시에 새 파일을 만든다. 바퀴마다 빈 폴더에서 시작하고, 시작은 Barrier로 맞추고 시드로 정한 만큼만 어긋나게
    /// 한다. 바퀴마다 만든 파일이 넷이고, 경로가 모두 다르고, 저마다 제가 쓴 바이트를 담아야 한다. 목록과 결과 꼬리를 번갈아 쓴다.
    /// </summary>
    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void Creators_racing_for_one_name_keep_every_file()
    {
        var image = File.ReadAllBytes(typeof(Prop).Assembly.Location);
        List<(AssemblyLoadContext Context, MethodInfo Create)> engines = [];
        for (var i = 0; i < Creators; i++)
        {
            var context = new AssemblyLoadContext(string.Create(CultureInfo.InvariantCulture, $"proofmark-engine-{i}"), isCollectible: true);
            var create = context.LoadFromStream(new MemoryStream(image)).GetType("Proofmark.ResultFiles", throwOnError: true)!
                .GetMethod("Create", BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(create, "Precondition: the engine copy has ResultFiles.Create.");
            engines.Add((context, create));
        }

        var random = new Random(Seed);
        var root = Directory.CreateTempSubdirectory("proofmark-names-");
        List<string> lost = [];
        try
        {
            for (var round = 0; round < Rounds; round++)
            {
                var folder = Path.Combine(root.FullName, round.ToString(CultureInfo.InvariantCulture));
                Directory.CreateDirectory(folder);
                var suffix = round % 2 == 0 ? ResultFormat.ListSuffix : ResultFormat.ResultSuffix;
                var spins = Enumerable.Range(0, Creators).Select(_ => random.Next(0, 200)).ToArray();
                var bytes = Enumerable.Range(0, Creators).Select(i => Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{{\"creator\":{i},\"round\":{round}}}\n"))).ToArray();
                var paths = new string?[Creators];
                var errors = new Exception?[Creators];
                using var start = new Barrier(Creators);
                var threads = Enumerable.Range(0, Creators).Select(i => new Thread(() =>
                {
                    try
                    {
                        start.SignalAndWait();
                        Thread.SpinWait(spins[i]);
                        paths[i] = (string)engines[i].Create.Invoke(null, [folder, "Shop.Tests", suffix, bytes[i], "shared session"])!;
                    }
                    catch (Exception error)
                    {
                        errors[i] = error;
                    }
                })).ToList();
                threads.ForEach(t => t.Start());
                threads.ForEach(t => t.Join());

                var files = Directory.GetFiles(folder, "*" + suffix);
                List<string> problems =
                [
                    .. errors.OfType<Exception>().Select(e => "threw " + (e.InnerException ?? e).Message),
                    .. files.Length == Creators ? [] : (string[])[string.Create(CultureInfo.InvariantCulture, $"{files.Length} files")],
                    .. paths.Distinct(StringComparer.Ordinal).Count() == Creators ? [] : (string[])["two creators got one path"],
                    .. Enumerable.Range(0, Creators)
                        .Where(i => paths[i] is not { } path || !File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes[i]))
                        .Select(i => string.Create(CultureInfo.InvariantCulture, $"creator {i} lost its file")),
                ];
                if (problems.Count > 0) lost.Add(string.Create(CultureInfo.InvariantCulture, $"round {round} ({suffix}): {string.Join("; ", problems)}"));
            }
        }
        finally
        {
            root.Delete(recursive: true);
            foreach (var (context, _) in engines) context.Unload();
        }

        Assert.IsEmpty(lost, $"{lost.Count} of {Rounds} rounds lost or overwrote a file:\n{string.Join("\n", lost.Take(20))}");
    }
}
