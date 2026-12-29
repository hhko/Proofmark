using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 다른 어셈블리의 멤버가 구조체의 것인지, 공개인지를 정의에서 읽는다(<see cref="Definitions"/>). 사용자의 어셈블리에는 이름과 서명만 있고, 틀리게 읽으면 그 멤버를 감싼 코드를 런타임이 거부한다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item><c>System.Enum</c>은 열거형들의 부모인 클래스다. 구조체처럼 <c>System.ValueType</c>을 상속하지만 참조 형식이라 구조체로 답하지 않는다.</item>
/// <item>정의를 찾지 못한 멤버(폴더에 없는 어셈블리)는 모른다고(null) 답한다.</item>
/// </list>
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class DefinitionsTests
{
    /// <summary>사용자의 코드가 참조하는 라이브러리.</summary>
    static readonly Lazy<byte[]> Library = new(() => StubbedProduct.Compile("Shop.Library", LibrarySource));

    const string LibrarySource = """
        namespace Shop;

        public struct Money
        {
            public int Cents;
            public Money(int cents) => Cents = cents;
            public Money Twice() => new(Cents * 2);
        }

        public class Purse
        {
            public Purse() { }
            protected Purse(string owner) { }
            public int Count() => 1;
            protected int Hidden() => 2;
            protected internal int Shared() => 3;
            public int Mixed(int a) => a;
            protected int Mixed(string a) => a.Length;
            protected static int Fixed(Money a) => a.Cents;
        }
        """;

    /// <summary>라이브러리의 멤버를 하나씩 부르는 사용자의 어셈블리.</summary>
    static readonly Lazy<byte[]> User = new(() => StubbedProduct.Compile("App", """
        namespace App;

        using Shop;

        public sealed class Wallet() : Purse("me")
        {
            public int Members() => new Money(3).Twice().Cents + Count() + Hidden() + Shared() + Mixed(1) + Mixed("a") + Fixed(new(4));
        }
        """, references: Library.Value));

    /// <summary>멤버마다 정의: 구조체의 것인가, 공개인가.</summary>
    static readonly (string Member, bool IsStruct, bool IsPublic)[] Expected =
    [
        ("Money..ctor(Int32)", true, true),
        ("Money.Twice()", true, true),
        ("Purse..ctor(String)", false, false),
        ("Purse.Count()", false, true),
        ("Purse.Hidden()", false, false),
        ("Purse.Shared()", false, false),
        ("Purse.Mixed(Int32)", false, true),
        ("Purse.Mixed(String)", false, false),
        ("Purse.Fixed(Money)", false, false),
    ];

    /// <summary>어셈블리들을 담은 임시 폴더. 끝나면 지운다.</summary>
    sealed class Folder : IDisposable
    {
        readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("proofmark-definitions-");

        public Folder(params IEnumerable<(string Assembly, byte[] Image)> files)
        {
            foreach (var (assembly, image) in files) File.WriteAllBytes(Path.Combine(Name, assembly + ".dll"), image);
        }

        public string Name => folder.FullName;

        public void Dispose() => folder.Delete(recursive: true);
    }

    /// <summary>사용자의 어셈블리가 부르는 다른 어셈블리의 메서드마다 답. 이름은 런타임이 그 참조를 찾아 준 것이다: "형식.메서드(인자의 형식들)".</summary>
    static Dictionary<string, (bool IsStruct, bool IsPublic)?> Answers(Definitions definitions, byte[] user, params IEnumerable<byte[]> libraries)
    {
        using StubbedProduct loaded = new([user, .. libraries]);
        using PEReader pe = new(new MemoryStream(user));
        var (module, reader) = (loaded.Assembly("App").ManifestModule, pe.GetMetadataReader());
        Dictionary<string, (bool, bool)?> answers = [with(StringComparer.Ordinal)];
        foreach (var handle in reader.MemberReferences.Where(h => reader.GetMemberReference(h).GetKind() == MemberReferenceKind.Method))
        {
            var method = module.ResolveMethod(MetadataTokens.GetToken(handle))!;
            answers[$"{method.DeclaringType!.Name}.{method.Name}({string.Join(", ", method.GetParameters().Select(p => p.ParameterType.Name))})"] = definitions.Of(reader, reader.GetMemberReference(handle));
        }

        return answers;
    }

    static void AssertExpected(string folder)
    {
        var answers = Answers(new(folder), User.Value, Library.Value);
        foreach (var (member, isStruct, isPublic) in Expected) Assert.AreEqual((isStruct, isPublic), answers[member], member);
    }

    /// <summary>구조체의 멤버는 구조체의 것이고, 보호된 생성자와 메서드는 공개가 아니다. 이름이 같은 메서드는 서명으로 가른다.</summary>
    [TestMethod]
    public void Struct_and_protected_members_are_told_from_the_definition()
    {
        using Folder folder = new(("Shop.Library", Library.Value));

        AssertExpected(folder.Name);
    }

    /// <summary>
    /// 라이브러리의 새 판은 형식을 다른 어셈블리로 옮기고 옛 어셈블리에는 넘겨주는 표시(TypeForwardedTo)만 둔다. 옛 판으로 빌드한 사용자의 코드는 여전히 옛 어셈블리를 가리킨다. 두 번 옮긴 것도 따라간다.
    /// </summary>
    [TestMethod]
    [DataRow("Shop.Core")]
    [DataRow("Shop.Middle", "Shop.Core")]
    public void Forwarded_types_are_found_where_they_moved(params string[] moves)
    {
        List<(string, byte[])> files = [(moves[^1], StubbedProduct.Compile(moves[^1], LibrarySource))];
        foreach (var (from, to) in ((string[])["Shop.Library", .. moves]).Zip(moves)) files.Add((from, Forwarding(from, to)));
        using Folder folder = new(files);

        AssertExpected(folder.Name);

        // 컴파일러는 형식이 정의된 어셈블리를 가리키게 쓴다. 다음 어셈블리를 가리키도록, 그 이름으로 정의한 것을 참조하게 한다.
        static byte[] Forwarding(string from, string to) => StubbedProduct.Compile(from, """
            [assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(Shop.Money))]
            [assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(Shop.Purse))]
            """, references: StubbedProduct.Compile(to, LibrarySource));
    }

    /// <summary>폴더에 없는 어셈블리의 멤버는 모른다. 짐작하면 감싼 코드를 런타임이 거부한다.</summary>
    [TestMethod]
    public void Members_of_a_missing_assembly_are_unknown()
    {
        using Folder empty = new();

        var answers = Answers(new(empty.Name), User.Value, Library.Value);

        foreach (var (member, _, _) in Expected) Assert.IsNull(answers[member], member);
    }

    /// <summary>이 CLI가 도는 .NET의 형식들은 <see cref="Definitions.Shared"/>에서 읽는다.</summary>
    [TestMethod]
    [DataRow("DateTime.AddDays(Double)", true, true)]
    [DataRow("String.get_Length()", false, true)]
    [DataRow("TextWriter..ctor()", false, false)]
    [DataRow("Enum.HasFlag(Enum)", false, true)]
    public void Framework_members_are_told_from_the_shared_framework(string member, bool isStruct, bool isPublic) =>
        Assert.AreEqual((isStruct, isPublic), FrameworkAnswers.Value[member]);

    static readonly Lazy<Dictionary<string, (bool IsStruct, bool IsPublic)?>> FrameworkAnswers = new(() => Answers(new(Definitions.Shared), StubbedProduct.Compile("App", """
        namespace App;

        public sealed class Calls : System.IO.TextWriter
        {
            public override System.Text.Encoding Encoding => null!;
            public static DateTime Next(DateTime day) => day.AddDays(1);
            public static int Size(string text) => text.Length;
            public static bool Has(DayOfWeek all, DayOfWeek one) => all.HasFlag(one);
        }
        """)));
}
