using Microsoft.CodeAnalysis;

namespace Proofmark.Tests;

/// <summary>
/// 우리 공개 형식의 이름은 네 테스트 프레임워크의 것과 겹치지 않는다(#348, Q671). 프레임워크는 제 이름들을 모든 파일에 들여오므로, 같은 이름이 있으면 사용자의 앱이 CS0104로 빌드되지 않는다.
/// 프레임워크의 버전을 올렸을 때 겹치는 이름이 생기면 여기서 드러난다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>네임스페이스와 관계없이 이름만 견준다. 지금 들여오지 않는 네임스페이스도 사용자가 using으로 적을 수 있다.</item>
/// <item>형식 인자의 수가 달라도(Gen과 Gen&lt;T&gt;) 겹친 것으로 본다. 컴파일러는 가리지만 읽는 사람은 헷갈린다.</item>
/// <item>다른 형식 안에 든 형식은 보지 않는다.</item>
/// </list>
/// </summary>
[TestClass]
public sealed class ToolNamesTests
{
    [TestMethod]
    [DataRow("MSTest")]
    [DataRow("xUnit")]
    [DataRow("NUnit")]
    [DataRow("TUnit")]
    public void Our_public_names_are_not_names_of_the_tool(string tool)
    {
        var ours = typeof(Prop).Assembly.GetExportedTypes().Where(t => !t.IsNested).SelectMany(t => Written(t.FullName!).Select(name => (Name: name, Type: t.FullName!))).ToLookup(t => t.Name, t => t.Type, StringComparer.Ordinal);
        Assert.IsTrue(ours.Contains("Proposition") && ours.Contains("Prop") && ours.Contains("Gen"), "Precondition: our names were read: " + string.Join(", ", ours.Select(o => o.Key)));

        List<string> shared = [];
        var seen = 0;
        foreach (var file in ToolPackages.Named(tool).Files)
        {
            var theirs = ToolPackages.PublicTypes(file);
            seen += theirs.Count;
            shared.AddRange(theirs.SelectMany(type => Written(type).Where(ours.Contains).Select(name => $"{name}: {string.Join(", ", ours[name])} and {type} ({Path.GetFileName(file)})")));
        }

        Assert.IsGreaterThan(0, seen, $"Precondition: the assemblies of {tool} have public types.");
        Assert.IsEmpty(shared, $"{tool} has public types with our names, so its users cannot write them (CS0104). Rename ours:\n{string.Join("\n", shared)}");
    }

    /// <summary>소스에 적는 이름들. 특성은 Attribute를 떼고도 적는다.</summary>
    static IEnumerable<string> Written(string type)
    {
        var name = type[(type.LastIndexOf('.') + 1)..].Split('`')[0];
        return name.EndsWith("Attribute", StringComparison.Ordinal) && name.Length > "Attribute".Length ? [name, name[..^"Attribute".Length]] : [name];
    }

    /// <summary>프레임워크가 들여오는 이름과 SDK의 ImplicitUsings가 모두 있는 앱에서, 앞에 아무것도 붙이지 않은 [Requirement]이 빌드되고 등록된 요구사항에 실린다.</summary>
    [TestMethod]
    [DataRow("MSTest")]
    [DataRow("xUnit")]
    [DataRow("NUnit")]
    [DataRow("TUnit")]
    public void A_requirement_is_written_by_its_short_name(string tool)
    {
        var framework = ToolPackages.Named(tool);
        const string Implicit = "global using System.Collections.Generic;\nglobal using System.IO;\nglobal using System.Linq;\nglobal using System.Net.Http;\nglobal using System.Threading;\n";
        var compilation = Sample.Compilation(
        [
            ("/repo/tests/obj/GlobalUsings.g.cs", ""),
            ("/repo/tests/Props.cs", $$"""
                {{(tool == "MSTest" ? "[TestClass]" : "")}}
                public sealed class Props
                {
                    [{{framework.Test}}, Proposition(Id = "Sample.P")]
                    [Requirement("req~a~1")]
                    public void P() => Prop.Check(d => _ = d.Draw(Gen.Bool()));
                }
                """),
        ], references: tool == "MSTest" ? [] : framework.Files.Concat(framework.Beside).Select(f => MetadataReference.CreateFromFile(f)));
        // global using은 파일의 다른 using보다 앞에 있어야 하므로 작업대의 using 없이 넣는다.
        compilation = compilation.ReplaceSyntaxTree(compilation.SyntaxTrees.First(), Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(Implicit + framework.Usings, Sample.ParseOptions, "/repo/tests/obj/GlobalUsings.g.cs", System.Text.Encoding.UTF8));

        var build = Sample.Run(Sample.Driver().AddGenerators([.. framework.Generators]), compilation).Build;

        Assert.IsEmpty(build.Errors, string.Join("\n", build.Errors));
        // TUnit의 생성기도 특성을 옮겨 적으므로 우리 등록 줄만 본다.
        var registered = build.GeneratedText.Split('\n').Single(line => line.Contains("Proofmark.PropertyRegistry.Register(", StringComparison.Ordinal));
        StringAssert.Contains(registered, "\"Sample.P\"");
        StringAssert.Contains(registered, "new string[] { \"req~a~1\" }");
    }

    /// <summary>TUnit이 들여오는 이름이 위의 앱에 정말 있는가. 없으면 겹치는 이름이 있어도 빌드된다.</summary>
    [TestMethod]
    public void The_TUnit_app_has_the_names_TUnit_brings() => StringAssert.Contains(ToolPackages.TUnit.Usings, "global using TUnit.Core;\n");
}
