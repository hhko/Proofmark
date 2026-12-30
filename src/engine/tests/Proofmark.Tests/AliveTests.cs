using System.Text;

namespace Proofmark.Tests;

/// <summary>
/// 도는 중인 property의 ID를 파일에 적어 둔다(<see cref="Alive"/>). 틀린 코드는 프로세스를 갑자기 끝낼 수 있고, 그때 누가 돌고 있었는지는 다른 프로세스만 읽을 수 있다. CLI는 그것만 빼고 다시 띄운다. 엉뚱한 이름이 남으면 그
/// property가 까닭 없이 결과를 잃고, 이름이 남지 않으면 모두 하나씩 다시 돌려야 한다.
/// 읽는 법은 <see cref="ResultFormat"/>에 적힌 대로다(<see cref="ChildProgram.Marks"/>).
/// 초안 밖 가정(테스트 에이전트): 자리에 다 들어가지 않는 ID는 앞부분만 남는다. 다른 property의 ID로 읽히지만 않으면 된다.
/// </summary>
[TestClass]
public sealed class AliveTests
{
    const string Special = "한글 \"quotes\"\nand a line";

    const string Program = """
        namespace Proofmark.Tests;

        using System.Buffers.Binary;
        using System.Diagnostics;
        using System.IO;
        using System.Linq;
        using System.Text;
        using System.Threading;

        static class Program
        {
            static readonly string File = RunVariables.Get(ResultFormat.StubPlanVariable) + ResultFormat.RunningSuffix;

            static void Main(string[] arguments)
            {
                switch (arguments[0])
                {
                    case "dies": Dies(); break;
                    case "long": Long(); break;
                    default: Ends(); break;
                }
            }

            static void Dies()
            {
                var ended = Alive.Begin("ended");
                Alive.Begin("running");
                Alive.Mark(Alive.Begin("stuck"), ResultFormat.RunningCut);
                var again = Alive.Begin("cut, then running again");
                Alive.Mark(again, ResultFormat.RunningCut);
                Alive.Mark(again, ResultFormat.RunningNow);
                Alive.End(ended);
                Alive.Begin("a longer name in the place of the ended one");
                Alive.Begin("한글 \"quotes\"\nand a line");
                Alive.Begin("twice");
                Alive.Begin("twice");
                var once = Alive.Begin("twice, ended once");
                Alive.Begin("twice, ended once");
                Alive.End(once);
                var cut = Alive.Begin("cut and ended");
                Alive.Mark(cut, ResultFormat.RunningCut);
                Alive.End(cut);
                Process.GetCurrentProcess().Kill();
                Thread.Sleep(Timeout.Infinite);
            }

            static void Long()
            {
                foreach (var id in (string[])["first", new('a', ResultFormat.RunningSize - 1), "second", new('b', ResultFormat.RunningSize), "third", new('가', ResultFormat.RunningSize), "fourth"]) Alive.Begin(id);
            }

            static void Ends()
            {
                var one = Alive.Begin("one");
                Say("one begins");
                var two = Alive.Begin("two");
                Say("two begins");
                Alive.End(one);
                Say("one ends");
                var three = Alive.Begin("three");
                Say("three begins");
                Alive.Mark(three, ResultFormat.RunningCut);
                Say("three is cut");
                Alive.End(two);
                Alive.End(three);
                Say("all end");

                var (before, mistakes) = (Count(), 0);
                var steps = Enumerable.Range(0, 5).Select(static _ =>
                {
                    var slot = Alive.Begin("step");
                    var begun = Count();
                    Alive.End(slot);
                    return (begun, Count());
                }).ToList();
                foreach (var (begun, ended) in steps)
                {
                    if (begun == before || ended == begun) mistakes++;
                    before = ended;
                }

                Told.Say("begins and ends that did not change the count", mistakes);

                mistakes = 0;
                var threads = Enumerable.Range(0, 16).Select(thread => new Thread(() =>
                {
                    using var file = Open();
                    var bytes = new byte[ResultFormat.RunningSize];
                    for (var round = 0; round < 300; round++)
                    {
                        var id = new string((char)('a' + thread), 1 + (round % 40));
                        var slot = Alive.Begin(id);
                        RandomAccess.Read(file.SafeFileHandle, bytes, (long)slot * bytes.Length);
                        if (bytes[0] != ResultFormat.RunningNow || Encoding.UTF8.GetString(bytes, 1, bytes.Length - 1).TrimEnd('\0') != id) Interlocked.Increment(ref mistakes);
                        Alive.End(slot);
                    }
                })).ToList();
                foreach (var thread in threads) thread.Start();
                foreach (var thread in threads) thread.Join();
                Told.Say("places taken by another one", mistakes);
                Told.Say("places", new FileInfo(File).Length / ResultFormat.RunningSize <= 1 + threads.Count);
                Say("the threads end");
                Alive.Finish();
                Say("the program ends");
            }

            static FileStream Open() => new(File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

            static long Count()
            {
                using var file = Open();
                var bytes = new byte[sizeof(long)];
                RandomAccess.Read(file.SafeFileHandle, bytes, ResultFormat.RunningCount);
                return BinaryPrimitives.ReadInt64LittleEndian(bytes);
            }

            /// <summary>도는 동안 다른 프로세스가 볼 것.</summary>
            static void Say(string when)
            {
                using var file = Open();
                var bytes = new byte[file.Length];
                file.ReadExactly(bytes);
                var running = bytes.Chunk(ResultFormat.RunningSize).Skip(1).Where(static slot => slot[0] != 0).Select(static slot => $"{Encoding.UTF8.GetString(slot, 1, slot.Length - 1).TrimEnd('\0')} {slot[0]}").Order(StringComparer.Ordinal);
                Told.Say(when, $"{bytes[0]}: {string.Join(", ", running)}");
            }
        }
        """;

    static readonly Lazy<byte[]> Image = new(static () => ChildProgram.Compile("Proofmark.Tests", Program));
    static readonly Lazy<ChildProgram> Dies = Of("dies"), Long = Of("long"), Ends = Of("ends");

    static Lazy<ChildProgram> Of(string argument) => new(() =>
    {
        ChildProgram child = new("Proofmark.Tests", ("Proofmark.Tests", Image.Value));
        var variables = child.Planned("Shop");
        // 같은 자리에 앞 프로세스가 적은 것이 남아 있다: 마쳤다는 표시와, 돌던 것 스물.
        var old = new byte[ResultFormat.RunningSize * 21];
        for (var at = ResultFormat.RunningSize; at < old.Length; at += ResultFormat.RunningSize) (old[at], old[at + 1]) = (ResultFormat.RunningNow, (byte)'o');
        old[0] = ResultFormat.RunningDone;
        File.WriteAllBytes(child.At("plan.json") + ResultFormat.RunningSuffix, old);
        return child.Run(variables, argument);
    });

    [ClassInitialize]
    public static void Start(TestContext context) => ChildProgram.StartAll([Dies, Long, Ends]);

    [ClassCleanup]
    public static void Clean() => ChildProgram.DeleteAll([Dies, Long, Ends]);

    /// <summary>프로세스가 갑자기 죽어도, 그때 돌던 것만 남는다. 끊는 중이던 것은 따로 안다. 끝난 것과 앞 프로세스의 것은 없다.</summary>
    [TestMethod]
    public void Those_running_when_the_process_dies_can_be_read()
    {
        var (isDone, running, cut) = Dies.Value.Marks();
        Assert.AreNotEqual(0, Dies.Value.ExitCode, Dies.Value.Said);
        Assert.IsFalse(isDone);
        string[] expected = ["a longer name in the place of the ended one", "cut, then running again", "running", "stuck", "twice", "twice", "twice, ended once", Special];
        CollectionAssert.AreEqual(expected, running, string.Join(" | ", running));
        CollectionAssert.AreEqual((string[])["stuck"], cut, string.Join(" | ", cut));
    }

    /// <summary>도는 동안에도 다른 프로세스가 읽을 수 있고, 끝난 것은 곧바로 지워진다. 마쳤다는 표시는 마지막에만 있다. 앞의 수가 0이면 아직이고, 2면 마쳤다.</summary>
    [TestMethod]
    [DataRow("one begins", "0: one 1")]
    [DataRow("two begins", "0: one 1, two 1")]
    [DataRow("one ends", "0: two 1")]
    [DataRow("three begins", "0: three 1, two 1")]
    [DataRow("three is cut", "0: three 3, two 1")]
    [DataRow("all end", "0: ")]
    [DataRow("the threads end", "0: ")]
    [DataRow("the program ends", "2: ")]
    public void Marks_follow_the_run(string when, string marks) => Assert.AreEqual(marks, Ends.Value[when]);

    /// <summary>스레드 여럿이 함께 시작하고 끝내도 저마다 제 자리를 쓰고, 끝난 자리는 다시 쓴다. 시작하고 끝낼 때마다 수가 달라져, 나아가고 있는지 밖에서 알 수 있다.</summary>
    [TestMethod]
    public void Each_one_has_its_own_place()
    {
        Assert.AreEqual("0", Ends.Value["places taken by another one"]);
        Assert.AreEqual("True", Ends.Value["places"]);
        Assert.AreEqual("0", Ends.Value["begins and ends that did not change the count"]);
        Assert.IsTrue(Ends.Value.Marks().IsDone, Ends.Value.Said);
    }

    /// <summary>자리에 꼭 맞는 ID는 그대로다. 더 긴 ID는 앞부분만 남고, 이웃의 자리를 망가뜨리지 않는다. 마쳤다고 적지 않고 끝난 프로세스에는 그 표시가 없다.</summary>
    [TestMethod]
    public void ID_longer_than_its_place_leaves_its_beginning()
    {
        var (isDone, running, _) = Long.Value.Marks();
        Assert.AreEqual(0, Long.Value.ExitCode, Long.Value.Said);
        Assert.IsFalse(isDone);
        Assert.HasCount(7, running);
        foreach (var id in (string[])["first", "second", "third", "fourth", new('a', ResultFormat.RunningSize - 1)]) Assert.Contains(id, running);
        foreach (var letter in (string[])["b", "가"])
        {
            var id = running.Single(one => one.StartsWith(letter, StringComparison.Ordinal));
            Assert.AreEqual("", id.Replace(letter, "", StringComparison.Ordinal), id);
            Assert.IsLessThan(ResultFormat.RunningSize, Encoding.UTF8.GetByteCount(id));
        }
    }
}
