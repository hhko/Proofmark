using Proofmark.Cli.Tests;
using Proofmark.Tests;
using static Proofmark.Cli.Tests.Harness;
using static Proofmark.Verdict.Tests.Bench;

namespace Proofmark.Verdict.Tests;

/// <summary>
/// red 기록은 property 본문에 묶인다(`ADR draft-evidence-record`). 본문의 뜻이 바뀌면(생성기 범위, 옵션, 단언, 리터럴) 기록은 무효이고
/// 판정은 증명 아님으로 돌아간다. 뜻이 같은 고침(들여쓰기, 줄바꿈, 주석, #region, CRLF, 파일 경로, 옆 멤버, 빌드하는 머신의 문화권)은
/// 기록을 무효로 만들지 않는다. 앞쪽이 새면 red를 얻은 뒤 property를 약하게 고쳐도 증명됨이 남고(거짓 green), 뒤쪽이 새면 Windows의
/// CRLF 체크아웃이나 서식 도구 한 번에 모든 증명이 사라진다.
/// 초안 밖 가정: 본문은 [Proposition] 메서드의 본문(블록이나 => 식)이고, 해시는 그 안의 토큰으로 정한다. 본문이 부르는 도우미 메서드는
/// 해시에 들지 않는다.
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class BodyHashTests
{
    const string Base = """
            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(d =>
            {
                var Items = d.Draw(Gen.Int(1, 100));
                var b = d.Draw(Gen.Int(1, 100));
                Assert.AreEqual(Items + b, Product.Add(Items, b), "I i");
            });

        """;

    /// <summary>red는 <see cref="Base"/>로, green은 <paramref name="greenMembers"/>로 빌드한다. 제품만 stub에서 구현으로 바뀐다.</summary>
    static CliRun RedThenGreen(DirectoryInfo results, DirectoryInfo project, string greenMembers, string greenPath = Sample.DefaultPath, string greenCulture = "en-US", bool crlf = false)
    {
        using (var red = Build.FromSource([(Sample.DefaultPath, Source(Stub, Base))], [SumId]))
            Red(red, results, project);
        Assert.IsTrue(Records(project).ContainsKey(SumId), "Precondition: the red run wrote a record.");

        return WithCulture(greenCulture, () =>
        {
            var source = Source(Impl, greenMembers);
            if (crlf) source = source.ReplaceLineEndings("\r\n");
            using var green = Build.FromSource([(greenPath, source)], [SumId]);
            return Green(green, results, project);
        });
    }

    /// <summary>뜻이 바뀐 본문. 모두 구현에서 통과하므로, red 기록이 남아 있으면 약해진 property가 증명됨을 받는다.</summary>
    [TestMethod]
    [DataRow("narrower generator", """
            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(d =>
            {
                var Items = d.Draw(Gen.Int(1, 1));
                var b = d.Draw(Gen.Int(1, 100));
                Assert.AreEqual(Items + b, Product.Add(Items, b), "I i");
            });

        """)]
    [DataRow("fewer examples", """
            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(d =>
            {
                var Items = d.Draw(Gen.Int(1, 100));
                var b = d.Draw(Gen.Int(1, 100));
                Assert.AreEqual(Items + b, Product.Add(Items, b), "I i");
            }, new PropertyOptions { Examples = 1 });

        """)]
    [DataRow("assertion compares the product with itself", """
            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(d =>
            {
                var Items = d.Draw(Gen.Int(1, 100));
                var b = d.Draw(Gen.Int(1, 100));
                Assert.AreEqual(Product.Add(Items, b), Product.Add(Items, b), "I i");
            });

        """)]
    [DataRow("assertion commented out", """
            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(d =>
            {
                var Items = d.Draw(Gen.Int(1, 100));
                var b = d.Draw(Gen.Int(1, 100));
                // Assert.AreEqual(Items + b, Product.Add(Items, b), "I i");
            });

        """)]
    [DataRow("assertion under #if false", """
            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(d =>
            {
                var Items = d.Draw(Gen.Int(1, 100));
                var b = d.Draw(Gen.Int(1, 100));
        #if false
                Assert.AreEqual(Items + b, Product.Add(Items, b), "I i");
        #endif
            });

        """)]
    [DataRow("whitespace inside a string literal", """
            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(d =>
            {
                var Items = d.Draw(Gen.Int(1, 100));
                var b = d.Draw(Gen.Int(1, 100));
                Assert.AreEqual(Items + b, Product.Add(Items, b), "I  i");
            });

        """)]
    public void Changing_what_the_body_means_voids_the_red_record(string change, string green) => WithRepository((results, project) =>
    {
        var run = RedThenGreen(results, project, green);

        Assert.AreEqual(NotProven, run.Verdict(SumId), $"{change}: the red record of the old body proved the changed body.\n{run.Stdout}");
        Assert.AreEqual("outdated", run.RedOf(SumId), $"{change}:\n{run.Stdout}");
        Assert.AreEqual(2, run.ExitCode, change);
    });

    /// <summary>뜻이 같은 본문. red 기록은 그대로 유효하고 green은 증명됨이다.</summary>
    [TestMethod]
    [DataRow("reindented and rewrapped", """
        [Proposition(Id = "Sample.Verdict.Sum")]
        public static void P0()
            => Prop.Check( d => {
                  var Items = d.Draw( Gen.Int(1, 100) );
                  var b = d.Draw(Gen.Int(1,100));
                  Assert.AreEqual(Items + b,
                      Product.Add(Items, b),
                      "I i"); } );
        """, Sample.DefaultPath, "en-US", false)]
    [DataRow("comments added", """
            /// <summary>The total adds both amounts.</summary>
            [Proposition(Id = "Sample.Verdict.Sum")] // the sum
            public static void P0() => Prop.Check(d => // draws two amounts
            {
                /* first */ var Items = d.Draw(Gen.Int(1, 100));
                var b = d.Draw(Gen.Int(1, 100)); // second
                Assert.AreEqual(Items + b, Product.Add(Items, b), "I i"); /* checks */
            });

        """, Sample.DefaultPath, "en-US", false)]
    [DataRow("#region inside the body", """
            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(d =>
            {
                #region draws
                var Items = d.Draw(Gen.Int(1, 100));
                var b = d.Draw(Gen.Int(1, 100));
                #endregion
                Assert.AreEqual(Items + b, Product.Add(Items, b), "I i");
            });

        """, Sample.DefaultPath, "en-US", false)]
    [DataRow("CRLF line endings", Base, Sample.DefaultPath, "en-US", true)]
    [DataRow("another file path", Base, "/elsewhere/checkout/Shop.Tests/OrderTotalProperties.cs", "en-US", false)]
    [DataRow("members added before it", """
            static readonly int unused = 42;

            public static int Helper(int x) => x + unused;

            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(d =>
            {
                var Items = d.Draw(Gen.Int(1, 100));
                var b = d.Draw(Gen.Int(1, 100));
                Assert.AreEqual(Items + b, Product.Add(Items, b), "I i");
            });

        """, Sample.DefaultPath, "en-US", false)]
    [DataRow("built under a Turkish culture", Base, Sample.DefaultPath, "tr-TR", false)]
    [DataRow("built under the invariant culture", Base, Sample.DefaultPath, "", false)]
    public void Formatting_and_the_build_machine_keep_the_red_record(string change, string green, string path, string culture, bool crlf) => WithRepository((results, project) =>
    {
        var run = RedThenGreen(results, project, green, path, culture, crlf);

        Assert.AreEqual(Proven, run.Verdict(SumId), $"{change}: a change that keeps the meaning voided the red record.\n{run.Stdout}");
        Assert.AreEqual(0, run.ExitCode, change);
    });

    /// <summary>
    /// 부분 메서드의 property는 특성이 선언 쪽에 있어도 본문은 구현 쪽에 있다. 해시를 선언 쪽(본문 없음)에서 얻으면 어떤 본문 고침도 기록을
    /// 무효로 만들지 못한다.
    /// </summary>
    [TestMethod]
    public void Partial_proposition_is_bound_to_the_body_of_its_implementation_part() => WithRepository((results, project) =>
    {
        const string Declaration = """
            using Microsoft.VisualStudio.TestTools.UnitTesting;

            namespace Built;

            public static partial class Props
            {
                [Proposition(Id = "Sample.Verdict.Sum")]
                public static partial void P0();
            }
            """;
        static string Implementation(string range) => $$"""
            using Microsoft.VisualStudio.TestTools.UnitTesting;

            namespace Built;

            public static partial class Props
            {
                public static partial void P0() => Prop.Check(d =>
                {
                    var Items = d.Draw(Gen.Int({{range}}));
                    Assert.AreEqual(Items + 1, Product.Add(Items, 1));
                });
            }
            """;
        static Build Partial(string product, string range) => Build.FromSource(
            [("/repo/tests/Props.cs", Declaration), ("/repo/tests/Props.Impl.cs", Implementation(range)), ("/repo/src/Product.cs", $"namespace Built;\n\npublic static class Product\n{{\n    {product}\n}}\n")],
            [SumId]);

        using (var red = Partial(Stub, "1, 100"))
            Red(red, results, project);
        using (var weakened = Partial(Impl, "1, 1"))
        {
            var run = Green(weakened, results, project);
            Assert.AreEqual(NotProven, run.Verdict(SumId), "A change in the implementation part kept the red record.\n" + run.Stdout);
        }

        using var same = Partial(Impl, "1, 100");
        var proven = Green(same, results, project);

        Assert.AreEqual(Proven, proven.Verdict(SumId), proven.Stdout);
    });

    /// <summary>
    /// 기록은 property ID에 묶인다. 본문이 똑같은 다른 property(복사해 붙인 것)는 자기 red를 얻어야 한다. 이름을 바꾼 property도 그렇다.
    /// 본문 해시를 기록의 열쇠로 쓰면 복사한 property가 남의 red로 증명된다.
    /// </summary>
    [TestMethod]
    [DataRow(true, DisplayName = "copy beside the original")]
    [DataRow(false, DisplayName = "renamed property")]
    public void Same_body_under_another_ID_needs_its_own_red(bool keepOriginal) => WithRepository((results, project) =>
    {
        using (var red = Of(Stub, (SumId, SumBody), (OtherId, SumBody)))
        {
            Assert.IsInstanceOfType<PropertyFailedException>(red.RunInto(results.FullName, [SumId])[SumId]);
            Report(results.FullName, project.FullName, Record);
        }

        CollectionAssert.AreEqual((string[])[SumId], Records(project).Keys.ToList(), "Precondition: only the property that ran got a red record.");

        using var green = keepOriginal ? Of(Impl, (SumId, SumBody), (OtherId, SumBody)) : Of(Impl, (OtherId, SumBody));
        var run = Green(green, results, project);

        Assert.AreEqual(NotProven, run.Verdict(OtherId), "Another property's red record proved this one.\n" + run.Stdout);
        if (keepOriginal) Assert.AreEqual(Proven, run.Verdict(SumId), run.Stdout);
        Assert.AreEqual(2, run.ExitCode);
    });
}
