namespace Proofmark.Tests;

/// <summary>
/// 틀린 코드는 "어떤 제품 메서드가 틀렸는가"의 모음이다. 엔진은 이것을 앱마다, 사례마다 견주므로 같은 모음은 늘 같은 개체여야 한다. 처음 쓰는 모음은 property의 본문이 곧장 부르는 메서드들이고, 가진 것을 놓는
/// 메서드(파일을 닫기, 서버를 멈추기)는 어느 모음에도 저절로 들지 않는다.
/// 계획(<see cref="StubPlan"/>)은 프로세스가 시작할 때 한 번 읽으므로 자식 프로세스에서 본다. 프로그램은 모음마다 계획의 메서드 가운데 든 것을 말한다.
/// </summary>
[TestClass]
public sealed class WrongCodeTests
{
    /// <summary>제품 둘의 메서드 아홉. 물건을 돌려주는 것은 Shop 2, 놓는 것은 Shop 5와 Mail 3이다. 하나로 정할 수 없는 property(ID가 없다)가 부르는 것도 처음 모음에 든다.</summary>
    static readonly StubPlan Plan = new(false, null, [], new Dictionary<string, PlannedProduct> { ["Shop"] = new(6, [2], [5]), ["Mail"] = new(3, [], [3]) },
    [
        Property("Cart.Total", ("Shop", [1, 2, 5])),
        Property("Cart.Sends", ("Shop", [1]), ("Mail", [1, 3])),
        Property(null, ("Mail", [2])),
    ]);

    const string Program = """
        namespace Proofmark.Tests;

        using System.Collections.Generic;
        using System.Linq;
        using System.Threading.Tasks;

        static class Program
        {
            static readonly (string, int)[] Every = [.. StubPlan.Current!.Products.SelectMany(static p => Enumerable.Range(1, p.Value.Methods).Select(row => (p.Key, row)))];

            static void Main()
            {
                (string, int) one = ("Shop", 1), made = ("Shop", 2), other = ("Shop", 3), close = ("Shop", 5), sent = ("Mail", 1), stop = ("Mail", 3);

                Tell("first", WrongCode.First);
                Tell("all", WrongCode.All);
                Tell("only", WrongCode.Only(other));
                Tell("only one that lets go", WrongCode.Only(close));
                Tell("first with another", WrongCode.First.With([other]));
                Tell("first with one that lets go", WrongCode.First.With([close]));
                Tell("all with one that lets go", WrongCode.All.With([stop]));
                Tell("whole of first", WrongCode.First.Whole);
                Tell("whole of first with one that lets go", WrongCode.First.With([close]).Whole);
                Tell("first without objects", WrongCode.First.Without(WrongCode.IsObject));
                Tell("first without everything", WrongCode.First.Without(static _ => true));
                Tell("all without objects", WrongCode.All.Without(WrongCode.IsObject));
                Tell("everything added, without one", WrongCode.First.With(Every).Without(at => at == one));

                Same("only twice", WrongCode.Only(one), WrongCode.Only(one));
                Same("in another order", WrongCode.Only(one).With([sent, other]), WrongCode.Only(other).With([one]).With([sent, one]));
                Same("nothing added", WrongCode.First, WrongCode.First.With([]));
                Same("nothing taken away", WrongCode.First, WrongCode.First.Without(static _ => false));
                Same("added and taken away", WrongCode.First, WrongCode.First.With([other]).Without(at => at == other));
                Same("everything added", WrongCode.All, WrongCode.First.With(Every.Where(static at => !WrongCode.IsEnd(at))));
                Same("added to all", WrongCode.All, WrongCode.All.With([one, sent]));
                Same("whole", WrongCode.First.With([close]).Whole, WrongCode.All.With([close]));
                Same("one method and another", WrongCode.Only(one), WrongCode.Only(other));
                Same("the same row of two products", WrongCode.Only(one), WrongCode.Only(sent));
                Same("all and one that lets go", WrongCode.All, WrongCode.All.With([close]));

                // 앱의 스레드 여럿이 함께 만들어도 하나다.
                var made3 = new WrongCode[64];
                Parallel.For(0, made3.Length, at => made3[at] = WrongCode.Only(made).With([stop, ("Mail", 2)]));
                Told.Say("at the same time", made3.Distinct(ReferenceEqualityComparer.Instance).Count());

                Told.Say("is all", string.Join(' ', ((WrongCode[])[WrongCode.All, WrongCode.All.With([close]), WrongCode.First, WrongCode.Only(one)]).Select(static code => code.IsAll)));
                Told.Say("lets go", string.Join(' ', Every.Where(WrongCode.IsEnd)));
                Told.Say("objects", string.Join(' ', Every.Where(WrongCode.IsObject)));
                Told.Say("called by one", string.Join(' ', WrongCode.CalledBy("Cart.Sends").Order()));
                Told.Say("called by nobody", WrongCode.CalledBy("Cart.Unknown").Count());
            }

            static void Tell(string name, WrongCode code) => Told.Say(name, string.Join(' ', Every.Where(at => code.Has(at.Item1, at.Item2)).Select(static at => $"{at.Item1} {at.Item2},")).TrimEnd(','));

            static void Same(string name, WrongCode one, WrongCode other) => Told.Say("same: " + name, ReferenceEquals(one, other));
        }
        """;

    static readonly Lazy<ChildProgram> Run = new(static () =>
    {
        ChildProgram child = new("Proofmark.Tests", ("Proofmark.Tests", ChildProgram.Compile("Proofmark.Tests", Program)));
        return child.Run(child.Planned(Plan));
    });

    static PlannedProperty Property(string? id, params (string Product, int[] Rows)[] calls) =>
        new(id, "Shop.Tests", 0x06000001, PropertyReach.None, calls.ToDictionary(static c => c.Product, static c => (IReadOnlyList<int>)c.Rows), []);

    [ClassCleanup]
    public static void Delete() => ChildProgram.DeleteAll([Run]);

    [TestMethod]
    [DataRow("first", "Shop 1, Shop 2, Mail 1, Mail 2", DisplayName = "The first code holds what the bodies call, but nothing that lets go")]
    [DataRow("all", "Shop 1, Shop 2, Shop 3, Shop 4, Shop 6, Mail 1, Mail 2", DisplayName = "All holds nothing that lets go")]
    [DataRow("only", "Shop 3", DisplayName = "One method")]
    [DataRow("only one that lets go", "Shop 5", DisplayName = "One method that lets go")]
    [DataRow("first with another", "Shop 1, Shop 2, Shop 3, Mail 1, Mail 2", DisplayName = "Adding a method")]
    [DataRow("first with one that lets go", "Shop 1, Shop 2, Shop 5, Mail 1, Mail 2", DisplayName = "Adding a method that lets go")]
    [DataRow("all with one that lets go", "Shop 1, Shop 2, Shop 3, Shop 4, Shop 6, Mail 1, Mail 2, Mail 3", DisplayName = "Adding a method that lets go to all")]
    [DataRow("whole of first", "Shop 1, Shop 2, Shop 3, Shop 4, Shop 6, Mail 1, Mail 2", DisplayName = "The whole of a code without a method that lets go is all")]
    [DataRow("whole of first with one that lets go", "Shop 1, Shop 2, Shop 3, Shop 4, Shop 5, Shop 6, Mail 1, Mail 2", DisplayName = "The whole keeps the methods that let go")]
    [DataRow("first without objects", "Shop 1, Mail 1, Mail 2", DisplayName = "Taking methods away")]
    [DataRow("first without everything", "", DisplayName = "Taking every method away")]
    public void Code_holds_the_methods_it_says(string name, string methods) => Assert.AreEqual(methods, Run.Value[name]);

    /// <summary>모든 메서드가 든 모음에서도 빼면 빠진다. property들이 제품의 메서드를 모두 곧장 부르는 작은 제품에서는 처음 모음이 곧 모두다.</summary>
    [TestMethod]
    [DataRow("all without objects", "Shop 1, Shop 3, Shop 4, Shop 6, Mail 1, Mail 2")]
    [DataRow("everything added, without one", "Shop 2, Shop 3, Shop 4, Shop 5, Shop 6, Mail 1, Mail 2, Mail 3")]
    public void Method_taken_away_from_all_is_whole_again(string name, string methods) => Assert.AreEqual(methods, Run.Value[name]);

    [TestMethod]
    [DataRow("only twice", true)]
    [DataRow("in another order", true)]
    [DataRow("nothing added", true)]
    [DataRow("nothing taken away", true)]
    [DataRow("added and taken away", true)]
    [DataRow("everything added", true)]
    [DataRow("added to all", true)]
    [DataRow("whole", true)]
    [DataRow("one method and another", false)]
    [DataRow("the same row of two products", false)]
    [DataRow("all and one that lets go", false)]
    public void Same_methods_are_the_same_object(string name, bool same) => Assert.AreEqual(same.ToString(), Run.Value["same: " + name]);

    [TestMethod]
    public void Code_made_by_many_threads_is_one_object() => Assert.AreEqual("1", Run.Value["at the same time"]);

    [TestMethod]
    public void Code_knows_what_the_plan_says_about_a_method()
    {
        Assert.AreEqual("True True False False", Run.Value["is all"]);
        Assert.AreEqual("(Shop, 5) (Mail, 3)", Run.Value["lets go"]);
        Assert.AreEqual("(Shop, 2)", Run.Value["objects"]);
        Assert.AreEqual("(Mail, 1) (Mail, 3) (Shop, 1)", Run.Value["called by one"]);
        Assert.AreEqual("0", Run.Value["called by nobody"]);
    }
}
