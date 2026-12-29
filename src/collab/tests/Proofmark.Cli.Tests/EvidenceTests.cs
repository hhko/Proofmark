using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Emit;
using Proofmark.Tests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 무엇을 증거로 세는가(Q384). 엔진은 결과 파일마다 빌드(테스트 어셈블리의 MVID)를 적고, 생성된 전체 ID 목록도 결과 폴더에 쓴다.
/// CLI는 ID 목록과 같은 빌드의 결과만 증거로 센다. 목록에 있는데 같은 빌드의 결과가 없으면 남은 작업(2)이다. 다른 빌드의 결과는
/// 세지 않는다. 같은 빌드라도 그 테스트 어셈블리의 이번 실행이 낸 결과만 센다(Q387). 테스트 어셈블리의 MVID는 제품 어셈블리의
/// 본문이 바뀌어도 그대로일 수 있어서, 이전 실행의 통과가 지금 제품의 증거가 되지 못한다. 그래서 필터한 실행은 건너뛴 property를
/// 남은 작업으로 남긴다. 실행 하나는 테스트 어셈블리를 한 번 불러온 것이다(<see cref="Build.Rerun"/>).
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EvidenceTests
{
    const string P = "Sample.Evidence.P";
    const string Q = "Sample.Evidence.Q";

    /// <summary>앞서 돌린 proofmark test의 세션. 같은 세션의 옛 빌드와 앞 실행이 남긴 것은 KeptResultsTests가 본다(#187).</summary>
    const string EarlierSession = "earlier-session";

    static readonly Spec PassingP = new(P, Passes);
    static readonly Spec PassingQ = new(Q, Passes);

    /// <summary>(a) 목록에 있지만 이번에 돌지 않아 결과가 없는 property는 남은 작업이고, 리포트에 그렇게 보인다.</summary>
    [TestMethod]
    public void Listed_property_without_a_result_is_remaining_work()
    {
        var directory = NewDirectory();
        using var build = Build.Of([PassingP, PassingQ]);
        try
        {
            build.RunInto(directory.FullName, [P]);
            var run = Report(directory.FullName);

            Assert.AreEqual(2, run.ExitCode, run.Stdout);
            Assert.AreEqual(NotProven, run.Verdict(P));
            Assert.AreEqual(NotRun, run.Verdict(Q));
            CollectionAssert.AreEquivalent((string[])["id", "verdict"], run.Entry(Q).EnumerateObject().Select(p => p.Name).ToList());
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// (c) 같은 빌드의 이전 실행 결과는 세지 않는다(Q387, Q384 (c)를 뒤집음). P와 Q를 두 실행에서 따로 필터해 돌리면, 마지막 실행에서
    /// 돌지 않은 P는 남은 작업이다. 앞 실행은 앞 세션이다. 한 세션의 실행들은 모두 센다(Q504, SessionTests).
    /// </summary>
    [TestMethod]
    public void Same_build_result_from_an_earlier_filtered_run_does_not_count()
    {
        var directory = NewDirectory();
        using var build = Build.Of([PassingP, PassingQ]);
        using var rerun = build.Rerun();
        try
        {
            WithVariable(SessionVariable, EarlierSession, () => build.RunInto(directory.FullName, [P]));
            rerun.RunInto(directory.FullName, [Q]);
            var run = Report(directory.FullName);

            Assert.AreEqual(2, run.ExitCode, run.Stdout);
            Assert.AreEqual(NotRun, run.Verdict(P));
            Assert.AreEqual(NotProven, run.Verdict(Q));
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>Q387: 전체를 돈 뒤 같은 빌드를 필터해 다시 돌리면, 건너뛴 property는 앞 실행(앞 세션)의 통과가 있어도 남은 작업(2)이다.</summary>
    [TestMethod]
    public void Filtered_rerun_leaves_the_skipped_property_remaining()
    {
        var directory = NewDirectory();
        using var build = Build.Of([PassingP, PassingQ]);
        using var rerun = build.Rerun();
        try
        {
            WithVariable(SessionVariable, EarlierSession, () => build.RunInto(directory.FullName));
            rerun.RunInto(directory.FullName, [P]);
            var run = Report(directory.FullName);

            Assert.AreEqual(2, run.ExitCode, run.Stdout);
            Assert.AreEqual(NotProven, run.Verdict(P));
            Assert.AreEqual(NotRun, run.Verdict(Q));
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// Q397: 한 실행 안에서 같은 ID가 여러 번 돌고(예: [DataRow] 행마다) 그중 하나라도 실패하면, 같은 실행의 뒤 통과가 그 실패를 덮지
    /// 않는다. 리포트는 실패이고 1이다.
    /// </summary>
    [TestMethod]
    public void Failure_in_a_run_is_not_overwritten_by_a_later_pass_of_the_same_ID()
    {
        const string Rows = "Sample.Evidence.Rows";
        var directory = NewDirectory();
        using var build = Build.Of([new(Rows, """d => { d.Draw(Gen.Int(0, 10)); if (Hooks.Cases++ == 0) throw new InvalidOperationException("row 1"); }""")]);
        try
        {
            var first = build.RunInto(directory.FullName)[Rows];
            var second = build.RunInto(directory.FullName)[Rows];
            Assert.IsInstanceOfType<PropertyFailedException>(first, "Precondition: the first row fails.");
            Assert.IsNull(second, $"Precondition: the second row passes: {second}");

            var run = Report(directory.FullName);

            Assert.AreEqual("failed", run.Verdict(Rows), run.Stdout);
            Assert.AreEqual(1, run.ExitCode);
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>Q387: 필터한 실행이 남긴 남은 작업은 전체를 다시 돌리면 사라진다.</summary>
    [TestMethod]
    public void Full_rerun_clears_the_remaining_work_of_a_filtered_run()
    {
        var directory = NewDirectory();
        using var build = Build.Of([PassingP, PassingQ]);
        using var filtered = build.Rerun();
        using var full = build.Rerun();
        try
        {
            build.RunInto(directory.FullName);
            filtered.RunInto(directory.FullName, [P]);
            var afterFilter = Report(directory.FullName);
            full.RunInto(directory.FullName);
            var afterFull = Report(directory.FullName);

            Assert.AreEqual(2, afterFilter.ExitCode, afterFilter.Stdout);
            // #226(예전 Q383): 거부한 stub 없이 통과한 property는 증명 아님이라 0이 아니라 2다. 필터의 남은 작업(not-run)은 사라진다.
            Assert.AreEqual(2, afterFull.ExitCode, afterFull.Stdout);
            Assert.AreEqual(NotProven, afterFull.Verdict(P));
            Assert.AreEqual(NotProven, afterFull.Verdict(Q));
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// Q387: 같은 빌드의 앞 세션이 남긴 결과 파일은 증거가 아니다. 실패도 마찬가지다. 앞 세션에서 실패한 Q를 이번 실행에서 돌지 않으면
    /// 리포트는 Q를 실패(1)로 보이지 않고 남은 작업(2)으로 보인다.
    /// </summary>
    [TestMethod]
    public void Result_file_from_the_previous_run_of_the_same_build_is_not_counted()
    {
        var directory = NewDirectory();
        using var build = Build.Of([PassingP, new(Q, """d => { d.Draw(Gen.Int(0, 10)); if (Hooks.Cases == 1) throw new InvalidOperationException("MESSAGE-MARKER"); }""")]);
        using var rerun = build.Rerun();
        try
        {
            build.SetHook("Cases", 1);
            build.RunInto(directory.FullName);
            Assert.AreEqual("failed", Report(directory.FullName).Verdict(Q), "Precondition: Q failed in the previous run.");
            rerun.RunInto(directory.FullName, [P]);
            var run = Report(directory.FullName);

            Assert.AreEqual(NotRun, run.Verdict(Q), run.Stdout);
            Assert.AreEqual(2, run.ExitCode);
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// (b) 앞 세션에서 돈 옛 빌드의 결과는 세지 않는다. 옛 빌드에서 실패했던 P를 새 빌드에서 돌리지 않으면, P는 실패(1)도 통과도 아닌 남은 작업이다.
    /// 옛 빌드에서 통과했던 P도 마찬가지다. 그렇지 않으면 지금 코드에서 실패하는 property가 지난 통과로 초록을 낸다.
    /// </summary>
    [TestMethod]
    [DataRow(Throws, DisplayName = "old build failed")]
    [DataRow(Passes, DisplayName = "old build passed")]
    public void Result_from_an_older_build_does_not_count(string oldBody)
    {
        var directory = NewDirectory();
        try
        {
            using (var old = Build.Of([new(P, oldBody), PassingQ], note: "old"))
                WithVariable(SessionVariable, EarlierSession, () => old.RunInto(directory.FullName));
            using var current = Build.Of([new(P, Throws), PassingQ], note: "current");
            current.RunInto(directory.FullName, [Q]);
            var run = Report(directory.FullName);

            Assert.AreEqual(NotRun, run.Verdict(P), run.Stdout);
            Assert.AreEqual(NotProven, run.Verdict(Q));
            Assert.AreEqual(2, run.ExitCode);
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// (d) 목록에 없는 ID의 결과는 증거가 아니다. 리포트에 싣지 않고 판정을 바꾸지 않는다. 앞 세션의 옛 빌드에만 있던 property(지운 property)와,
    /// 생성기를 거치지 않고 돈 property가 그렇다.
    /// </summary>
    [TestMethod]
    public void Result_for_an_ID_outside_the_list_is_ignored()
    {
        var directory = NewDirectory();
        try
        {
            using (var old = Build.Of([PassingP, new("Sample.Evidence.Removed", Throws)], note: "old"))
                WithVariable(SessionVariable, EarlierSession, () => old.RunInto(directory.FullName));
            using var current = Build.Of([PassingP], note: "current");
            current.RunInto(directory.FullName);
            WithVariable(ResultsVariable, directory.FullName, () =>
                Assert.ThrowsExactly<PropertyFailedException>(() => PropertyEntry.Check("Sample.Evidence.Unlisted", _ => throw new InvalidOperationException("unlisted"), null)));

            var run = Report(directory.FullName);

            CollectionAssert.AreEqual((string[])[P], run.Ids, run.Stdout);
            // #226(예전 Q383): 통과한 P는 거부한 stub이 없어 2다. 목록 밖의 실패가 섞이면 1이 된다.
            Assert.AreEqual(2, run.ExitCode, run.Stdout);
            Assert.AreEqual(NotProven, run.Verdict(P));
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// (e) 두 테스트 어셈블리가 한 폴더에 쓰면 목록은 어셈블리마다 따로이고, 리포트는 둘을 합친다. 한 어셈블리를 다시 빌드해도
    /// 다른 어셈블리의 증거는 그대로 센다.
    /// </summary>
    [TestMethod]
    public void Two_assemblies_in_one_folder_are_judged_each_by_its_own_build()
    {
        var directory = NewDirectory();
        using var second = Build.Of([PassingQ], "SecondTests");
        try
        {
            using (var first = Build.Of([PassingP], "FirstTests", note: "old"))
                first.RunInto(directory.FullName);
            second.RunInto(directory.FullName);
            var bothBuilt = Peek(directory.FullName);

            using var rebuilt = Build.Of([PassingP, new("Sample.Evidence.New", Passes)], "FirstTests", note: "current");
            rebuilt.RunInto(directory.FullName, ["Sample.Evidence.New"]);
            var afterRebuild = Report(directory.FullName);

            // #226(예전 Q383): 거부한 stub 없이 통과한 property만 있으므로 2다.
            Assert.AreEqual(2, bothBuilt.ExitCode, bothBuilt.Stdout);
            Assert.AreEqual(NotProven, bothBuilt.Verdict(P));
            Assert.AreEqual(NotProven, bothBuilt.Verdict(Q));
            CollectionAssert.AreEqual((string[])[P, Q], bothBuilt.Ids);
            Assert.AreEqual(NotRun, afterRebuild.Verdict(P), afterRebuild.Stdout);
            Assert.AreEqual(NotProven, afterRebuild.Verdict(Q), "A rebuild of FirstTests must not void the evidence of SecondTests.");
            Assert.AreEqual(NotProven, afterRebuild.Verdict("Sample.Evidence.New"));
            Assert.AreEqual(2, afterRebuild.ExitCode);
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// (e) 두 어셈블리가 같은 ID를 쓰면 리포트의 키가 겹쳐 어느 증거인지 알 수 없다. 판정 코드(0, 1, 2)가 아닌 오류로 멈추고 그 ID를 알린다.
    /// </summary>
    [TestMethod]
    public void Same_ID_in_two_assemblies_is_an_error_naming_the_ID()
    {
        var directory = NewDirectory();
        using var first = Build.Of([PassingP], "FirstTests");
        using var second = Build.Of([new(P, Throws)], "SecondTests");
        try
        {
            first.RunInto(directory.FullName);
            second.RunInto(directory.FullName);
            var run = Report(directory.FullName);

            Assert.IsFalse(run.ExitCode is 0 or 1 or 2, $"exit code {run.ExitCode}");
            StringAssert.Contains(run.Stderr, P);
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// Q390: PROOFMARK_RESULTS가 없고 기본 폴더(AppContext.BaseDirectory/proofmark)를 쓸 수 없으면, 통과하는 property는 그대로 통과한다.
    /// 리포트에는 증거가 없어 남은 작업(2)이다. 기본 폴더의 자리를 파일로 막아 폴더를 만들 수 없게 한다.
    /// </summary>
    [TestMethod]
    public void Unwritable_default_folder_does_not_fail_a_passing_property()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "proofmark");
        Delete(new DirectoryInfo(folder));
        File.WriteAllText(folder, "not a folder");
        using var build = Build.Of([PassingP, PassingQ]);
        try
        {
            Exception? outcome = null;
            WithVariable(ResultsVariable, null, () => outcome = build.Run(P));
            var run = Report(folder);

            Assert.IsNull(outcome, $"{outcome}");
            Assert.AreEqual(2, run.ExitCode, run.Stdout + run.Stderr);
            Assert.IsFalse(run.Stdout.Contains($"\"{NotProven}\"", StringComparison.Ordinal) || run.Stdout.Contains($"\"{Proven}\"", StringComparison.Ordinal), run.Stdout);
        }
        finally
        {
            File.Delete(folder);
        }
    }

    /// <summary>Q390: PROOFMARK_RESULTS로 정한 폴더를 쓸 수 없으면 property는 지금처럼 실패한다. 사용자가 고른 증거 자리가 조용히 비지 않게.</summary>
    [TestMethod]
    public void Unwritable_configured_folder_fails_the_property()
    {
        var parent = NewDirectory();
        var blocked = Path.Combine(parent.FullName, "results");
        File.WriteAllText(blocked, "not a folder");
        using var build = Build.Of([PassingP]);
        try
        {
            Exception? outcome = null;
            WithVariable(ResultsVariable, blocked, () => outcome = build.Run(P));

            Assert.IsNotNull(outcome, "A passing property must fail when the configured results folder cannot be written.");
        }
        finally
        {
            Delete(parent);
        }
    }

    /// <summary>PROOFMARK_RESULTS가 없으면 테스트 어셈블리 옆(AppContext.BaseDirectory)의 proofmark/ 폴더에 결과와 ID 목록을 쓴다.</summary>
    [TestMethod]
    public void Without_the_variable_results_go_to_proofmark_next_to_the_test_assembly()
    {
        var folder = new DirectoryInfo(Path.Combine(AppContext.BaseDirectory, "proofmark"));
        Delete(folder);
        using var build = Build.Of([PassingP, PassingQ]);
        try
        {
            WithVariable(ResultsVariable, null, () => Assert.IsNull(build.Run(P)));
            folder.Refresh();
            Assert.IsTrue(folder.Exists, folder.FullName);
            var run = Report(folder.FullName);

            Assert.AreEqual(NotProven, run.Verdict(P), run.Stdout);
            Assert.AreEqual(NotRun, run.Verdict(Q), "The ID list must be written there too.");
        }
        finally
        {
            Delete(folder);
        }
    }

    /// <summary>
    /// 거짓 초록. 제품 메서드의 본문만 바뀌면 테스트 어셈블리는 제품의 공개 모양만 보므로, 결정적 빌드에서 MVID가 그대로다.
    /// 그 뒤 그 property를 건너뛴 필터 실행의 리포트가 바뀌기 전의 통과를 증거로 세면, 지금 제품에서 실패하는 property가 0으로 끝난다.
    /// Q387: 이번 실행에서 돌지 않은 property는 남은 작업이므로, 건너뛴 property는 not-run이고 리포트는 2다. Q504가 "마지막 실행만 센다"를 없앤 뒤로는
    /// 두 실행을 가르는 것이 세션뿐이다(Q507: proofmark test 한 번이 세션 하나). 그래서 고친 뒤의 실행은 새 세션이다(<see cref="ShopBuild.RunInto"/>).
    /// </summary>
    [TestMethod]
    public void Pass_from_before_a_product_body_change_is_not_evidence()
    {
        var directory = NewDirectory();
        var scratch = NewDirectory();
        using var before = ShopBuild.Of("a + b");
        using var after = ShopBuild.Of("a - b");
        try
        {
            before.RunInto(directory.FullName, [ShopBuild.Total, ShopBuild.Other]);
            var first = Report(directory.FullName);
            // #226(예전 Q383): 거부한 stub이 없으므로 맞는 제품의 통과도 0이 아니라 증명 아님(2)이다.
            Assert.AreEqual(NotProven, first.Verdict(ShopBuild.Total), "Precondition: the correct product passes.\n" + first.Stdout);
            Assert.AreEqual(2, first.ExitCode, first.Stdout);
            Assert.AreNotEqual(before.ProductMvid, after.ProductMvid, "Precondition: the product changed.");
            Assert.AreEqual(before.TestMvid, after.TestMvid,
                "The test assembly got a new MVID when only a product method body changed, so this setup does not reproduce the false green; the scenario needs a different setup.");
            after.RunInto(scratch.FullName, [ShopBuild.Total]);
            Assert.IsInstanceOfType<PropertyFailedException>(after.Outcomes[ShopBuild.Total], "Precondition: the changed product really fails the property.");

            after.RunInto(directory.FullName, [ShopBuild.Other]);
            var run = Report(directory.FullName);

            Assert.AreEqual(NotRun, run.Verdict(ShopBuild.Total), "The report counted the pass from before the product change.\n" + run.Stdout);
            Assert.AreEqual(NotProven, run.Verdict(ShopBuild.Other));
            Assert.AreEqual(2, run.ExitCode);
        }
        finally
        {
            Delete(directory);
            Delete(scratch);
        }
    }

    /// <summary>
    /// 제품 어셈블리(Shop)와 그것을 참조하는 테스트 어셈블리(Shop.Tests)를 SDK처럼 결정적으로 빌드한다. 테스트 어셈블리는 제품의
    /// 참조 어셈블리(공개 모양만)를 보고 컴파일하고, 실행할 때는 제품의 실제 어셈블리와 함께 한 문맥에 불러온다.
    /// </summary>
    sealed class ShopBuild : IDisposable
    {
        public const string Total = "Shop.Tests.Total_adds_both_amounts";
        public const string Other = "Shop.Tests.Other";

        const string TestSource = """
            using Shop;
            namespace Shop.Tests;
            public static class Props
            {
                [Proposition(Id = "Shop.Tests.Total_adds_both_amounts")]
                public static void Total() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    var b = d.Draw(Gen.Int(1, 100));
                    if (Order.Total(a, b) != a + b) throw new InvalidOperationException("wrong total");
                });

                [Proposition(Id = "Shop.Tests.Other")]
                public static void Other() => Prop.Check(d => d.Draw(Gen.Int(0, 10)));
            }
            """;

        readonly Context context;
        readonly Assembly tests;

        ShopBuild(Context context, Assembly tests, Guid productMvid)
        {
            this.context = context;
            this.tests = tests;
            ProductMvid = productMvid;
        }

        public Guid ProductMvid { get; }

        public Guid TestMvid => tests.ManifestModule.ModuleVersionId;

        public Dictionary<string, Exception?> Outcomes { get; } = [with(StringComparer.Ordinal)];

        public static ShopBuild Of(string totalBody)
        {
            var product = Sample.Compilation([("/repo/src/Order.cs", "namespace Shop;\npublic static class Order\n{\n    public static int Total(int a, int b) => " + totalBody + ";\n}\n")], "Shop");
            product = product.WithOptions(product.Options.WithDeterministic(true));
            var productImage = Emit(product, metadataOnly: false);
            var productReference = MetadataReference.CreateFromImage(Emit(product, metadataOnly: true));

            var compilation = Sample.Compilation([("/repo/tests/Props.cs", TestSource)], "Shop.Tests").AddReferences(productReference);
            compilation = compilation.WithOptions(compilation.Options.WithDeterministic(true));
            var (_, build) = Sample.Run(Sample.Driver(), compilation);
            Assert.IsEmpty(build.Errors, string.Join("\n", build.Errors));
            var testImage = Emit(build.Output, metadataOnly: false);

            var context = new Context();
            context.Product = context.LoadFromStream(new MemoryStream(productImage));
            var tests = context.LoadFromStream(new MemoryStream(testImage));
            DeployedLibraries.Declare(tests, testImage, productImage);
            RuntimeHelpers.RunModuleConstructor(tests.ManifestModule.ModuleHandle);
            return new(context, tests, context.Product.ManifestModule.ModuleVersionId);
        }

        /// <summary>
        /// 고른 property를 그 폴더의 세션(<see cref="Harness.InSession"/>)으로 돌린다. 작업대가 판정한 폴더에 다시 돌리면 새 세션이다. proofmark test 한 번이
        /// 세션 하나이고(Q507), 판정한 세션은 봉인되어 결과가 늘지 않는 것과 같다.
        /// </summary>
        public void RunInto(string directory, IEnumerable<string> which) => InSession(directory, () =>
            WithVariable(ResultsVariable, directory, () =>
            {
                foreach (var id in which)
                {
                    var method = tests.GetType("Shop.Tests.Props")!.GetMethod(id == Total ? "Total" : "Other")!;
                    try
                    {
                        method.Invoke(null, null);
                        Outcomes[id] = null;
                    }
                    catch (TargetInvocationException wrapped) when (wrapped.InnerException is not null)
                    {
                        Outcomes[id] = wrapped.InnerException;
                    }
                }
            }));

        public void Dispose() => context.Unload();

        static byte[] Emit(Compilation compilation, bool metadataOnly)
        {
            using var image = new MemoryStream();
            var emitted = compilation.Emit(image, options: new EmitOptions(metadataOnly: metadataOnly));
            Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
            return image.ToArray();
        }

        sealed class Context() : AssemblyLoadContext("proofmark-shop", isCollectible: true)
        {
            public Assembly? Product { get; set; }

            protected override Assembly? Load(AssemblyName assemblyName) => assemblyName.Name == "Shop" ? Product : null;
        }
    }
}
