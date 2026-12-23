using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Proofmark.Tests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #226의 성능 조건 "틀린 코드를 돌리는 실행은 첫 반례에서 멈추고 축소하지 않는다"를 시간이 아니라 본문을 부른 횟수로 본다.
/// stub 실행(PROOFMARK_STUB이 있음)에서 본문은 <see cref="FirstFailure"/>번째 부름에서 처음 실패한다. 엔진은 그 뒤 후보를 돌려 줄이지 않고, 사례 수(100, 500)와
/// 상관없이 같은 횟수에서 끝나야 한다. 구현에서 통과하는 실행은 정한 사례 수를 모두 돈다. 일찍 멈춰도 그 실패는 거부로 센다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>첫 반례를 찾은 뒤 같은 값으로 한 번 더 돌리는 반복(Q484)은 남는다. 거부는 다시 실패한 단언만 세기 때문이다(<see cref="RejectionTests"/>의 "한 번 실패하고
/// 한 번 통과한 stub"). 그래서 상한은 첫 반례까지의 횟수에 반복 한 번(<see cref="Replay"/>)을 더한 것이다. 반복도 없애기로 하면 <see cref="Replay"/>를 0으로 바꾼다.</item>
/// <item>멈추는 조건은 PROOFMARK_STUB이 비어 있지 않은 것이다(<see cref="ResultFormat.StubVariable"/>). 그 변수가 없는 실행은 지금처럼 줄인다.</item>
/// <item>성능의 나머지 조건(호스트 시작, stub 만들기, 사례 실행 시간을 나눠 잼, 100과 500의 전체 시간 비교, 느린 property의 비교)은 구현 뒤에 잰다. 문턱값은
/// 두지 않는다. 재는 데 쓸 관찰 지점: proofmark test가 표준 오류나 결과 폴더에 단계별 경과 시간(테스트 호스트 시작, stub 만들기, 구현 실행, stub 실행)을 남긴다.</item>
/// </list>
/// 횟수는 프로세스 전체의 AppContext 값으로 센다. stub 실행은 새 로드 문맥에서 돌아 그 안의 정적 필드를 밖에서 읽을 수 없기 때문이다. 그래서 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class StubRunCostTests
{
    /// <summary>stub 위에서 본문이 처음 실패하는 부름의 순번. 그 앞의 부름은 단언을 건너뛰어 통과한다.</summary>
    const int FirstFailure = 7;

    /// <summary>첫 반례 뒤 같은 값으로 한 번 더 돌리는 반복(Q484).</summary>
    const int Replay = 1;

    const string Calls = "Proofmark.Cli.Tests.StubRunCost.Calls";

    static readonly int[] Examples = [100, 500];

    static string IdOf(int examples, bool async) => $"Sample.StubRunCost.{(async ? "Async" : "Sync")}{examples}";

    /// <summary>a와 b를 뽑고 부른 횟수를 센다. <see cref="FirstFailure"/>번째 부름부터 단언한다. 구현은 늘 통과하고 0을 돌려주는 stub은 그때부터 실패한다.</summary>
    static string Body(bool async)
    {
        var statements = $$"""
                    var a = d.Draw(Gen.Int(1, 1000));
                    var b = d.Draw(Gen.Int(1, 1000));
                    var call = (int)(AppContext.GetData("{{Calls}}") ?? 0) + 1;
                    AppContext.SetData("{{Calls}}", call);
                    if (call >= {{FirstFailure}}) Assert.AreEqual(a + b, Product.Add(a, b));
            """;
        return async
            ? "async (d, token) =>\n        {\n" + statements + "\n            await Task.Yield();\n        }"
            : "d =>\n        {\n" + statements + "\n        }";
    }

    static (string Path, string Source)[] ProductFiles(string members) =>
        [("/repo/src/Product.cs", "namespace Built;\n\npublic static class Product\n{\n    " + members + "\n}\n")];

    const string Impl = "public static int Add(int a, int b) => a + b;";
    const string Zero = "public static int Add(int a, int b) => 0;";

    /// <summary>사례 수(100, 500)와 동기, async마다 property 하나.</summary>
    static Build Compile()
    {
        var source = new StringBuilder("using Microsoft.VisualStudio.TestTools.UnitTesting;\n\nnamespace Built;\n\npublic static class Props\n{\n");
        var i = 0;
        List<string> ids = [];
        foreach (var async in (bool[])[false, true])
        {
            foreach (var examples in Examples)
            {
                var id = IdOf(examples, async);
                ids.Add(id);
                source.Append("    [Proposition(Id = ").Append(SymbolDisplay.FormatLiteral(id, quote: true)).AppendLine(")]");
                source.AppendLine(async
                    ? $"    public static async Task P{i}() => await Prop.CheckAsync({Body(async)}, new PropertyOptions {{ Examples = {examples} }});"
                    : $"    public static void P{i}() => Prop.Check({Body(async)}, new PropertyOptions {{ Examples = {examples} }});");
                i++;
            }
        }

        source.AppendLine("}");
        return Build.FromSource([(Sample.DefaultPath, source.ToString())], ids, "StubRunCost.Tests", product: ProductFiles(Impl));
    }

    /// <summary>property 하나를 돌리고 본문을 부른 횟수와 결과를 돌려준다.</summary>
    static (int Calls, Exception? Outcome) Counted(Func<IEnumerable<string>, Dictionary<string, Exception?>> run, string id)
    {
        AppContext.SetData(Calls, 0);
        var outcome = run([id])[id];
        return ((int)(AppContext.GetData(Calls) ?? 0), outcome);
    }

    /// <summary>
    /// stub 실행은 첫 반례에서 멈추고 줄이지 않는다: 본문을 부른 횟수가 첫 반례까지의 횟수(와 반복 한 번)를 넘지 않고, 사례 수가 100이든 500이든 같다.
    /// 구현의 통과는 정한 사례 수를 모두 돈다. 같은 stub을 PROOFMARK_STUB 없이 돌리면 지금처럼 줄인다(이 테스트가 줄임을 알아볼 수 있다는 전제).
    /// 일찍 멈춘 실패도 거부로 세어 증명됨이다.
    /// </summary>
    [TestMethod]
    [DataRow(false, DisplayName = "Check")]
    [DataRow(true, DisplayName = "CheckAsync")]
    public void Stub_run_stops_at_the_first_counterexample_whatever_the_number_of_cases(bool async)
    {
        var results = NewDirectory();
        try
        {
            using var impl = Compile();
            var zero = Build.Product(ProductFiles(Zero));
            Dictionary<int, int> stubCalls = [];
            foreach (var examples in Examples)
            {
                var id = IdOf(examples, async);

                var (passing, passed) = Counted(which => impl.RunInto(results.FullName, which), id);
                Assert.IsNull(passed, $"Precondition: {id} passes on the implementation.");
                Assert.AreEqual(examples, passing, $"{id}: the implementation runs every one of its {examples} cases.");

                // PROOFMARK_STUB을 비운 채 같은 테스트 빌드에 stub 제품을 실어 돌린다. 결과 폴더를 따로 두어 판정에 들지 않게 한다.
                var elsewhere = NewDirectory();
                var (shrinking, plain) = Counted(which => impl.RunStubInto(elsewhere.FullName, "", zero, which), id);
                Delete(elsewhere);
                Assert.IsInstanceOfType<PropertyFailedException>(plain, $"Precondition: {id} fails on the stub product.");
                Assert.IsGreaterThan(FirstFailure + Replay, shrinking,
                    $"Precondition: without {StubVariable} the failure is shrunk, so the count can tell shrinking apart ({id}).");

                var (calls, outcome) = Counted(which => impl.RunStubInto(results.FullName, EngineStubs.Default, zero, which), id);
                Assert.IsInstanceOfType<PropertyFailedException>(outcome, $"Precondition: {id} fails in the stub run.");
                Assert.IsTrue(calls is >= FirstFailure and <= FirstFailure + Replay,
                    $"{id}: the stub run called the body {calls} times; the first counterexample was call {FirstFailure}, and at most {Replay} replay may follow. More calls mean it went on or shrank.");
                stubCalls[examples] = calls;
            }

            Assert.AreEqual(stubCalls[100], stubCalls[500], "The stub run costs the same with 100 and with 500 cases.");

            DeclareStubs(results.FullName, impl, EngineStubs.Default);
            var run = Report(results.FullName);
            foreach (var examples in Examples)
            {
                var id = IdOf(examples, async);
                Assert.AreEqual(Proven, run.Verdict(id), $"A stub run that stops at its first counterexample still rejects the stub ({id}).\n{run.Stdout}\n{run.Stderr}");
                Assert.AreEqual((1, 1), RejectionTests.Counts(run, id), id);
            }
        }
        finally
        {
            Delete(results);
        }
    }
}
