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
/// 본문 해시는 [Proposition] 메서드의 본문과, 그 본문이 테스트 컴파일 안에서 닿는 코드를 재귀로 모두 덮는다(Q406): Prop.Check에 넘긴 메서드,
/// 도우미 메서드, 로컬 함수, 람다, 필드와 속성의 초기화 식(필드에 둔 생성기), 상수. 다른 어셈블리의 제품 코드는 구현이므로 들지 않는다.
/// 지나치게 무효로 만드는 것은 받아들인다. 해시는 토큰으로 정하므로, 뜻이 같은 다시 쓰기도 기록을 무효로 만들 수 있다(Q407, #81).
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
        var source = Props(greenMembers);
        if (crlf) source = source.ReplaceLineEndings("\r\n");
        return RedThenGreen(results, project, [(Sample.DefaultPath, Props(Base))], [(greenPath, source)], greenCulture);
    }

    /// <summary>red는 테스트 파일 <paramref name="red"/>를 stub에 대고, green은 테스트 파일 <paramref name="green"/>을 구현에 대고 빌드한다.</summary>
    static CliRun RedThenGreen(DirectoryInfo results, DirectoryInfo project, (string Path, string Source)[] red, (string Path, string Source)[] green, string greenCulture = "en-US")
    {
        using (var stub = Compile(Stub, red, [SumId]))
            Red(stub, results, project);
        Assert.IsTrue(Records(project).ContainsKey(SumId), "Precondition: the red run wrote a record.");

        return WithCulture(greenCulture, () =>
        {
            using var built = Compile(Impl, green, [SumId]);
            return Green(built, results, project);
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
        static Build Partial(string product, string range) =>
            Compile(product, [("/repo/tests/Props.cs", Declaration), ("/repo/tests/Props.Impl.cs", Implementation(range))], [SumId]);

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

    /// <summary>테스트 컴파일 안의 둘째 파일 머리. 도우미, 상수, 생성기를 property와 다른 파일에 둔다.</summary>
    const string ChecksHeader = "using Microsoft.VisualStudio.TestTools.UnitTesting;\n\nnamespace Built;\n\n";

    /// <summary>red와 green의 테스트 파일. 두 틀(Props 멤버, 둘째 파일)의 @@를 <paramref name="value"/>로 바꾼다.</summary>
    static (string Path, string Source)[] Tests(string members, string checks, string value) =>
        [(Sample.DefaultPath, Props(members.Replace("@@", value, StringComparison.Ordinal))), ("/repo/tests/Checks.cs", ChecksHeader + checks.Replace("@@", value, StringComparison.Ordinal))];

    /// <summary>
    /// 본문 밖에서 property를 약하게 하는 길(Q406). 본문의 토큰은 그대로이고, 본문이 테스트 컴파일 안에서 닿는 코드만 바뀐다. 모두 구현에서
    /// 통과하므로, red 기록이 남아 있으면 약해진 property가 증명됨을 받는다.
    /// </summary>
    [TestMethod]
    [DataRow("assertion removed from a helper the body calls", """
            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(d => Checks.Sum(d));

        """, """
        public static class Checks
        {
            public static void Sum(Drawer d)
            {
                var a = d.Draw(Gen.Int(1, 100));
                @@;
            }
        }
        """, "Assert.AreEqual(a + 1, Product.Add(a, 1))", "_ = Product.Add(a, 1)")]
    [DataRow("assertion removed from the method passed to Prop.Check", """
            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(Sum);

            static void Sum(Drawer d)
            {
                var a = d.Draw(Gen.Int(1, 100));
                @@;
            }

        """, "", "Assert.AreEqual(a + 1, Product.Add(a, 1))", "_ = Product.Add(a, 1)")]
    [DataRow("assertion removed two helpers deep", """
            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(d => Checks.Sum(d));

        """, """
        public static class Checks
        {
            public static void Sum(Drawer d) => Verify(d.Draw(Gen.Int(1, 100)));

            static void Verify(int a) => @@;
        }
        """, "Assert.AreEqual(a + 1, Product.Add(a, 1))", "_ = Product.Add(a, 1)")]
    [DataRow("assertion removed from a local function of a helper", """
            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(d => Checks.Sum(d));

        """, """
        public static class Checks
        {
            public static void Sum(Drawer d)
            {
                Verify(d.Draw(Gen.Int(1, 100)));

                static void Verify(int a) => @@;
            }
        }
        """, "Assert.AreEqual(a + 1, Product.Add(a, 1))", "_ = Product.Add(a, 1)")]
    [DataRow("assertion removed from a lambda stored in a field", """
            static readonly Action<int> Verify = a => { @@; };

            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(d => Verify(d.Draw(Gen.Int(1, 100))));

        """, "", "Assert.AreEqual(a + 1, Product.Add(a, 1))", "_ = Product.Add(a, 1)")]
    [DataRow("expected value computed by an extension method that calls the product", """
            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(d =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                Assert.AreEqual(a.Expected(), Product.Add(a, 1));
            });

        """, """
        public static class Expectations
        {
            public static int Expected(this int a) => @@;
        }
        """, "a + 1", "Product.Add(a, 1)")]
    [DataRow("generator in a field narrowed", """
            static readonly Gen<int> Amounts = Gen.Int(@@);

            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(d =>
            {
                var a = d.Draw(Amounts);
                Assert.AreEqual(a + 1, Product.Add(a, 1));
            });

        """, "", "1, 100", "0, 0")]
    [DataRow("generator in an expression-bodied property narrowed", """
            static Gen<int> Amounts => Gen.Int(@@);

            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(d =>
            {
                var a = d.Draw(Amounts);
                Assert.AreEqual(a + 1, Product.Add(a, 1));
            });

        """, "", "1, 100", "0, 0")]
    [DataRow("generator in a property initializer narrowed", """
            static Gen<int> Amounts { get; } = Gen.Int(@@);

            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(d =>
            {
                var a = d.Draw(Amounts);
                Assert.AreEqual(a + 1, Product.Add(a, 1));
            });

        """, "", "1, 100", "0, 0")]
    [DataRow("constant changed", """
            const int Low = @@;

            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(d =>
            {
                var a = d.Draw(Gen.Int(Low, 100));
                Assert.AreEqual(a + 1, Product.Add(a, 1));
            });

        """, "", "1", "100")]
    [DataRow("constant in another file reached through a helper", """
            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(d =>
            {
                var a = d.Draw(Checks.Amounts());
                Assert.AreEqual(a + 1, Product.Add(a, 1));
            });

        """, """
        public static class Limits
        {
            public const int High = @@;
        }

        public static class Checks
        {
            public static Gen<int> Amounts() => Gen.Int(0, Limits.High);
        }
        """, "100", "0")]
    [DataRow("options in a field", """
            static readonly PropertyOptions Few = new() { Examples = @@ };

            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(d =>
            {
                var a = d.Draw(Gen.Int(0, 100));
                Assert.AreEqual(a + 1, Product.Add(a, 1));
            }, Few);

        """, "", "100", "1")]
    [DataRow("mutually recursive helpers changed", """
            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(d =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                if (Checks.Reaches(a)) Assert.AreEqual(a + 1, Product.Add(a, 1));
            });

        """, """
        public static class Checks
        {
            public static bool Reaches(int n) => n <= 0 || Again(n - 1);

            static bool Again(int n) => @@;
        }
        """, "Reaches(n)", "false")]
    [DataRow("self-recursive helper changed", """
            [Proposition(Id = "Sample.Verdict.Sum")]
            public static void P0() => Prop.Check(d =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                if (Checks.Depth(a) == 0) Assert.AreEqual(a + 1, Product.Add(a, 1));
            });

        """, """
        public static class Checks
        {
            public static int Depth(int n) => n <= 0 ? @@ : Depth(n - 1);
        }
        """, "0", "1")]
    public void Weakening_through_code_the_body_reaches_voids_the_red_record(string change, string members, string checks, string red, string green) => WithRepository((results, project) =>
    {
        var run = RedThenGreen(results, project, Tests(members, checks, red), Tests(members, checks, green));

        Assert.AreEqual(NotProven, run.Verdict(SumId), $"{change}: the red record of the old code proved the weakened property.\n{run.Stdout}");
        Assert.AreEqual("outdated", run.RedOf(SumId), $"{change}:\n{run.Stdout}");
        Assert.AreEqual(2, run.ExitCode, change);
    });

    /// <summary>
    /// 본문이 닿지 않는 테스트 코드는 기록을 무효로 만들지 않는다. 같은 클래스의 부르지 않는 도우미, 쓰지 않는 상수와 생성기, 다른 파일의
    /// 다른 클래스가 바뀌어도 증명됨이다. 본문이 닿는 도우미(Checks.Sum)와 생성기(Amounts)는 그대로다.
    /// </summary>
    [TestMethod]
    [DataRow("a helper beside the called one", "public static void Other(Drawer d) { @@ }", "", "Assert.Fail();", "")]
    [DataRow("an unused constant", "const int Unused = @@;", "", "100", "1")]
    [DataRow("an unused generator field", "static readonly Gen<int> Unused = Gen.Int(@@);", "", "1, 100", "0, 0")]
    [DataRow("a class in another file", "", "public static class Unrelated { public static int Twice(int x) => @@; }", "x * 2", "x + x")]
    public void Code_the_body_does_not_reach_keeps_the_red_record(string change, string beside, string elsewhere, string red, string green) => WithRepository((results, project) =>
    {
        var members = """
                static readonly Gen<int> Amounts = Gen.Int(1, 100);

                [Proposition(Id = "Sample.Verdict.Sum")]
                public static void P0() => Prop.Check(d => Checks.Sum(d, Amounts));

            """ + "    " + beside + "\n";
        var checks = """
            public static class Checks
            {
                public static void Sum(Drawer d, Gen<int> amounts)
                {
                    var a = d.Draw(amounts);
                    Assert.AreEqual(a + 1, Product.Add(a, 1));
                }
            }

            """ + elsewhere + "\n";

        var run = RedThenGreen(results, project, Tests(members, checks, red), Tests(members, checks, green));

        Assert.AreEqual(Proven, run.Verdict(SumId), $"{change}: code the property does not reach voided its red record.\n{run.Stdout}");
        Assert.AreEqual(0, run.ExitCode, change);
    });

    /// <summary>
    /// 제품 코드는 다른 어셈블리에 있으므로 해시에 들지 않는다(Q406). 본문이 제품의 메서드, 속성, 그 메서드가 부르는 제품 안의 도우미에 닿아도,
    /// stub에서 구현으로 바꾸는 것은 기록을 무효로 만들지 않는다. 들면 red 다음 green이 늘 outdated다.
    /// </summary>
    [TestMethod]
    public void Changing_product_code_keeps_the_red_record() => WithRepository((results, project) =>
    {
        const string Members = """
                [Proposition(Id = "Sample.Verdict.Sum")]
                public static void P0() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, Product.Limit));
                    Assert.AreEqual(a + 1, Product.Add(a, 1));
                });

            """;
        const string StubProduct = """
            public static int Limit => 100;
                public static int Add(int a, int b) => Zero();
                static int Zero() => 0;
            """;
        const string ImplProduct = """
            public static int Limit { get; } = 100;
                public static int Add(int a, int b) => Sum(a, b);
                static int Sum(int a, int b) => checked(a + b);
                internal const string Note = "implemented";
            """;

        using (var red = Compile(StubProduct, Members, SumId))
            Red(red, results, project);
        using var green = Compile(ImplProduct, Members, SumId);
        var run = Green(green, results, project);

        Assert.AreEqual(Proven, run.Verdict(SumId), "Changing the product voided the red record.\n" + run.Stdout);
        Assert.AreEqual("recorded", run.RedOf(SumId), run.Stdout);
        Assert.AreEqual(0, run.ExitCode);
    });

    /// <summary>
    /// 본문이 닿는 코드가 자기를 부르거나 서로 부르거나(파일을 건너), 필드 초기화 식이 메서드를 거쳐 그 필드로 돌아오거나, [Proposition] 메서드
    /// 자신을 가리켜도 해시 계산은 끝나고 값이 빌드마다 같다. 끝나지 않으면 빌드가 멈추고, 값이 흔들리면 같은 코드의 green이 증명 아님이다.
    /// </summary>
    [TestMethod]
    public void Recursive_code_the_body_reaches_hashes_to_a_stable_value() => WithRepository((results, project) =>
    {
        const string Members = """
                static readonly int Start = Checks.Seed();
                static readonly string Name = nameof(P0);

                [Proposition(Id = "Sample.Verdict.Sum")]
                public static void P0() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    if (Checks.Even(a + Start) || Checks.Odd(a) || Checks.Depth(a) == 0) Assert.AreEqual(a + 1, Product.Add(a, 1), Name);
                });

                public static int Base => Start;

            """;
        const string Checks = """
            public static class Checks
            {
                public static int Seed() => Props.Base * 0;

                public static bool Even(int n) => n == 0 || More.Odd(n - 1);

                public static bool Odd(int n) => n != 0 && Even(n - 1);

                public static int Depth(int n) => n <= 0 ? 0 : Depth(n - 1);
            }

            public static class More
            {
                public static bool Odd(int n) => Checks.Odd(n);
            }
            """;

        var run = RedThenGreen(results, project, Tests(Members, Checks, ""), Tests(Members, Checks, ""));

        Assert.AreEqual(Proven, run.Verdict(SumId), "The same recursive code hashed to another value.\n" + run.Stdout);
        Assert.AreEqual(0, run.ExitCode);
    });
}
