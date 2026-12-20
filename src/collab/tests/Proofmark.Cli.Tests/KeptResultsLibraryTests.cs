using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 테스트 어셈블리는 불러올 때 참조한, property가 있는 라이브러리의 목록도 남긴다(Q490, #187). 그 때문에 이전에 돌던 테스트 프로젝트가 돌지 못하게
/// 되면 안 된다. 테스트 어셈블리와 라이브러리를 사용자의 두 프로젝트처럼 따로 컴파일한다. 실제 솔루션은 <see cref="KeptResultsCommandTests"/>가 본다.
/// 환경 변수와 AppContext를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class KeptResultsLibraryTests
{
    const string Own = "Sample.Library.Own";
    const string Shared = "Sample.Library.Shared";
    const string RefuteKey = "proofmark-test-refute";
    const string ReadyKey = "proofmark-test-ready";

    const string Body = $$"""
        Prop.Check(d =>
            {
                d.Draw(Gen.Int(0, 10));
                if (AppContext.GetData("{{RefuteKey}}") is not null) Microsoft.VisualStudio.TestTools.UnitTesting.Assert.Fail("refuted");
            })
        """;

    static string Library(string member = "") => $$"""
        namespace Lib;
        public static class Contract
        {
            public static int Value => 1;
            {{member}}
            [Proposition(Id = "{{Shared}}")]
            public static void Check() => {{Body}};
        }
        """;

    /// <summary>제 property 하나(P0)와, 부르면 라이브러리의 property를 돌리는 메서드(P1)가 있는 테스트 프로젝트. 이름이 다르면 ID도 다르다.</summary>
    static Build Tests(string name, string library) => Build.FromSource([(Proofmark.Tests.Sample.DefaultPath, $$"""
        namespace Built;
        public static class Props
        {
            [Proposition(Id = "{{Own}}.{{name}}")]
            public static void P0() => {{Body}};
            public static void P1() => Lib.Contract.Check();
            public static int P2() => Lib.Contract.Value;
        }
        """)], [$"{Own}.{name}", Shared, "value"], name, product: [("/repo/lib/Contract.cs", library)]);

    static void With(string key, object? value, Action action)
    {
        var saved = AppContext.GetData(key);
        AppContext.SetData(key, value);
        try
        {
            action();
        }
        finally
        {
            AppContext.SetData(key, saved);
        }
    }

    static Build InFolder(string results, Func<Build> load)
    {
        Build? build = null;
        WithVariable(ResultsVariable, results, () => InSession(results, () => build = load()));
        return build!;
    }

    /// <summary>
    /// 라이브러리의 모듈 초기화가 테스트 프로젝트의 준비([AssemblyInitialize])를 기다린다. 준비 뒤에 라이브러리를 처음 쓰면 돈다. 어셈블리를 불러올 때 라이브러리의
    /// 초기화를 앞당겨 돌리면 준비 전이라 던지고, 런타임이 그 실패를 기억해 준비한 뒤에도 라이브러리를 쓸 수 없다.
    /// </summary>
    [TestMethod]
    public void Library_that_is_first_used_after_the_setup_of_the_tests_still_works()
    {
        const string Initializer = $$"""
            [System.Runtime.CompilerServices.ModuleInitializer]
            public static void Connect()
            {
                if (AppContext.GetData("{{ReadyKey}}") is null) throw new InvalidOperationException("The setup of the test project has not run.");
            }
            """;
        var results = NewDirectory();
        try
        {
            With(ReadyKey, null, () =>
            {
                using var tests = InFolder(results.FullName, () => Tests("Setup.Tests", Library(Initializer)));
                AppContext.SetData(ReadyKey, "ready");

                Assert.IsNull(tests.Run("value"), "The library is used after the setup.");
            });
        }
        finally
        {
            Delete(results);
        }
    }

    /// <summary>
    /// 막지 말아야 할 이웃: 한 테스트 프로젝트가 라이브러리의 property를 돌려 통과했다. 다른 테스트 프로젝트는 그 라이브러리를 컴파일할 때만 참조하고 출력에
    /// 복사하지 않는다(Private=false). 참조만 하는 프로젝트가 통과를 붙잡지 않는다.
    /// </summary>
    [TestMethod]
    public void Project_that_cannot_load_the_library_does_not_hold_back_the_one_that_ran_it()
    {
        var results = NewDirectory();
        var project = Directory.CreateTempSubdirectory("proofmark-project-");
        var other = Path.Combine(project.FullName, "Other.Tests.dll");
        try
        {
            using var tests = InFolder(results.FullName, () => Tests("Run.Tests", Library()));
            using var compiled = InFolder(project.FullName, () => Tests("Other.Tests", Library()));
            compiled.Save(other);
            Build Reference() => Build.Load(other, [$"{Own}.Other.Tests", Shared], "Other.Tests");
            string[] own = [$"{Own}.Run.Tests", Shared];

            With(RefuteKey, "yes", () =>
            {
                tests.RunInto(results.FullName, own);
                using var reference = InFolder(results.FullName, Reference);
                reference.RunInto(results.FullName, [$"{Own}.Other.Tests"]);
            });
            var red = Report(results.FullName, project.FullName, "--record");
            Assert.AreEqual(1, red.ExitCode, "Precondition: the reds are recorded.\n" + red.Stdout + red.Stderr);

            using var again = InFolder(results.FullName, tests.Rerun);
            again.RunInto(results.FullName, own);
            using var only = InFolder(results.FullName, Reference);
            only.RunInto(results.FullName, [$"{Own}.Other.Tests"]);
            var run = Report(results.FullName, project.FullName);

            foreach (var id in run.Ids) Assert.AreEqual(Proven, run.Verdict(id), run.Stdout + run.Stderr);
            CollectionAssert.Contains(run.Ids, Shared, run.Stdout);
            Assert.AreEqual(0, run.ExitCode, run.Stdout + run.Stderr);
        }
        finally
        {
            Delete(results);
            Delete(project);
        }
    }

    const string ChildVariable = "PROOFMARK_TEST_LIBRARY_CHILD";

    /// <summary>
    /// 두 라이브러리가 서로를 참조한다. 빌드와 NuGet은 막지만, 판을 바꿔 넣은 DLL로는 된다. 불러오기가 끝없이 되풀이되면 테스트 프로세스가 스택 넘침으로
    /// 죽는다. 잡을 수 없는 죽음이므로 따로 띄운 프로세스에서 본다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Libraries_that_reference_each_other_do_not_crash_the_process()
    {
        var folder = NewDirectory();
        try
        {
            var (code, stdout, stderr) = Harness.Process("dotnet",
            [
                "exec", typeof(KeptResultsLibraryTests).Assembly.Location,
                "--filter", $"FullyQualifiedName={typeof(KeptResultsLibraryTests).FullName}.{nameof(Child_loads_libraries_that_reference_each_other)}",
                "--results-directory", Path.Combine(folder.FullName, "test-results"),
            ], new Dictionary<string, string?> { [ChildVariable] = "1", [ResultsVariable] = Path.Combine(folder.FullName, "results"), [ReplayVariable] = null });

            var output = System.Text.Encoding.UTF8.GetString(stdout) + stderr;
            Assert.AreEqual(0, code, output[..Math.Min(output.Length, 2000)]);
        }
        finally
        {
            Delete(folder);
        }
    }

    /// <summary>위 테스트가 띄운 자식 프로세스에서만 일한다.</summary>
    [TestMethod]
    public void Child_loads_libraries_that_reference_each_other()
    {
        if (Environment.GetEnvironmentVariable(ChildVariable) is null) return;
        var old = Compile("LibB", []);
        var a = Compile("LibA", [old]);
        var b = Compile("LibB", [a]);
        LoadAll([("LibA", a), ("LibB", b)]);
    }

    static byte[] Compile(string name, IEnumerable<byte[]> references)
    {
        var compiled = Proofmark.Tests.Sample.Compile([(Proofmark.Tests.Sample.DefaultPath, $$"""
            namespace {{name}};
            public static class Contract
            {
                [Proposition(Id = "Sample.Graph.{{name}}")]
                public static void Check() => Prop.Check(d => { d.Draw(Gen.Int(0, 10)); });
            }
            """)], name, references.Select(r => MetadataReference.CreateFromImage(r)));
        Assert.IsEmpty(compiled.Errors, string.Join("\n", compiled.Errors));
        using var image = new MemoryStream();
        Assert.IsTrue(compiled.Output.Emit(image).Success);
        return image.ToArray();
    }

    /// <summary>첫 어셈블리를 불러와 모듈 초기화를 돌린다. 나머지는 이름으로 찾는다.</summary>
    static void LoadAll(List<(string Name, byte[] Image)> images)
    {
        var context = new AssemblyLoadContext("proofmark-libraries", isCollectible: true);
        Dictionary<string, System.Reflection.Assembly> loaded = [with(StringComparer.Ordinal)];
        System.Reflection.Assembly? Find(string? name)
        {
            if (name is null || images.FindIndex(i => i.Name == name) is not (>= 0 and var at)) return null;
            return loaded.TryGetValue(name, out var assembly) ? assembly : loaded[name] = context.LoadFromStream(new MemoryStream(images[at].Image));
        }

        context.Resolving += (_, wanted) => Find(wanted.Name);
        System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(Find(images[0].Name)!.ManifestModule.ModuleHandle);
        context.Unload();
    }
}
