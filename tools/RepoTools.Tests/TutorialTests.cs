using System.Text.RegularExpressions;
using RepoTools.Core;
using T = RepoTools.Tutorials.Tutorials;

namespace RepoTools.Tests;

/// <summary>tutorial check의 순수 부분: region 추출과 내어쓰기, 경로 해석, 펜스, 명령 줄 나누기. 규칙별 위반 사례는 RuleCases에 있다.</summary>
[TestClass]
public sealed partial class TutorialTests
{
    [TestMethod]
    public void RegionIsDedentedByItsCommonIndentation()
    {
        const string source = "class A\n{\n#if X\n        #region r\n        int a;\n\n            int b;\n        #endregion\n#endif\n}\n";
        var (lines, problem) = T.Extract(source, "r");
        Assert.IsNull(problem);
        CollectionAssert.AreEqual(new[] { "int a;", "", "    int b;" }, lines);
    }

    [TestMethod]
    public void NestedRegionEndsAtItsOwnEndregion()
    {
        const string source = "#region outer\nA\n#region inner\nB\n#endregion\nC\n#endregion\nD\n";
        CollectionAssert.AreEqual(new[] { "A", "#region inner", "B", "#endregion", "C" }, T.Extract(source, "outer").Lines);
        CollectionAssert.AreEqual(new[] { "B" }, T.Extract(source, "inner").Lines);
    }

    [TestMethod]
    public void RegionProblems()
    {
        Assert.AreEqual("tutorial.regionMissing", T.Extract("#region a\n#endregion\n", "b").Problem);
        Assert.AreEqual("tutorial.regionTwice", T.Extract("#region a\n#endregion\n#region a\n#endregion\n", "a").Problem);
        Assert.AreEqual("tutorial.regionOpen", T.Extract("#region a\nx\n", "a").Problem);
        // 이름이 앞부분만 같은 region은 다른 region이다.
        Assert.AreEqual("tutorial.regionMissing", T.Extract("#region total-stub\n#endregion\n", "total").Problem);
    }

    [TestMethod]
    public void WholeFileDropsTrailingBlankLinesAndCarriageReturns()
    {
        CollectionAssert.AreEqual(new[] { "a", "", "b" }, T.Extract("\uFEFFa\r\n\r\nb\r\n\r\n", null).Lines);
    }

    [TestMethod]
    public void ResolveStaysInsideTheFolder()
    {
        Assert.AreEqual("tutorials/t/src/A.cs", T.Resolve("tutorials/t", "src/A.cs"));
        Assert.AreEqual("tutorials/t/src/A.cs", T.Resolve("tutorials/t", "./x/../src/A.cs"));
        Assert.IsNull(T.Resolve("tutorials/t", "../u/A.cs"));
        Assert.IsNull(T.Resolve("tutorials/t", "src/../../u/A.cs"));
        Assert.IsNull(T.Resolve("tutorials/t", "src/.."));
        Assert.IsNull(T.Resolve("tutorials/t", "/etc/passwd"));
        Assert.IsNull(T.Resolve("tutorials/t", "C:/x/A.cs"));
        Assert.IsNull(T.Resolve("tutorials/t", "src\\A.cs"));
    }

    [TestMethod]
    public void FencesCloseOnTheSameCharacterAndLength()
    {
        string[] lines = ["<!-- snippet: a.cs -->", "````markdown", "```csharp", "x", "```", "````", "~~~cs", "y", "~~~"];
        var fences = T.Fences(lines);
        Assert.HasCount(2, fences);
        Assert.AreEqual("markdown", fences[0].Language);
        Assert.IsNotNull(fences[0].Marker);
        CollectionAssert.AreEqual(new[] { "```csharp", "x", "```" }, fences[0].Body);
        Assert.AreEqual("cs", fences[1].Language);
        Assert.IsNull(fences[1].Marker);
    }

    [TestMethod]
    public void CountsSnippetsAndCommands()
    {
        const string readme = "<!-- snippet: a.txt -->\n```text\nhi\n```\n\n```sh\ndotnet proofmark test --record -- --project tests/A -p:RedStub=zero\n```\n";
        var problems = T.CheckReadme("tutorials/t/README.md", readme, p => p == "tutorials/t/a.txt" ? "hi\n" : null, out var snippets, out var commands);
        Assert.IsEmpty(problems);
        Assert.AreEqual(1, snippets);
        Assert.AreEqual(1, commands);
    }

    [TestMethod]
    public void CommandLinesSplitOnSpacesOutsideQuotes()
    {
        CollectionAssert.AreEqual(new[] { "report", "--results", "a b", "--project", "c" }, T.CommandArgs("  dotnet proofmark report --results \"a b\" --project 'c'"));
        CollectionAssert.AreEqual(new[] { "test", "--record", "--", "--project", "tests/A B", "-p:RedStub=zero" }, T.CommandArgs("dotnet proofmark test --record -- --project \"tests/A B\" -p:RedStub=zero"));
        Assert.IsNull(T.CommandArgs("dotnet test"));
        Assert.IsNull(T.CommandArgs("dotnet tool install Proofmark.Cli"));
    }

    [TestMethod]
    public void RedStubsInDeclaredOrder()
    {
        CollectionAssert.AreEqual(new[] { "zero", "negative" }, T.RedStubs("<Project><PropertyGroup><RedStubs> zero; negative </RedStubs></PropertyGroup></Project>"));
        Assert.IsEmpty(T.RedStubs("<Project />"));
    }

    [GeneratedRegex("case (?<cases>\"--[a-z-]+\"(?: or \"--[a-z-]+\")*)")]
    private static partial Regex CliCase();

    /// <summary>
    /// 도구의 인자 목록이 CLI의 인자 해석(src/collab/src/Program.cs)과 같다. CLI의 case 이름 전체가 report와 test(Q444) 두 목록을 합친 것과 같다.
    /// 실제 동작은 tutorial run이 README의 명령으로 본다.
    /// </summary>
    [TestMethod]
    public void ReportOptionsMatchTheCli()
    {
        var program = File.ReadAllText(Repo.P("src", "collab", "src", "Program.cs"));
        var cli = CliCase().Matches(program).SelectMany(m => Regex.Matches(m.Groups["cases"].Value, "\"(--[a-z-]+)\"").Select(x => x.Groups[1].Value)).ToHashSet();
        CollectionAssert.AreEquivalent(cli.ToList(), T.ReportOptions.Concat(T.TestOptions).Select(o => o.Name).Distinct().ToList());
    }

    /// <summary>Q444: 세션 없는 report는 판정하지 않으므로 README의 report 줄은 --results와 --session을 반드시 준다.</summary>
    [TestMethod]
    public void ReportRequiresResultsAndSession()
    {
        CollectionAssert.AreEquivalent(new[] { "--results", "--session" }, T.ReportOptions.Where(o => o.Required).Select(o => o.Name).ToList());
        Assert.IsTrue(T.ReportOptions.Single(o => o.Name == "--session").TakesValue);
    }

    /// <summary>Q444: proofmark test는 `--` 앞에서 --record와 --results만 받고, 둘 다 꼭 주지 않아도 된다. --results만 값을 받는다.</summary>
    [TestMethod]
    public void TestOptionsAreRecordAndResults()
    {
        CollectionAssert.AreEquivalent(new[] { "--record", "--results" }, T.TestOptions.Select(o => o.Name).ToList());
        Assert.IsFalse(T.TestOptions.Any(o => o.Required));
        Assert.IsTrue(T.TestOptions.Single(o => o.Name == "--results").TakesValue);
        Assert.IsFalse(T.TestOptions.Single(o => o.Name == "--record").TakesValue);
    }

    /// <summary>
    /// Q444: tutorial run은 dotnet test와 report를 따로 돌리지 않고 proofmark test 하나로 돈다. stub이 있으면 --record로 그 stub의 red를 기록하고,
    /// 테스트 프로젝트와 stub은 `--` 뒤 dotnet test 인자(--project, -p:RedStub=)로 넘긴다. 그 인자는 도구 자신의 README 명령 검사를 통과한다.
    /// </summary>
    [TestMethod]
    [DataRow("zero", DisplayName = "red with a stub")]
    [DataRow("", DisplayName = "green on the implementation")]
    public void TutorialRunUsesTheTestCommand(string stubName)
    {
        const string project = "tutorials/t/tests/A.Tests";
        var stub = stubName.Length == 0 ? null : stubName;
        var args = T.TestArgs(project, stub);
        var shown = string.Join(" ", args);

        Assert.AreEqual("test", args[0], shown);
        var separator = args.IndexOf("--");
        Assert.IsGreaterThan(0, separator, "The test project goes to dotnet test after --: " + shown);
        List<string> before = args[1..separator], after = args[(separator + 1)..];
        Assert.AreEqual(stub is not null, before.Contains("--record"), shown);
        var at = after.IndexOf("--project");
        Assert.IsTrue(at >= 0 && at + 1 < after.Count && after[at + 1] == project, shown);
        CollectionAssert.AreEqual(stub is null ? Array.Empty<string>() : ["-p:RedStub=" + stub], after.Where(a => a.StartsWith("-p:RedStub", StringComparison.Ordinal)).ToList(), shown);
        Assert.IsEmpty(T.ReportArgProblems("tutorial run", args));
    }
}
