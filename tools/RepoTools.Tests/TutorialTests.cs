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
        const string readme = "<!-- snippet: a.txt -->\n```text\nhi\n```\n\n```sh\ndotnet test\ndotnet proofmark report --results r\n```\n";
        var problems = T.CheckReadme("tutorials/t/README.md", readme, p => p == "tutorials/t/a.txt" ? "hi\n" : null, out var snippets, out var commands);
        Assert.IsEmpty(problems);
        Assert.AreEqual(1, snippets);
        Assert.AreEqual(1, commands);
    }

    [TestMethod]
    public void CommandLinesSplitOnSpacesOutsideQuotes()
    {
        CollectionAssert.AreEqual(new[] { "report", "--results", "a b", "--project", "c" }, T.CommandArgs("  dotnet proofmark report --results \"a b\" --project 'c'"));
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

    /// <summary>도구의 인자 목록이 CLI의 인자 해석(src/collab/src/Program.cs)과 같다. 실제 동작은 tutorial run이 README의 명령으로 본다.</summary>
    [TestMethod]
    public void ReportOptionsMatchTheCli()
    {
        var program = File.ReadAllText(Repo.P("src", "collab", "src", "Program.cs"));
        var cli = CliCase().Matches(program).SelectMany(m => Regex.Matches(m.Groups["cases"].Value, "\"(--[a-z-]+)\"").Select(x => x.Groups[1].Value)).ToHashSet();
        CollectionAssert.AreEquivalent(cli.ToList(), T.ReportOptions.Select(o => o.Name).ToList());
    }
}
