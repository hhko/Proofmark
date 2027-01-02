using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Proofmark.Tests;

/// <summary>
/// 메서드 하나를 고친 뒤 생성기가 다시 하는 일. IDE는 글자를 칠 때마다 생성기를 다시 돌리므로, 고친 것에 딸린 일만 다시 해야 한다.
/// 전제: 생성된 등록 코드가 property의 ID와 요구사항만 담는다. 코드 해시와 본문이 닿는 생성된 코드의 이름은 다른 파일의 본문까지 보아야 알 수 있어, 그것을 등록하는 동안에는 다시 하는 일을 줄이는 앞의 세
/// 테스트를 지킬 수 없다. 그래서 이 파일은 그 둘을 없애는 변경과 함께 들어간다.
/// 고친 파일의 호출은 언제나 다시 본다. 가로챌 위치가 파일 내용의 체크섬을 담기 때문이다. 나머지 파일은 다시 볼 까닭이 없다. 본문은 다른 파일의 뜻을 바꾸지 않기 때문인데, C#에는 예외가 몇 있다. 그
/// 예외마다 낡은 답이 남지 않는지는 뒤의 테스트들이 본다.
/// 만든 파일을 다시 썼는지는 그 글(SourceText)이 같은 객체인지로 본다. 드라이버는 저장해 둔 출력도 실행마다 새 구문 트리로 돌려주므로 트리로는 알 수 없다. 본문을 다시 바인딩했는지는 할당한 바이트로
/// 본다. 시간은 기계마다 달라 쓰지 않는다.
/// </summary>
[TestClass]
public sealed class GeneratorIncrementalTests
{
    /// <summary>고치지 않는 파일의 수. 하나만 다시 보아도 드러나므로 뜻은 "여럿"이다.</summary>
    const int Others = 8;

    static string PathOf(string type) => $"/repo/tests/{type}.cs";

    /// <summary>property 하나가 있는 파일. 본문은 도우미 하나와 문장 <paramref name="length"/>개다.</summary>
    static (string Path, string Source) Property(string type, int limit, int length) => (PathOf(type), $$"""
        namespace Shop.Tests;

        public class {{type}}
        {
            [Proposition]
            public void P() => Prop.Check(d =>
            {
                var sum = Helpers.Next(d.Draw(Gen.Int(0, {{limit}})));
                {{string.Join("\n        ", Enumerable.Range(0, length).Select(i => $"sum += Math.Max(sum, {i}) + string.Concat(\"a\", sum.ToString()).Length;"))}}
                if (sum < 0) throw new InvalidOperationException("negative");
            });
        }
        """);

    /// <summary>property가 부르는 도우미 하나와, 어느 property도 닿지 않는 메서드 하나.</summary>
    static (string Path, string Source)[] Plain(int step, int unused) =>
    [
        (PathOf("Helpers"), $$"""
            namespace Shop.Tests;

            public static class Helpers
            {
                public static int Next(int x) => x + {{step}};
            }
            """),
        (PathOf("Unused"), $$"""
            namespace Shop.Tests;

            public static class Unused
            {
                public static int Of(int x) => x * {{unused}};
            }
            """),
    ];

    static CSharpCompilation App(int length, int others = Others) =>
        Sample.Compilation([Property("Edited", 9, 1), .. Enumerable.Range(0, others).Select(i => Property("Other" + i, 9, length)), .. Plain(1, 2)]);

    static CSharpCompilation With(CSharpCompilation app, (string Path, string Source) file) =>
        app.ReplaceSyntaxTree(app.SyntaxTrees.Single(t => t.FilePath == file.Path), Sample.Parse(file.Source, file.Path));

    /// <summary>만든 파일의 글, 이름마다.</summary>
    static Dictionary<string, SourceText> Made(GeneratorDriver driver) =>
        driver.GetRunResult().Results.SelectMany(r => r.GeneratedSources).ToDictionary(s => s.HintName, s => s.SourceText, StringComparer.Ordinal);

    static string Difference(SourceText before, SourceText after)
    {
        var (one, two) = (before.ToString().Split('\n'), after.ToString().Split('\n'));
        var line = one.Zip(two).TakeWhile(pair => pair.First == pair.Second).Count();
        return line == one.Length && line == two.Length ? "written again with the same text" : $"differs from line {line + 1}:\n  {one.ElementAtOrDefault(line)}\n  {two.ElementAtOrDefault(line)}";
    }

    /// <summary>property도 그 도우미도 없는 파일을 고치면 만든 파일은 하나도 다시 쓰지 않는다.</summary>
    [TestMethod]
    public void An_edit_that_no_property_reaches_writes_no_file_again()
    {
        var app = App(length: 1);
        var driver = Sample.Driver().RunGenerators(app);
        var before = Made(driver);
        Assert.IsNotEmpty(before);

        var after = Made(driver.RunGenerators(With(app, Plain(1, 3)[1])));

        CollectionAssert.AreEquivalent(before.Keys, after.Keys);
        var again = before.Where(file => !ReferenceEquals(file.Value, after[file.Key])).Select(file => $"{file.Key}: {Difference(file.Value, after[file.Key])}").ToList();
        Assert.IsEmpty(again, string.Join("\n", again));
    }

    /// <summary>
    /// 한 파일의 본문을 고치면, 그 파일의 호출이 들지 않은 만든 파일은 다시 쓰지 않는다. 모든 호출을 한 파일에 모으면 이 말은 지킬 것이 없어지므로, 다른 파일의 호출은 대부분 다시 쓰지 않는 파일에 들어 있어야
    /// 한다. 고친 파일의 호출과 한데 담긴 몇은 함께 다시 써도 된다.
    /// </summary>
    [TestMethod]
    public void An_edit_in_one_file_writes_again_only_the_files_that_hold_its_calls()
    {
        const int Many = 40;
        var app = App(length: 1, Many);
        var driver = Sample.Driver().RunGenerators(app);
        var before = Made(driver);

        var after = Made(driver.RunGenerators(With(app, Property("Edited", 8, 1))));

        var others = before.Where(file => !Intercepts(file.Value, "Edited")).ToList();
        foreach (var (name, text) in others)
        {
            Assert.IsTrue(after.TryGetValue(name, out var now), $"{name} is gone.");
            Assert.IsTrue(ReferenceEquals(text, now), $"{name} holds no call of the edited file, but it {Difference(text, now)}");
        }

        var kept = Enumerable.Range(0, Many).Count(i => others.Any(file => Intercepts(file.Value, "Other" + i)));
        Assert.IsGreaterThan(Many / 2, kept, $"Only {kept} of the calls in the {Many} other files are intercepted in a file that was not written again.");

        static bool Intercepts(SourceText made, string type) => made.ToString().Contains($"PropertyEntry.Check(\"Shop.Tests.{type}.P\"", StringComparison.Ordinal);
    }

    /// <summary>
    /// 한 파일의 본문을 고친 뒤의 일은 다른 파일의 본문이 길다고 늘지 않는다. 본문이 긴 앱과 짧은 앱에서 다시 돌 때 할당한 바이트의 차이가,
    /// 다른 파일 하나의 긴 본문을 바인딩하는 몫보다 작아야 한다. 그 몫은 두 앱을 처음 돌릴 때의 차이에서 셈한다.
    /// </summary>
    [TestMethod]
    public void An_edit_in_one_file_does_not_bind_the_bodies_of_other_files()
    {
        const int Long = 60;
        // 처음 부를 때만 드는 할당(형식 초기화, 버퍼 풀)이 셈에 들지 않게 한 번 돌려 둔다.
        _ = (Work(1), Work(Long));

        var (shortFirst, shortAgain) = Work(1);
        var (longFirst, longAgain) = Work(Long);

        var one = (longFirst - shortFirst) / Others;
        Assert.IsGreaterThan(0, one, "Precondition: longer bodies make the first run allocate more.");
        Assert.IsLessThan(one, longAgain - shortAgain,
            $"After an edit in one file the generator allocates {longAgain:N0} bytes when the other {Others} bodies are long and {shortAgain:N0} when they are short. Binding one long body takes about {one:N0}.");
    }

    /// <summary>본문의 길이가 <paramref name="length"/>인 앱에서 처음 돌릴 때와, 한 파일의 본문을 고친 뒤 다시 돌릴 때 할당한 바이트.</summary>
    static (long First, long Again) Work(int length)
    {
        var app = App(length);
        var driver = Sample.Driver();
        var first = Allocated(() => driver = driver.RunGenerators(app));
        var edited = With(app, Property("Edited", 8, 1));
        return (first, Allocated(() => driver = driver.RunGenerators(edited)));
    }

    static long Allocated(Action work)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        work();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    // ---- 만든 파일을 나눌 때 ----

    /// <summary>
    /// 만든 파일의 수는 앱의 크기에 따라 늘지 않는다. 형식이나 소스 파일마다 하나씩 나누면 다시 쓰는 글은 가장 적지만 큰 앱의 컴파일이 느려진다. property 2,000개가 든 앱의 출력을 형식마다 나눠 400개로 만들었더니
    /// 테스트 프로젝트의 컴파일이 네 배 걸렸다.
    /// 앱이 네 배가 될 때 파일이 두 배보다 적게 느는지로 본다. 앱을 따라 늘면 네 배가 된다.
    /// </summary>
    [TestMethod]
    public void The_number_of_files_does_not_grow_with_the_app()
    {
        const int Few = 64;
        var (few, many) = (Files(Few), Files(4 * Few));

        Assert.IsLessThan(2 * few, many, $"{Few} files with properties make {few} generated files, and {4 * Few} make {many}.");

        static int Files(int others) => Made(Sample.Driver().RunGenerators(App(length: 1, others))).Count;
    }

    /// <summary>
    /// 이름이 비슷한 형식들. 만든 파일을 여럿으로 나누면 그 이름이 부딪히기 쉽다: 대소문자만 다른 두 형식(만든 파일의 이름은 대소문자를 가리지 않고 견준다), 중첩한 형식과 그것을 이어 쓴 이름, 두 파일에
    /// 걸친 부분 형식, 이름이 같은 두 파일에 저마다 든 같은 이름의 파일 전용 형식, ASCII가 아닌 이름.
    /// </summary>
    static (string Path, string Source)[] Alike(string folder) =>
    [
        (folder + "a/Same.cs", """
            namespace Shop.Tests;

            public partial class Orders { [Proposition] public void First() => Prop.Check(d => { }); }

            public class orders { [Proposition(Id = "lower")] public void First() => Prop.Check(d => { }); }

            public class Outer { public class Inner { [Proposition] public async Task P() => await Prop.CheckAsync((d, _) => Task.CompletedTask); } }

            public class Outer_Inner { [Proposition] public void P() => Prop.Check(d => { }); }

            public class 주문 { [Proposition] public void P() => Prop.Check(d => { }); }

            file class Local { [Proposition(Id = "local.a")] public void P() => Prop.Check(d => { }); }
            """),
        (folder + "b/Same.cs", """
            namespace Shop.Tests;

            public partial class Orders { [Proposition] public void Second() => Prop.Check(d => { }); }

            file class Local { [Proposition(Id = "local.b")] public void P() => Prop.Check(d => { }); }
            """),
    ];

    static readonly string[] AlikeIds = ["Shop.Tests.Orders.First", "Shop.Tests.Orders.Second", "Shop.Tests.Outer+Inner.P", "Shop.Tests.Outer_Inner.P", "Shop.Tests.주문.P", "local.a", "local.b", "lower"];

    /// <summary>
    /// 만든 파일을 몇 개로 나누든 분석기는 모든 property가 등록되고 가로채졌음을 안다. 분석기가 그 가운데 한 파일만 읽으면, 나머지 파일이 가로챈 property를 등록할 수 없다고(PMG013) 틀리게 말하고 빌드가
    /// 멈춘다.
    /// </summary>
    [TestMethod]
    public void Interceptors_are_found_however_the_output_is_divided()
    {
        var build = Sample.Compile(Alike("/repo/tests/"));

        Assert.IsEmpty(build.Errors, string.Join("\n", build.Errors));
        Assert.IsEmpty(build.ProofmarkDiagnostics, string.Join("\n", build.ProofmarkDiagnostics));
        CollectionAssert.AreEquivalent(AlikeIds, build.AssertIntercepted());
    }

    /// <summary>나눈 출력을 읽지 못해 틀리게 말하지 않으려고 확인을 그만두어도 안 된다. 만든 코드에서 property 하나의 인터셉터를 빼면, 분석기는 그 property만 등록되지 않았다고 말한다.</summary>
    [TestMethod]
    public void A_property_without_its_interceptor_is_still_reported()
    {
        var build = Sample.Compile(Alike("/repo/tests/"));
        GeneratorDriver nothing = CSharpGeneratorDriver.Create([], parseOptions: Sample.ParseOptions);
        foreach (var id in AlikeIds)
        {
            var interceptor = build.Output.SyntaxTrees.Except(build.Input.SyntaxTrees).SelectMany(t => t.GetRoot().DescendantNodes()).OfType<MethodDeclarationSyntax>()
                .Single(m => m.ExpressionBody?.Expression is InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: LiteralExpressionSyntax { Token.Value: string passed } }, ..] } && passed == id);
            var tree = interceptor.SyntaxTree;
            var without = build.Output.ReplaceSyntaxTree(tree, tree.WithRootAndOptions(tree.GetRoot().RemoveNode(interceptor, SyntaxRemoveOptions.KeepNoTrivia)!, tree.Options));

            var reported = Sample.Run(nothing, without).Build.ProofmarkDiagnostics;

            Assert.HasCount(1, reported, $"{id}:\n{string.Join("\n", reported)}");
            Assert.AreEqual("PMG013", reported[0].Id);
            Assert.Contains(id, reported[0].GetMessage());
        }
    }

    /// <summary>
    /// 만든 파일의 이름도 글도 소스가 놓인 폴더에 기대지 않는다. 파일 전용 형식의 메타데이터 이름에는 파일 경로의 해시가 들어 있어, 그것으로 만든 파일의 이름을 지으면 폴더마다 달라진다.
    /// </summary>
    [TestMethod]
    public void Files_for_similar_types_are_the_same_in_another_folder()
    {
        var (one, other) = (Sample.Compile(Alike("/repo/tests/")), Sample.Compile(Alike("/home/work/")));

        Assert.IsNotEmpty(one.Generated);
        CollectionAssert.AreEqual(one.Generated.ToList(), other.Generated.ToList());
    }

    // ---- 다시 쓴 것이 낡지 않는지 ----

    /// <summary>생성기가 말한 모든 것: 만든 파일의 이름과 글, 진단.</summary>
    static string Told(GeneratorDriver driver)
    {
        var result = driver.GetRunResult();
        return string.Join("\n", result.Diagnostics.Select(d => d.ToString()).Order(StringComparer.Ordinal))
            + string.Concat(result.Results.SelectMany(r => r.GeneratedSources).OrderBy(s => s.HintName, StringComparer.Ordinal).Select(s => $"\n==== {s.HintName}\n{s.SourceText}"));
    }

    /// <summary>
    /// 같은 소스를 처음 보는 생성기가 하는 말. 새 드라이버로 돌리는 것만으로는 모자라다. 생성기가 정적인 자리에 값을 기억해 두면 새 드라이버도 그 값을 쓰고, 두 쪽이 함께 틀리면 같다고 나온다. 그래서 견주는
    /// 쪽은 따로 한 번 더 읽은 생성기로 돌리고, 그 생성기도 앞에서 견줄 때의 값을 쓰지 못하게 처음 보는 소스를 준다.
    /// </summary>
    static string ToldAnew(CSharpCompilation app) => Told(Anew(app));

    /// <summary>처음 보는 소스로 한 번 돌린, 켜 둔 쪽과 아무것도 나눠 쓰지 않는 드라이버.</summary>
    internal static GeneratorDriver Anew(CSharpCompilation app) => CSharpGeneratorDriver.Create(
        Apart.Value.Select(static type => Activator.CreateInstance(type, nonPublic: true) is IIncrementalGenerator incremental ? incremental.AsSourceGenerator() : throw new AssertFailedException($"{type} is not an incremental generator.")),
        parseOptions: Sample.ParseOptions).RunGenerators(Unseen(app));

    /// <summary>생성기의 어셈블리를 다른 문맥에 한 번 더 읽은 것. 정적인 자리가 따로 있고, Roslyn은 같은 것을 쓴다.</summary>
    static readonly Lazy<Type[]> Apart = new(static () =>
        [.. new System.Runtime.Loader.AssemblyLoadContext("another copy of the generator").LoadFromAssemblyPath(System.Reflection.Assembly.Load("Proofmark.Generators").Location).GetTypes().Where(static t => !t.IsAbstract && t.IsDefined(typeof(GeneratorAttribute), inherit: false))]);

    static int marks;

    /// <summary>번호만 다른 어셈블리 특성 하나를 담은 파일. 생성기의 말은 그 값에도 이 파일의 이름에도 기대지 않는다.</summary>
    static SyntaxTree Mark(int number, ParseOptions options) =>
        CSharpSyntaxTree.ParseText($"[assembly: System.Reflection.AssemblyMetadata(\"mark\", \"{number}\")]\n", (CSharpParseOptions)options, PathOf("Mark" + number), System.Text.Encoding.UTF8);

    /// <summary>켜 둔 드라이버로 돌릴 앱. 견주는 쪽(<see cref="Unseen"/>)이 바꿀 표지 파일을 더해 둔다. 견주는 쪽에만 더하면, 앱 전체의 글을 해시하는 생성기는 정말로 다른 말을 한다.</summary>
    internal static CSharpCompilation Marked(CSharpCompilation app) => app.AddSyntaxTrees(Mark(0, Sample.ParseOptions));

    /// <summary>뜻이 같은, 아무도 본 적이 없는 소스: 모든 파일을 새 트리로 읽고, 표지 파일의 이름과 값을 번마다 다르게 한다. 구문 트리나 글이나 다른 파일의 선언을 열쇠로 기억해 둔 값은 여기에 쓸 수 없다.</summary>
    internal static CSharpCompilation Unseen(CSharpCompilation app)
    {
        var mark = app.SyntaxTrees.Single(static t => t.FilePath == PathOf("Mark0"));
        var next = Mark(Interlocked.Increment(ref marks), mark.Options);
        return CSharpCompilation.Create(app.AssemblyName, app.SyntaxTrees.Select(t => t == mark ? next : Parse(t.ToString(), t)), app.References, app.Options);
    }

    /// <summary><paramref name="like"/>의 자리에 놓을 새 트리.</summary>
    static SyntaxTree Parse(string text, SyntaxTree like) => CSharpSyntaxTree.ParseText(text, (CSharpParseOptions)like.Options, like.FilePath, like.Encoding);

    /// <summary>
    /// 본문은 다른 파일의 뜻을 바꾸지 않는다는 규칙의 함정. 저마다 파일 하나나 프로젝트의 설정 하나를 바꾸면, 고치지 않은 파일에 대한 생성기의 말이 달라진다. 켜 둔 드라이버의 말도 달라져야 한다. 그대로면 어긴
    /// 규칙을 말하지 않거나 틀린 ID를 등록한다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Traps))]
    public void A_change_that_reaches_a_file_nobody_edited_is_seen(Trap trap)
    {
        var app = Marked(Sample.Compilation(trap.Files, references: [Shelf(1)]));
        app = app.WithOptions(trap.Options(app.Options));
        var driver = Sample.Driver().RunGenerators(app);
        var before = Told(driver);
        Assert.AreEqual(ToldAnew(app), before, "Precondition: the first run tells what a new generator tells.");

        app = trap.Change(app);

        var expected = ToldAnew(app);
        Assert.AreNotEqual(expected, before, $"Precondition: {trap} changes what the generator tells.");
        Assert.AreEqual(expected, Told(driver.RunGenerators(app)));
    }

    /// <summary>파일 하나가 두 프로젝트에 들 수 있고, IDE는 둘을 함께 돌린다. 한쪽에서 기억한 답이 다른 쪽으로 새지 않아야 한다.</summary>
    [TestMethod]
    public void Two_projects_that_share_a_file_do_not_share_answers()
    {
        var shared = Marked(Sample.Compilation([Reader("Shelf.Work(\"a\")")]));
        CSharpCompilation[] apps = [.. new[] { 1, 2 }.Select(version => shared.AddReferences(Shelf(version)))];
        string[] expected = [.. apps.Select(ToldAnew)];
        Assert.AreNotEqual(expected[0], expected[1], "Precondition: the two projects get different answers.");

        Parallel.For(0, 200, i => Assert.AreEqual(expected[i % 2], Told(Sample.Driver().RunGenerators(apps[i % 2].Clone()))));
    }

    /// <summary>함정 하나: 처음 파일들과 거기서 바꾸는 것.</summary>
    public sealed record Trap(string Name, (string Path, string Source)[] Files, Func<CSharpCompilation, CSharpCompilation> Change)
    {
        public Func<CSharpCompilationOptions, CSharpCompilationOptions> Options { get; init; } = static options => options;

        public override string ToString() => Name;
    }

    static (string Path, string Source) In(string type, string source) => (PathOf(type), "namespace Shop.Tests;\n\n" + source);

    /// <summary>고치지 않는 파일. 본문은 다른 파일의 겹지정 가운데 하나를 부른다. Task를 돌려주는 쪽이 뽑히면 본문이 기다릴 것을 버리므로 PMG009다.</summary>
    static (string Path, string Source) Reader(string work) => In("Reader", $"public class Reader {{ [Proposition] public void P() => Prop.Check(d => {work}); }}");

    /// <summary>고치지 않는 파일. ID가 다른 파일의 상수다.</summary>
    static (string Path, string Source) Named(string id) => In("Named", $"public class Named {{ [Proposition(Id = {id})] public void P() => Prop.Check(d => {{ }}); }}");

    /// <summary>값의 형식에 참조를 담는 필드가 있으면 앞의 것을 쓸 수 없어 뒤의 것이 뽑힌다.</summary>
    static readonly (string Path, string Source) Pick = In("Pick", """
        public static class Pick
        {
            public static void Work<T>(T value) where T : unmanaged { }
            public static Task Work(object value) => Task.CompletedTask;
        }
        """);

    /// <summary>같은 이름의 라이브러리의 두 판. 첫 판은 Task를 돌려주는 겹지정을 Opened라는 어셈블리에만 연다.</summary>
    static MetadataReference Shelf(int version)
    {
        using MemoryStream image = new();
        var made = Sample.Compilation([("/repo/lib/Shelf.cs", $$"""
            [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Opened")]

            public static class Shelf
            {
                public static void Work(object value) { }
                {{(version == 1 ? "internal" : "public")}} static Task Work(string value) => Task.CompletedTask;
            }
            """)], "Shelf").Emit(image);
        Assert.IsTrue(made.Success, string.Join("\n", made.Diagnostics));
        return MetadataReference.CreateFromImage(image.ToArray());
    }

    /// <summary>한 파일의 글자를 바꾼다. 나머지 파일의 구문 트리는 같은 객체로 남는다.</summary>
    static Func<CSharpCompilation, CSharpCompilation> Edit(string type, string old, string now) => app =>
    {
        var tree = app.SyntaxTrees.Single(t => t.FilePath == PathOf(type));
        Assert.Contains(old, tree.ToString());
        return app.ReplaceSyntaxTree(tree, Parse(tree.ToString().Replace(old, now, StringComparison.Ordinal), tree));
    };

    static Func<CSharpCompilation, CSharpCompilation> Add((string Path, string Source) file) => app => app.AddSyntaxTrees(Sample.Parse(file.Source, file.Path));

    static Func<CSharpCompilation, CSharpCompilation> Remove(string type) => app => app.RemoveSyntaxTrees(app.SyntaxTrees.Single(t => t.FilePath == PathOf(type)));

    static IEnumerable<Trap[]> Traps => ((Trap[])
    [
        // 본문이 형식의 필드를 바꾼다. 읽기 전용 속성에 필드가 없으면 생성자가 값을 넣는 것이 컴파일 오류라 생성기는 그 호출을 말하지 않고, 있으면 property 밖의 호출(PMG001)이다.
        new("an accessor that gives a class a field", [In("Reader", "public partial class Box { public Box() => Prop.Check((dynamic)(Name = \"a\")); }"), In("Box", "public partial class Box { public string Name { get => \"\"; } }")],
            Edit("Box", "get => \"\"", "get => field")),
        new("an accessor that starts using the field keyword", [Reader("Pick.Work(new Box())"), Pick, In("Box", "public struct Box { public string Name { get => \"\"; } }")], Edit("Box", "get => \"\"", "get => field")),
        new("an accessor that stops using the field keyword", [Reader("Pick.Work(new Box())"), Pick, In("Box", "public struct Box { public string Name { get { return field; } } }")], Edit("Box", "return field", "return \"\"")),
        new("a body that starts using a parameter of the primary constructor", [Reader("Pick.Work(new Box())"), Pick, In("Box", "public struct Box(string name) { public int Length() => 0; }")], Edit("Box", "=> 0", "=> name.Length")),

        // 본문 안의 지시문은 그 뒤의 선언에도 닿는다. 경고를 오류로 보는 프로젝트에서는 null의 경고가 있는 호출이 오류다.
        new("a nullable directive inside a body",
            [In("Reader", "public class Reader { [Proposition] public void P() => Prop.Check((dynamic)Names.Of(null)); }"), In("Names", "public static class Names\n{\n    public static int First()\n    {\n        // here\n        return 1;\n    }\n\n    public static object Of(string name) => name;\n}\n")],
            Edit("Names", "// here", "\n#nullable disable\n")) { Options = static options => options.WithGeneralDiagnosticOption(ReportDiagnostic.Error) },

        // 식 본문이 없어지면 부분 메서드의 구현이 또 하나의 정의가 된다. 본문의 글자를 빼고 보면 두 선언의 글자가 같다.
        new("an implementation that becomes a second definition", [In("Halves", "public partial class Halves { [Proposition] public partial void P(); }"), In("Other", "public partial class Halves { public partial void P() => Prop.Check(d => { }); }")],
            Edit("Other", " => Prop.Check(d => { })", "")),

        // 본문처럼 보이지만 선언인 값.
        new("a constant", [Named("Limits.Name"), In("Limits", "public static class Limits { public const string Name = \"first\"; }")], Edit("Limits", "first", "second")),
        // 구문 오류가 있는 값은 없는 값이 된다. 해석기가 건너뛴 토큰은 구문 트리의 토큰으로 나오지 않아, 토큰만 견주면 오류가 생긴 것도 없어진 것도 보이지 않는다.
        new("a syntax error in the value of a constant", [Named("Limits.Name"), In("Limits", "public static class Limits { public const string Name = \"first\"; }")], Edit("Limits", "\"first\"", "\"first\" \"first\"")),
        new("a syntax error that is gone from the value of a constant", [Named("Limits.Name"), In("Limits", "public static class Limits { public const string Name = \"first\" \"first\"; }")], Edit("Limits", "\"first\" \"first\"", "\"first\"")),
        new("the value of an enum member", [Named("(int)Level.High == 1 ? \"one\" : \"more\""), In("Level", "public enum Level { Low, High = 1 }")], Edit("Level", "High = 1", "High = 2")),
        new("a parameter that stops being optional", [Reader("Counts.Of(1)"), In("Counts", "public static class Counts { public static void Of(int x, int y = 0) { } public static Task Of(long x) => Task.CompletedTask; }")], Edit("Counts", "int y = 0", "int y")),
        new("the argument of an attribute",
            [Reader("Counts.Of(1)"), In("Counts", "public static class Counts { public static void Of(int x) { } [System.Runtime.CompilerServices.OverloadResolutionPriority(0)] public static Task Of(long x) => Task.CompletedTask; }")], Edit("Counts", "Priority(0)", "Priority(1)")),

        // 다른 파일의 선언.
        new("a method that becomes async", [In("Reader", "public class Reader { [Proposition] public void P() => Prop.Check(Steps.Run); }"), In("Steps", "public static class Steps { public static void Run(Drawer d) { } }")], Edit("Steps", "static void", "static async void")),
        new("an awaiter that appears", [Reader("Jobs.Start()"), In("Jobs", "public class Job; public static class Jobs { public static Job Start() => new(); }")],
            Add(In("Awaiting", "public static class Awaiting { public static System.Runtime.CompilerServices.TaskAwaiter GetAwaiter(this Job job) => default; }"))),
        new("a class that inherits the property's class", [Reader("d.ToString()"), In("Late", "public class Late;")], Edit("Late", "Late", "Late : Reader")),
        new("a class that inherits it no more", [Reader("d.ToString()"), In("Late", "public class Late : Reader;")], Remove("Late")),
        new("a global using that takes a name", [Reader("Pick.Work(new Box())"), Pick, In("Boxes", "public struct Box;")],
            app => Remove("Boxes")(app).AddSyntaxTrees(CSharpSyntaxTree.ParseText("global using Box = System.Object;\n", Sample.ParseOptions, PathOf("Usings"), System.Text.Encoding.UTF8))),
        new("a file with top-level statements", [Reader("Pick.Work(new Program())"), Pick], Add((PathOf("Program"), "Console.WriteLine(1);\n"))),
        new("a file that is only renamed", [Reader("d.ToString()")], app => app.ReplaceSyntaxTree(app.SyntaxTrees[0], app.SyntaxTrees[0].WithFilePath(PathOf("Renamed")))),

        // 형식의 첫 자리는 다른 파일에 있을 수 있고, 그 위의 본문이 길어지면 줄이 밀린다.
        new("a longer body above the first part of a type", [In("Above", "public static class Above\n{\n    public static int Next(int x)\n    {\n        return x;\n    }\n}\n\npublic partial class Shared;\n"), In("Marked", "[Proposition]\npublic partial class Shared;\n")],
            Edit("Above", "return x;", "x++;\n        return x;")),

        // 소스 밖의 것. 빌드를 가르는 표지와 접근할 수 있는 멤버가 여기에 달렸다.
        new("the name of the assembly", [Reader("Shelf.Work(\"a\")")], app => app.WithAssemblyName("Opened")),
        new("another version of a reference", [Reader("Shelf.Work(\"a\")")], app => app.WithReferences([.. app.References.SkipLast(1), Shelf(2)])),
        new("the optimization", [Reader("d.ToString()")], app => app.WithOptions(app.Options.WithOptimizationLevel(OptimizationLevel.Release))),
        new("a preprocessor symbol", [Reader("d.ToString()")], app => app.RemoveAllSyntaxTrees().AddSyntaxTrees(app.SyntaxTrees.Select(t => t.WithRootAndOptions(t.GetRoot(), Sample.ParseOptions.WithPreprocessorSymbols("EXTRA"))))),
    ]).Select(trap => (Trap[])[trap]);

    /// <summary>
    /// 고침을 잇달아 해도 켜 둔 드라이버의 결과(만든 코드와 진단)는 같은 소스를 처음부터 돌린 것과 같다. 함정을 하나씩 보는 위의 테스트와 달리, 여러 고침이 겹치고 되돌려지는 차례를 본다.
    /// </summary>
    [TestMethod]
    public void A_driver_kept_through_edits_agrees_with_a_new_one()
    {
        var random = new Random(1);
        var files = Start();
        var app = Marked(Sample.Compilation(files.Select(f => (f.Key, f.Value))));
        var driver = Sample.Driver().RunGenerators(app);
        List<string> made = [];
        for (var step = 1; step <= 120; step++)
        {
            var (name, path, change) = Edits[random.Next(Edits.Length)];
            var text = files.GetValueOrDefault(path);
            var next = change(text);
            if (next == text) next = Start().GetValueOrDefault(path);
            made.Add(name);
            if (next is null) _ = files.Remove(path);
            else files[path] = next;
            app = Changed(app, path, next);

            driver = driver.RunGenerators(app);

            Assert.AreEqual(ToldAnew(app), Told(driver), $"Step {step}, after: {string.Join(", ", made.TakeLast(6))}");
        }

        static CSharpCompilation Changed(CSharpCompilation app, string path, string? text) => (app.SyntaxTrees.SingleOrDefault(t => t.FilePath == path), text) switch
        {
            ({ } old, { } now) => app.ReplaceSyntaxTree(old, Parsed(now, path)),
            ({ } old, null) => app.RemoveSyntaxTrees(old),
            (null, { } now) => app.AddSyntaxTrees(Parsed(now, path)),
            _ => app,
        };

        // global using은 다른 using보다 앞에 와야 하므로 작업대가 붙이는 using 없이 읽는다.
        static SyntaxTree Parsed(string text, string path) => text.StartsWith("global using", StringComparison.Ordinal)
            ? CSharpSyntaxTree.ParseText(text, Sample.ParseOptions, path, System.Text.Encoding.UTF8)
            : Sample.Parse(text, path);
    }

    static Dictionary<string, string> Start() => new(StringComparer.Ordinal)
    {
        [PathOf("Orders")] = """
            namespace Shop.Tests;

            public class Orders
            {
                [Proposition]
                public void Total() => Prop.Check(d => { if (Money.Add(d.Draw(Gen.Int(0, 9)), Limits.Most) < 0) throw new InvalidOperationException("negative"); });

                [Proposition]
                [Requirement(Limits.Rule)]
                public void Empty() => Prop.Check(d => { if (new Cart(d.Draw(Gen.Int(0, 9))).Count < 0) throw new InvalidOperationException("negative"); });
            }
            """,
        [PathOf("Carts")] = """
            namespace Shop.Tests;

            public class Carts
            {
                [Proposition]
                public void Grows() => Prop.Check(Body);

                static void Body(Drawer d)
                {
                    var cart = new Cart(d.Draw(Gen.Int(0, 9)));
                    if ((cart + cart).Count < cart.Count) throw new InvalidOperationException("shrank");
                }
            }
            """,
        [PathOf("Money")] = """
            namespace Shop.Tests;

            public static class Money
            {
                public static int Add(int a, int b) => a + Rounded(b);

                static int Rounded(int x) => x;
            }
            """,
        [PathOf("Cart")] = """
            namespace Shop.Tests;

            public class Cart(int count)
            {
                public int Count { get; } = count;

                public static Cart operator +(Cart a, Cart b) => new(a.Count + b.Count);
            }
            """,
        [PathOf("Limits")] = """
            namespace Shop.Tests;

            public static class Limits
            {
                public const int Most = 100;
                public const string Rule = "req~order~1";
            }
            """,
    };

    /// <summary>고침 하나. 이미 된 고침이면 파일을 처음 글로 되돌린다.</summary>
    static readonly (string Name, string Path, Func<string?, string?> Change)[] Edits =
    [
        ("a body", PathOf("Orders"), Replace("< 0) throw new InvalidOperationException(\"negative\"); });\n\n", "< 1) throw new InvalidOperationException(\"negative\"); });\n\n")),
        ("a comment in a file with properties", PathOf("Orders"), text => text + "\n// more\n"),
        ("lines above the properties", PathOf("Carts"), text => "\n\n" + text),
        ("a body the property names", PathOf("Carts"), Replace("shrank", "smaller")),
        ("a helper in another file", PathOf("Money"), Replace("a + Rounded(b)", "Rounded(a) + b")),
        ("a helper of a helper", PathOf("Money"), Replace("Rounded(int x) => x;", "Rounded(int x) => x + 1;")),
        ("an operator in another file", PathOf("Cart"), Replace("new(a.Count + b.Count)", "new(b.Count + a.Count)")),
        ("an initializer in another file", PathOf("Cart"), Replace("{ get; } = count;", "{ get; } = count + 1;")),
        ("a constant in another file", PathOf("Limits"), Replace("Most = 100", "Most = 200")),
        ("a requirement in another file", PathOf("Limits"), Replace("req~order~1", "req~order~2")),
        ("a base type in another file", PathOf("Cart"), text => text + "\npublic class Late : Orders { }\n"),
        ("a helper with a new signature", PathOf("Money"), Replace("Add(int a, int b)", "Add(int a, long b)")),
        ("a helper that hides another", PathOf("Money"), text => text + "\npublic static class More { public static int Add(this int a, int b) => b; }\n"),
        ("a renamed type", PathOf("Carts"), Replace("public class Carts", "public class Baskets")),
        ("another namespace", PathOf("Carts"), Replace("namespace Shop.Tests;", "namespace Shop.Tests.Inner;")),
        ("a property more", PathOf("Carts"), Replace("    static void Body", "    [Proposition]\n    public void More() => Prop.Check(d => { });\n\n    static void Body")),
        ("a property with the same ID", PathOf("Same"), text => text is null ? "namespace Shop.Tests;\n\npublic class Same\n{\n    [Proposition(Id = \"Shop.Tests.Orders.Total\")]\n    public void P() => Prop.Check(d => { });\n}\n" : null),
        ("a global using that names another type", PathOf("Usings"), text => text is null ? "global using Limits = System.Math;\n" : null),
        ("a global using that adds an extension", PathOf("Extensions"), text => text is null ? "global using Shop.Extra;\n\nnamespace Shop.Extra { static class Draws { public static int Draw(this Proofmark.Drawer d, Proofmark.Gen<int> gen) => 1; } }\n" : null),
        ("a type that hides the engine's", PathOf("Hiding"), text => text is null ? "namespace Shop.Tests;\n\npublic static class Prop { public static void Check(Action<Drawer> body) { } }\n" : null),
        ("a call outside a property", PathOf("Limits"), Replace("    public const int", "    public static void Loose() => Prop.Check(d => { });\n\n    public const int")),
        ("a pragma inside a body", PathOf("Carts"), Replace("        var cart = new Cart(", "#pragma warning disable CS0168\n        var cart = new Cart(")),
        ("a nullable directive inside a body", PathOf("Carts"), Replace("        if ((cart + cart)", "#nullable disable\n        if ((cart + cart)")),
        ("a region inside a body", PathOf("Carts"), Replace("        if ((cart + cart)", "        #region check\n        #endregion\n        if ((cart + cart)")),
        ("a body without its closing brace", PathOf("Carts"), Replace("(\"shrank\");\n    }", "(\"shrank\");")),
        ("a file with top-level statements", PathOf("Program"), text => text is null ? "Console.WriteLine(Limits.Most);\n" : null),
        ("another part of a type", PathOf("Part"), text => text is null ? "namespace Shop.Tests;\n\npublic partial class Orders;\n" : null),
        ("a copy of a file with properties", PathOf("Copy"), text => text is null ? Start()[PathOf("Carts")] : null),
        ("a syntax error", PathOf("Orders"), Replace("public class Orders", "public class Orders {")),
    ];

    static Func<string?, string?> Replace(string old, string now) => text => text?.Replace(old, now, StringComparison.Ordinal);
}
