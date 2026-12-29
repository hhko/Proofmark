using Proofmark.Cli.Tests;
using Proofmark.Tests;
using static Proofmark.Cli.Tests.Harness;
using static Proofmark.Verdict.Tests.Bench;

namespace Proofmark.Verdict.Tests;

/// <summary>
/// stub 실행의 실패는 단언으로 반증된 것만 거부로 센다(#226, `ADR draft-evidence-by-rejection`). 구현이 없어서 던진 예외(NotImplementedException)는 세지 않는다.
/// 엔진은 테스트 프레임워크와 무관하므로 네 프레임워크(MSTest, xUnit, NUnit, TUnit)의 단언 예외를 모두 알아봐야 한다.
/// 초안 밖 가정(#52):
/// <list type="bullet">
/// <item>단언 예외는 형식의 전체 이름으로 알아본다. 던진 예외의 형식이나 그 기반 형식이 MSTest의 AssertFailedException, NUnit의
/// AssertionException이나 MultipleAssertException, TUnit의 BaseAssertionException이거나, xUnit의 표식 인터페이스
/// Xunit.Sdk.IAssertionException을 구현하면 단언이다. 이름만 같고 네임스페이스가 다른 형식은 단언이 아니다.</item>
/// <item>건너뜀, 판정 보류, 성공을 알리는 프레임워크 예외(Inconclusive, Ignore, Success, Skip)는 단언이 아니다.</item>
/// <item>단언 예외라도 그 사례를 도는 동안 NotImplementedException(파생 형식 포함)이 던져졌으면 거부가 아니다. 안쪽 예외 사슬과
/// AggregateException에 들어 있을 때만이 아니라, 단언이 잡아 메시지로만 남긴 경우(MSTest 4.5의 Assert.ThrowsExactly는 안쪽 예외를
/// 두지 않는다)도 그렇다.</item>
/// <item>단언이 아닌 예외(사용자가 일부러 던진 InvalidOperationException 포함)는 거부가 아니다.</item>
/// </list>
/// 실제 xUnit, NUnit, TUnit 어셈블리 대신 같은 전체 이름의 형식을 샘플에 두어(Frameworks.cs) 네 프레임워크를 한 빌드에서 잰다.
/// 형식 이름은 xunit.v3.assert 3.2, NUnit 4.0, TUnit.Assertions 1.90의 어셈블리에서 확인했다. xunit.v3.assert 4.0.2의 Assert.Skip이 던지는
/// SkipException은 XunitException을 상속하므로 단언 표식을 지닌다. 표식만 보면 건너뜀이 거부가 된다.
/// 사례의 문장은 Product.Add가 틀릴 때만 돈다. 그래서 구현에서는 모두 통과하고, Add가 0인 stub의 실행에서만 실패한다.
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class RefutationTests
{
    /// <summary>네 프레임워크의 단언, 건너뜀, 판정 보류 예외와, 이름만 같은 사용자 형식. 실제 어셈블리의 전체 이름과 상속을 따른다.</summary>
    const string Frameworks = """
        namespace Microsoft.VisualStudio.TestTools.UnitTesting.Custom
        {
            public class FluentFailure : Microsoft.VisualStudio.TestTools.UnitTesting.AssertFailedException
            {
                public FluentFailure() : base("fluent") { }
            }
        }

        namespace Xunit.Sdk
        {
            public interface IAssertionException { }
            public class XunitException : System.Exception, IAssertionException
            {
                public XunitException(string message, System.Exception? inner = null) : base(message, inner) { }
            }
            public class EqualException : XunitException
            {
                public EqualException() : base("Assert.Equal() Failure") { }
            }
            public class ThrowsException : XunitException
            {
                public ThrowsException(System.Exception actual) : base("Assert.Throws() Failure: Exception type was not an exact match", actual) { }
            }
            public class SkipException : XunitException
            {
                SkipException(string message) : base(message) { }
                public static SkipException ForSkip(string reason) => new("$XunitDynamicSkip$" + reason);
            }
        }

        namespace Xunit
        {
            public static class Assert
            {
                public static void Skip(string reason) => throw Xunit.Sdk.SkipException.ForSkip(reason);
            }
        }

        namespace NUnit.Framework
        {
            public abstract class ResultStateException : System.Exception
            {
                protected ResultStateException(string message, System.Exception? inner = null) : base(message, inner) { }
            }
            public class AssertionException : ResultStateException
            {
                public AssertionException(string message, System.Exception? inner = null) : base(message, inner) { }
            }
            public class MultipleAssertException : ResultStateException
            {
                public MultipleAssertException() : base("Multiple failures or warnings in test") { }
            }
            public class IgnoreException : ResultStateException
            {
                public IgnoreException() : base("ignored") { }
            }
            public class InconclusiveException : ResultStateException
            {
                public InconclusiveException() : base("inconclusive") { }
            }
            public class SuccessException : ResultStateException
            {
                public SuccessException() : base("passed") { }
            }
        }

        namespace TUnit.Assertions.Exceptions
        {
            public class BaseAssertionException : System.Exception
            {
                public BaseAssertionException(string message) : base(message) { }
            }
            public class AssertionException : BaseAssertionException
            {
                public AssertionException() : base("Expected to be equal") { }
            }
            public class MixedAndOrAssertionsException : BaseAssertionException
            {
                public MixedAndOrAssertionsException() : base("mixed") { }
            }
        }

        namespace TUnit.Core.Exceptions
        {
            public class SkipTestException : System.Exception
            {
                public SkipTestException() : base("skipped") { }
            }
            public class InconclusiveTestException : System.Exception
            {
                public InconclusiveTestException() : base("inconclusive") { }
            }
        }

        namespace MyCompany.Testing
        {
            public class AssertionException : System.Exception
            {
                public AssertionException() : base("same short name as NUnit and TUnit") { }
            }
            public class AssertFailedException : System.Exception
            {
                public AssertFailedException() : base("same short name as MSTest") { }
            }
            public interface IAssertionException { }
            public class LookalikeFailure : System.Exception, IAssertionException
            {
                public LookalikeFailure() : base("implements an interface named like xUnit's") { }
            }
            public class MarkedFailure : System.Exception, Xunit.Sdk.IAssertionException
            {
                public MarkedFailure() : base("a third-party assertion library marks its failures for xUnit") { }
            }
            public class TodoException : System.NotImplementedException
            {
            }
        }
        """;

    /// <summary>(이름, stub 실행에서 사례마다 실행할 문장, 거부인가). 문장은 늘 실패한다.</summary>
    static readonly (string Name, string Statement, bool Rejects)[] Cases =
    [
        ("MSTest Assert.AreEqual", "Assert.AreEqual(1, 2);", true),
        ("MSTest Assert.ThrowsExactly, nothing thrown", "Assert.ThrowsExactly<ArgumentException>(() => Product.Validate(-1));", true),
        ("MSTest assertion subclass", "throw new Microsoft.VisualStudio.TestTools.UnitTesting.Custom.FluentFailure();", true),
        ("xUnit EqualException", "throw new Xunit.Sdk.EqualException();", true),
        ("xUnit marker on a third-party failure", "throw new MyCompany.Testing.MarkedFailure();", true),
        ("NUnit AssertionException", """throw new NUnit.Framework.AssertionException("Expected: 3 But was: 0");""", true),
        ("NUnit MultipleAssertException", "throw new NUnit.Framework.MultipleAssertException();", true),
        ("TUnit AssertionException", "throw new TUnit.Assertions.Exceptions.AssertionException();", true),
        ("TUnit MixedAndOrAssertionsException", "throw new TUnit.Assertions.Exceptions.MixedAndOrAssertionsException();", true),

        ("NotImplementedException", "Product.Missing();", false),
        ("NotImplementedException subclass", "throw new MyCompany.Testing.TodoException();", false),
        ("NullReferenceException", "_ = Product.Name().Length;", false),
        ("InvalidOperationException thrown on purpose", """throw new InvalidOperationException("total is wrong");""", false),
        ("OperationCanceledException from the body", "throw new OperationCanceledException();", false),
        ("AggregateException of NotImplementedException", "throw new AggregateException(new NotImplementedException());", false),
        ("MSTest assertion wrapping NotImplementedException",
            """throw new Microsoft.VisualStudio.TestTools.UnitTesting.AssertFailedException("wrapped", new NotImplementedException());""", false),
        ("MSTest assertion wrapping an aggregate with NotImplementedException",
            """throw new Microsoft.VisualStudio.TestTools.UnitTesting.AssertFailedException("wrapped", new AggregateException(new InvalidOperationException(), new MyCompany.Testing.TodoException()));""", false),
        ("MSTest Assert.ThrowsExactly that caught NotImplementedException", "Assert.ThrowsExactly<ArgumentException>(() => Product.Missing());", false),
        ("xUnit Assert.Throws that caught NotImplementedException", "throw new Xunit.Sdk.ThrowsException(new NotImplementedException());", false),
        ("NUnit assertion wrapping NotImplementedException", """throw new NUnit.Framework.AssertionException("wrapped", new NotImplementedException());""", false),
        ("MSTest Assert.Inconclusive", "Assert.Inconclusive();", false),
        ("NUnit IgnoreException", "throw new NUnit.Framework.IgnoreException();", false),
        ("NUnit InconclusiveException", "throw new NUnit.Framework.InconclusiveException();", false),
        ("NUnit SuccessException", "throw new NUnit.Framework.SuccessException();", false),
        ("TUnit SkipTestException", "throw new TUnit.Core.Exceptions.SkipTestException();", false),
        ("xUnit Assert.Skip", """Xunit.Assert.Skip("needs a database");""", false),
        ("TUnit InconclusiveTestException", "throw new TUnit.Core.Exceptions.InconclusiveTestException();", false),
        ("AssertionException in another namespace", "throw new MyCompany.Testing.AssertionException();", false),
        ("AssertFailedException in another namespace", "throw new MyCompany.Testing.AssertFailedException();", false),
        ("interface named like xUnit's in another namespace", "throw new MyCompany.Testing.LookalikeFailure();", false),
    ];

    const string Product = """
        public static void Validate(int amount) { }
            public static void Missing() => throw new NotImplementedException();
            public static string Name() => null!;
        """;

    const string ProductImpl = Product + "\n    " + Impl;

    const string ProductStub = Product + "\n    " + Stub;

    static string IdOf(int index) => $"Sample.Verdict.Refutation.R{index:D2}";

    /// <summary>
    /// 모든 사례를 한 빌드에 두고 구현을 돌린 뒤 stub 실행 하나를 돌리고, 리포트가 stub을 거부했다고 세는 property를 본다. 병렬로 돌려도 같다. 한
    /// property가 던진 NotImplementedException이 동시에 도는 다른 property의 단언을 거부에서 빼면 안 되고, 그 반대도 안 된다.
    /// </summary>
    [TestMethod]
    [DataRow(1, DisplayName = "one at a time")]
    [DataRow(8, DisplayName = "eight at a time")]
    public void Only_stub_failures_refuted_by_an_assertion_reject_the_stub(int parallelism) => WithRepository((results, project) =>
    {
        var members = string.Concat(Cases.Select((c, i) => Member(i, IdOf(i), $"d =>\n        {{\n            d.Draw(Gen.Int(0, 9));\n            if (Product.Add(1, 1) != 2)\n            {{\n                {c.Statement}\n            }}\n        }}")));
        using var build = Compile(ProductImpl, [(Sample.DefaultPath, Props(members)), ("/repo/tests/Frameworks.cs", Frameworks)], [.. Cases.Select((_, i) => IdOf(i))]);
        Pass(build, results);

        var outcomes = RunStubs(build, results, [("default", ProductStub)], parallelism: parallelism)["default"];
        var notFailed = Cases.Select((c, i) => (c.Name, Outcome: outcomes[IdOf(i)])).Where(x => x.Outcome is not PropertyFailedException).ToList();
        Assert.IsEmpty(notFailed, "Precondition: every case fails on the stub. " + string.Join("; ", notFailed.Select(x => $"{x.Name}: {x.Outcome?.ToString() ?? "passed"}")));

        var run = Report(results.FullName, project.FullName);

        List<string> wrong =
        [
            .. Cases.Select((c, i) => (c, Stubs: run.StubsOf(IdOf(i))))
                .Where(x => x.Stubs != (x.c.Rejects ? 1 : 0, 1))
                .Select(x => x.c.Rejects ? $"not counted as a rejection: {x.c.Name} {x.Stubs}" : $"counted as a rejection: {x.c.Name} {x.Stubs}"),
        ];
        Assert.IsEmpty(wrong, string.Join("\n", wrong));
        Assert.AreEqual(Cases.Any(c => !c.Rejects) ? 2 : 0, run.ExitCode, run.Stderr);
    });

    /// <summary>
    /// 튜토리얼이 경고하는 길을 끝까지: NotImplementedException을 던지는 stub의 실행이 실패해도 거부가 아니므로, 구현의 통과는 증명 아님이다.
    /// </summary>
    [TestMethod]
    public void Stub_that_throws_NotImplementedException_is_not_rejected_so_the_pass_is_not_proven() => WithRepository((results, project) =>
    {
        using var green = Of(Impl, (SumId, SumBody));
        Pass(green, results);

        var failure = RunStubs(green, results, [("default", Bench.Missing)])["default"][SumId] as PropertyFailedException;
        var run = Report(results.FullName, project.FullName);

        Assert.IsInstanceOfType<NotImplementedException>(failure?.InnerException, "Precondition: the stub threw NotImplementedException.");
        Assert.AreEqual(NotProven, run.Verdict(SumId), run.Stdout);
        Assert.AreEqual((0, 1), run.StubsOf(SumId), run.Stdout);
        Assert.AreEqual(2, run.ExitCode);
    });

    /// <summary>
    /// 사례의 실행 문맥 밖에서 돈 제품 코드가 던진 NotImplementedException. 테스트 서버(ASP.NET의 TestServer는 기본으로 실행 문맥을
    /// 넘기지 않는다)나 property 앞에서 띄운 호스트의 작업 스레드가 stub의 예외를 삼키고 기본값(오류 응답)을 돌려주면, 단언이 반증한 것처럼
    /// 보여도 구현이 없어서 생긴 실패다. 거부로 세면 구현의 통과가 증명됨을 받는다.
    /// </summary>
    [TestMethod]
    [DataRow("server pipeline without the caller's execution context", """
        public static void Start() { }
            public static int Add(int a, int b)
            {
                var answer = 0;
                System.Threading.Thread handler;
                using (System.Threading.ExecutionContext.SuppressFlow())
                {
                    handler = new System.Threading.Thread(() =>
                    {
                        try { answer = Handle(a, b); }
                        catch (Exception) { }
                    });
                    handler.Start();
                }
                handler.Join();
                return answer;
            }
            static int Handle(int a, int b) => throw new NotImplementedException();
        """)]
    [DataRow("host worker started before the property", """
        static System.Collections.Concurrent.BlockingCollection<(int A, int B, TaskCompletionSource<int> Done)>? jobs;
            public static void Start()
            {
                if (jobs is not null) return;
                var queue = jobs = new();
                new System.Threading.Thread(() =>
                {
                    foreach (var job in queue.GetConsumingEnumerable())
                    {
                        try { job.Done.SetResult(Handle(job.A, job.B)); }
                        catch (Exception error) { job.Done.SetException(error); }
                    }
                }) { IsBackground = true }.Start();
            }
            public static int Add(int a, int b)
            {
                var done = new TaskCompletionSource<int>();
                jobs!.Add((a, b, done));
                try { return done.Task.Result; }
                catch (AggregateException) { return 0; }
            }
            static int Handle(int a, int b) => throw new NotImplementedException();
        """)]
    public void NotImplementedException_outside_the_case_execution_context_is_not_a_rejection(string where, string stub) => WithRepository((results, project) =>
    {
        var members = $$"""
                [Proposition(Id = "{{SumId}}")]
                public static void P0()
                {
                    Product.Start();
                    Prop.Check({{SumBody}});
                }

            """;
        using var green = Compile("public static void Start() { }\n    " + Impl, members, SumId);
        Pass(green, results);

        var failure = RunStubs(green, results, [("default", stub)])["default"][SumId] as PropertyFailedException;
        var run = Report(results.FullName, project.FullName);

        Assert.IsInstanceOfType<AssertFailedException>(failure?.InnerException, $"Precondition ({where}): the assertion saw the default answer of the stub.");
        Assert.AreEqual(NotProven, run.Verdict(SumId), $"{where}: a failure caused by NotImplementedException rejected the stub.\n{run.Stdout}");
        Assert.AreEqual((0, 1), run.StubsOf(SumId), where);
        Assert.AreEqual(2, run.ExitCode, where);
    });
}
