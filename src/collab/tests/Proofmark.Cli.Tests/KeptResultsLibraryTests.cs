using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 테스트 어셈블리는 불러올 때 참조한, property가 있는 라이브러리의 목록도 남긴다(Q490, #187). 그 때문에 이전에 돌던 테스트 프로젝트가 돌지 못하게
/// 되면 안 된다. 엔진은 라이브러리의 ID를 알려고 라이브러리를 불러오거나 돌리지 않는다(Q505). 테스트 어셈블리와 라이브러리를 사용자의 두 프로젝트처럼 따로 컴파일한다. 실제 솔루션은 <see cref="KeptResultsCommandTests"/>가 본다.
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
    static Build Tests(string name, string library, Build? sharing = null) => Build.FromSource([(Proofmark.Tests.Sample.DefaultPath, $$"""
        namespace Built;
        public static class Props
        {
            [Proposition(Id = "{{Own}}.{{name}}")]
            public static void P0() => {{Body}};
            public static void P1() => Lib.Contract.Check();
            public static int P2() => Lib.Contract.Value;
        }
        """)], [$"{Own}.{name}", Shared, "value"], name, product: [("/repo/lib/Contract.cs", library)], sharing: sharing);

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

    /// <summary>이 폴더의 지금 세션에 빌드 <paramref name="build"/>의 stub 묶음 ["default"]을 적는다(<see cref="HarnessEntry.DeclareStubs"/>).</summary>
    static void DeclareDefault(string results, Guid build) =>
        InSession(results, () => HarnessEntry.DeclareStubs(results, Environment.GetEnvironmentVariable(SessionVariable) ?? Session, build, ["default"]));

    /// <summary>결과 폴더의 ID 목록에서 라이브러리(<see cref="Build.ProductAssembly"/>)의 빌드(MVID).</summary>
    static Guid LibraryBuild(string results)
    {
        foreach (var file in Directory.GetFiles(results, "*" + ResultFormat.ListSuffix))
        {
            using var list = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(file));
            if (list.RootElement.GetProperty("assembly").GetString() == Build.ProductAssembly) return Guid.Parse(list.RootElement.GetProperty("build").GetString()!);
        }

        throw new AssertFailedException("The library wrote no ID list.");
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
    /// 복사하지 않는다(Private=false). 참조만 하는 프로젝트가 통과를 붙잡지 않는다. #226으로 바뀐 것: 증명은 red 기록 대신 같은 세션의 stub 실행이 낸다.
    /// 초안 밖 가정(테스트 에이전트): 라이브러리의 property는 라이브러리 빌드의 것이므로, stub 묶음을 테스트 빌드들과 라이브러리 빌드에 모두 적는다.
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
            using var compiled = InFolder(project.FullName, () => Tests("Other.Tests", Library(), sharing: tests));
            compiled.Save(other);
            Build Reference() => Build.Load(other, [$"{Own}.Other.Tests", Shared], "Other.Tests");
            string[] own = [$"{Own}.Run.Tests", Shared];

            tests.RunInto(results.FullName, own);
            using var only = InFolder(results.FullName, Reference);
            only.RunInto(results.FullName, [$"{Own}.Other.Tests"]);
            With(RefuteKey, "yes", () =>
            {
                foreach (var build in (Guid[])[tests.Mvid, only.Mvid, LibraryBuild(results.FullName)]) DeclareDefault(results.FullName, build);
                foreach (var (id, outcome) in tests.RunStubInto(results.FullName, "default", which: own))
                    Assert.IsInstanceOfType<PropertyFailedException>(outcome, $"Precondition: {id} fails on the stub.");
                foreach (var (id, outcome) in only.RunStubInto(results.FullName, "default", which: [$"{Own}.Other.Tests"]))
                    Assert.IsInstanceOfType<PropertyFailedException>(outcome, $"Precondition: {id} fails on the stub.");
            });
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

    /// <summary>
    /// 라이브러리가 출력에 없어 불러올 수 없고, 아무도 그 property를 돌리지 않았다. 그 property는 not-run으로 리포트에 있다(Q490). ID는 컴파일할 때 알 수
    /// 있으므로, "무엇이 빠졌을지 모른다"가 아니라 무엇이 돌지 않았는지 알린다.
    /// </summary>
    [TestMethod]
    public void Library_that_cannot_be_loaded_is_still_in_the_report()
    {
        var results = NewDirectory();
        var elsewhere = NewDirectory();
        var file = Path.Combine(elsewhere.FullName, "Other.Tests.dll");
        try
        {
            using (var compiled = InFolder(elsewhere.FullName, () => Tests("Other.Tests", Library()))) compiled.Save(file);
            using var tests = InFolder(results.FullName, () => Build.Load(file, [$"{Own}.Other.Tests"], "Other.Tests"));
            tests.RunInto(results.FullName);

            var run = Report(results.FullName);

            CollectionAssert.AreEqual((string[])[$"{Own}.Other.Tests", Shared], run.Ids, run.Stdout + run.Stderr);
            Assert.AreEqual(NotRun, run.Verdict(Shared), run.Stdout);
            Assert.AreEqual(2, run.ExitCode, run.Stderr);
        }
        finally
        {
            Delete(results);
            Delete(elsewhere);
        }
    }

    /// <summary>
    /// Q505: 테스트를 불러오고 제 property를 돌려도 라이브러리는 하나도 불러오지 않는다. 그래도 아무도 돌리지 않은 라이브러리의 property는 모두 not-run으로
    /// 리포트에 있다.
    /// </summary>
    [TestMethod]
    public void Libraries_are_reported_without_loading_them()
    {
        var folder = NewDirectory();
        try
        {
            var chain = RunChain(3, folder.FullName);
            var run = Report(folder.FullName);

            CollectionAssert.AreEqual((string[])["L0"], chain.Loaded, "Loaded: " + string.Join(", ", chain.Loaded));
            CollectionAssert.AreEqual((string[])["Sample.Graph.L0", "Sample.Graph.L1", "Sample.Graph.L2", "Sample.Graph.L3"], run.Ids, run.Stdout + run.Stderr);
            Assert.AreEqual(NotProven, run.Verdict("Sample.Graph.L0"), run.Stdout);
            foreach (var id in run.Ids.Skip(1)) Assert.AreEqual(NotRun, run.Verdict(id), run.Stdout);
            Assert.AreEqual(2, run.ExitCode);
        }
        finally
        {
            Delete(folder);
        }
    }

    /// <summary>
    /// 라이브러리가 길게 이어져도(L0은 L1을, L1은 L2를 ...) 하는 일이 가짓수로 불어나지 않는다. 시간은 재지 않고 이 스레드가 할당한 바이트를 센다. 어셈블리마다
    /// 건너서 참조한 것까지 적으면 일은 길이의 제곱까지 늘 수 있으므로, 길이를 두 배로 하면 네 배까지다. 길 하나하나를 따로 밟으면 2의 6제곱 배로 는다. 길이와
    /// 관계없는 몫은 비율을 낮추기만 한다. property를 시작할 때마다 하는 일도 같다.
    /// </summary>
    [TestMethod]
    public void Work_for_a_deep_chain_of_libraries_does_not_multiply()
    {
        const int Length = 6;
        (long Loading, long Running) Measure(int length)
        {
            var folder = NewDirectory();
            try
            {
                var chain = RunChain(length, folder.FullName);
                return (chain.Loading, chain.Running);
            }
            finally
            {
                Delete(folder);
            }
        }

        // 처음 한 번만 하는 일(정적 초기화, 캐시)을 먼저 치른다.
        Measure(2);
        var single = Measure(Length);
        var twice = Measure(2 * Length);

        var seen = $"{Length} libraries: {single.Loading} bytes to load, {single.Running} to run a property. {2 * Length}: {twice.Loading}, {twice.Running}.";
        Assert.IsLessThanOrEqualTo(4 * single.Loading, twice.Loading, seen);
        Assert.IsLessThanOrEqualTo(4 * single.Running, twice.Running, seen);
    }

    /// <summary>L0이 테스트 프로젝트이고 나머지가 라이브러리인 사슬을 불러와 L0의 property를 돌린다. SDK처럼 건너서 참조하는 것도 컴파일에 넘긴다.</summary>
    static (List<string> Loaded, long Loading, long Running) RunChain(int libraries, string results)
    {
        List<(string Name, byte[] Image)> images = [];
        for (var i = libraries; i >= 0; i--) images.Insert(0, ($"L{i}", Compile($"L{i}", [.. images.Select(x => x.Image)])));
        (List<string>, long, long) seen = default;
        InSession(results, () => WithVariable(ResultsVariable, results, () => seen = LoadAll(images)));
        return seen;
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

    /// <summary>
    /// 첫 어셈블리를 불러와 모듈 초기화와 그 property를 돌린다. 나머지는 누가 찾을 때 이름으로 불러온다. 불러온 어셈블리의 이름과, 초기화와 property가 저마다
    /// 이 스레드에서 할당한 바이트를 돌려준다.
    /// </summary>
    static (List<string> Loaded, long Loading, long Running) LoadAll(List<(string Name, byte[] Image)> images)
    {
        var context = new AssemblyLoadContext("proofmark-libraries", isCollectible: true);
        Dictionary<string, System.Reflection.Assembly> loaded = [with(StringComparer.Ordinal)];
        System.Reflection.Assembly? Find(string? name)
        {
            if (name is null || images.FindIndex(i => i.Name == name) is not (>= 0 and var at)) return null;
            return loaded.TryGetValue(name, out var assembly) ? assembly : loaded[name] = context.LoadFromStream(new MemoryStream(images[at].Image));
        }

        context.Resolving += (_, wanted) => Find(wanted.Name);
        var first = Find(images[0].Name)!;
        // 첫 어셈블리가 앱이고, 나머지는 빌드가 그 앱과 함께 배포한 라이브러리다. 모듈 초기화 전에 엔진에 알린다.
        DeployedLibraries.Declare(first, images.Select(i => i.Image));
        var check = first.GetType(images[0].Name + ".Contract")!.GetMethod("Check")!;
        var start = GC.GetAllocatedBytesForCurrentThread();
        System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(first.ManifestModule.ModuleHandle);
        var initialized = GC.GetAllocatedBytesForCurrentThread();
        check.Invoke(null, null);
        var ran = GC.GetAllocatedBytesForCurrentThread();
        context.Unload();
        return ([.. loaded.Keys.Order(StringComparer.Ordinal)], initialized - start, ran - initialized);
    }
}
