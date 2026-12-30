using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 링크를 지나는 경로로 연 앱의 파일. 폴더 하나에 이름이 둘(링크를 지나는 것 Link, 링크를 푼 것 Real)이라 허락한 이름과 앱이 부르는 이름이 다를 수 있다. 어느 이름으로 닿아도 판정이 같다.
/// 제품을 찾는지는 <see cref="EngineStubAppTests"/>가 본다. 다른 클래스의 앱은 macOS에서만 링크(임시 폴더의 /var) 아래에 있고, 거기서 .NET SDK가 깨지는 앱은 푼 경로에 있다. 그래서 여기서는 OS마다 링크를
/// 만들어 본다. SDK가 링크 아래에서 잃는 것(건너온 참조, 하위 폴더에서 배포하는 파일)은 이 앱에 두지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubLinkTests
{
    static DirectoryInfo folder = null!;
    static AppsRun run = null!;

    static string Real => Path.Combine(CliPackageTests.RealPath(folder.FullName), "real");

    static string Link => Path.Combine(folder.FullName, "link");

    [ClassInitialize]
    [Timeout(600_000, CooperativeCancellation = true)]
    public static void Build_the_app_behind_a_link_and_run_it_once(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var limit = Deadline(SetupLimit);
        folder = Directory.CreateTempSubdirectory("pm-linked-");
        Create();
        EngineStubRuleTests.MakeLink(Link, Real);
        Assert.IsNotNull(Directory.ResolveLinkTarget(Link, returnFinalTarget: false), "Precondition: the folder is a link.");
        run = AppsRun.Of(Link, "Linked.slnx");
    }

    [ClassCleanup]
    public static void Delete_the_app()
    {
        if (folder is null) return;
        // 링크만 먼저 지운다. 폴더째 지우다 링크를 따라가면 진짜 폴더를 두 번 지운다.
        if (Directory.Exists(Link)) Directory.Delete(Link);
        Delete(folder);
    }

    /// <summary>
    /// 맞는 property는 어느 이름으로 닿아도 증명된다: 앱 옆의 파일(배포한 것, 새로 쓴 것), 허락한 폴더, 구현 실행도 다시 쓴 옛 파일(Rewritten; stub 실행에서는 그 자리가 비어 있다).
    /// 허락한 폴더는 프로젝트에서의 상대 경로(Near)나 푼 경로(Far)로 적는다.
    /// </summary>
    [TestMethod]
    [DataRow("Linked.Beside")]
    [DataRow("Linked.Near.Link")]
    [DataRow("Linked.Near.Real")]
    [DataRow("Linked.Far.Link")]
    [DataRow("Linked.Far.Real")]
    [DataRow("Linked.Rewritten.Link")]
    [DataRow("Linked.Rewritten.Real")]
    public void Property_that_uses_its_own_files_is_proven(string id) => run.AssertProven(id);

    /// <summary>허락한 폴더에는 구현 실행이 쓴 것만 남는다. stub 실행은 그 폴더의 사본에 쓴다.</summary>
    [TestMethod]
    [DataRow("Near")]
    [DataRow("Far")]
    public void Allowed_folder_keeps_only_what_your_own_run_wrote(string allowed) =>
        CollectionAssert.AreEquivalent((string[])["build-Link.txt", "build-Real.txt"], Directory.GetFiles(Path.Combine(Real, allowed)).Select(Path.GetFileName).ToArray(), run.About($"Linked.{allowed}.Link") + "\n" + run.About($"Linked.{allowed}.Real"));

    /// <summary>
    /// 명령 전부터 있던 파일은 어느 이름으로 닿아도 stub 실행이 바꾸지 못한다. 구현 실행은 그대로 두고 틀린 답에서만 바꾸려 하면 막히고(Old), 구현 실행도 다시 쓴 것에는 구현 실행이 쓴 것이 남는다(Rewritten).
    /// </summary>
    [TestMethod]
    [DataRow("Link")]
    [DataRow("Real")]
    public void Stub_run_does_not_change_an_old_file(string name)
    {
        var id = "Linked.Old." + name;
        Assert.AreEqual("old", File.ReadAllText(Path.Combine(Real, "kept", $"Old{name}.txt")).Trim(), run.About(id));
        Assert.AreEqual("build", File.ReadAllText(Path.Combine(Real, "kept", $"Rewritten{name}.txt")), run.About("Linked.Rewritten." + name));
        Assert.AreEqual(NotProven, run.Cli.Verdict(id), run.About(id));
        CollectionAssert.AreEqual((string[])["blocked", "blocked"], run.Reasons(id), run.About(id));
    }

    /// <summary>
    /// 약한 property는 증명되지 않는다. Trace는 구현 실행이 한 이름으로 만든 파일을 다른 이름으로 찾아, 있으면 실패한다. 두 이름이 한 파일임을 모르면 그 실패가 거부로 세어진다.
    /// </summary>
    [TestMethod]
    [DataRow("Linked.Weak")]
    [DataRow("Linked.Trace.Link")]
    [DataRow("Linked.Trace.Real")]
    public void Weak_property_is_not_proven(string id)
    {
        run.AssertNoneProven("Linked", "Linked.Beside", id);
        Assert.IsTrue(run.Reasons(id) is ["passed" or "leftover", "passed" or "leftover"], $"It ran to its end on both stubs.\n{run.About(id)}");
    }

    static void Create()
    {
        Directory.CreateDirectory(Real);
        StubApps.Solution(Real, "Linked.slnx", ["Linked"]);
        Write(Real, "src/Calc/Calc.csproj", Library());
        Write(Real, "src/Calc/Calc.cs", """
            namespace Arith;

            public static class Calc
            {
                public static int Add(int a, int b) => a + b;
            }
            """);
        foreach (var name in (string[])["Near", "Far"]) Directory.CreateDirectory(Path.Combine(Real, name));
        foreach (var name in (string[])["OldLink", "OldReal", "RewrittenLink", "RewrittenReal"]) Write(Real, $"kept/{name}.txt", "old");
        Write(Real, "tests/Linked.Tests/beside.txt", "beside");
        Write(Real, "tests/Linked.Tests/Linked.Tests.csproj", TestProject("""
            <ProjectReference Include="../../src/Calc/Calc.csproj" />
            <None Update="beside.txt" CopyToOutputDirectory="PreserveNewest" />
            """, properties: $"{StubApps.NoExtensions}<ProofmarkStubFolders>../../Near;{Path.Combine(Real, "Far")}</ProofmarkStubFolders>"));
        Write(Real, "tests/Linked.Tests/Tests.cs", $$"""
            using System.Globalization;
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace LinkedTests;

            [TestClass]
            public sealed class Tests
            {
                const string Link = @"{{Link}}";
                const string Real = @"{{Real}}";

                static string Deployed => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "beside.txt")).Trim();

                /// 답을 파일에 쓰고 도로 읽어 단언한다.
                static void Keep(string file, int a)
                {
                    File.WriteAllText(file, Calc.Add(a, 1).ToString(CultureInfo.InvariantCulture));
                    Assert.AreEqual((a + 1).ToString(CultureInfo.InvariantCulture), File.ReadAllText(file));
                }

                /// 어디서 돌았는지가 파일의 이름에 남는다.
                static string In(string folder, string name) => Path.Combine(folder, $"{(Here.Copy ? "copy" : "build")}-{name}.txt");

            {{Property("Beside", "Beside", """
                Assert.AreEqual("beside", Deployed);
                Keep(Path.Combine(AppContext.BaseDirectory, "own.txt"), a);
                """)}}
            {{string.Concat(from allowed in (string[])["Near", "Far"] from name in (string[])["Link", "Real"] select Property($"{allowed}{name}", $"{allowed}.{name}", $"Keep(In(Path.Combine({name}, \"{allowed}\"), \"{name}\"), a);"))}}
            {{string.Concat(from name in (string[])["Link", "Real"] select Property($"Rewritten{name}", $"Rewritten.{name}", $"""
                File.WriteAllText(Path.Combine({name}, "kept", "Rewritten{name}.txt"), Here.Copy ? "copy" : "build");
                Assert.AreEqual(a + 1, Calc.Add(a, 1));
                """))}}
            {{string.Concat(from name in (string[])["Link", "Real"] select Property($"Old{name}", $"Old.{name}", $"""
                var answer = Calc.Add(a, 1);
                if (answer != a + 1) File.WriteAllText(Path.Combine({name}, "kept", "Old{name}.txt"), "changed");
                Assert.AreEqual(a + 1, answer);
                """))}}
            {{string.Concat(from names in ((string Looks, string Makes)[])[("Link", "Real"), ("Real", "Link")] select $"    static bool? seen{names.Looks};\n\n" + Property($"Trace{names.Looks}", $"Trace.{names.Looks}", $"""
                _ = Calc.Add(a, 1);
                seen{names.Looks} ??= File.Exists(Path.Combine({names.Looks}, "trace-{names.Looks}.txt"));
                File.WriteAllText(Path.Combine({names.Makes}, "trace-{names.Looks}.txt"), "made by a run");
                Assert.IsFalse(seen{names.Looks}.Value, "a file of an earlier run is there");
                """))}}
            {{Property("Weak", "Weak", """
                _ = Calc.Add(a, 1);
                Assert.AreEqual("beside", Deployed);
                """)}}
            }
            """);

        static string Property(string method, string id, string body) => $$"""
                [TestMethod, Proposition(Id = "Linked.{{id}}")]
                public void {{method}}() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    {{body.ReplaceLineEndings("\n        ")}}
                }, new PropertyOptions { Examples = 10 });

            """;
    }
}
