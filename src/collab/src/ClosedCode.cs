using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text;

namespace Proofmark.Cli;

/// <summary>
/// 앱의 property마다 그 코드가 닿을 수 있는 것과, 본문이 곧장 부르는 제품 메서드(#275, #277). stub 호스트의 엔진은 이것을 보고 무엇을 비우고 어떻게 되풀이할지 정한다.
/// 닿을 수 있는 것은 본문의 토큰을 따라가며 넉넉하게 잡는다.
/// <list type="bullet">
/// <item>부르거나 대리자로 만든 메서드. 다른 어셈블리의 것은 이름이 같은 것을 모두.</item>
/// <item>코드가 가리킨 형식마다 정적 생성자, 인자 없는 생성자, 가상 메서드 전부(기반 형식과 인터페이스의 것도). 누가 언제 부르는지는 따지지 않는다.</item>
/// <item>리플렉션, 네이티브, 함수 포인터, 목록에 없는 .NET의 멤버(<see cref="Closed"/>)를 만나면 닫히지 않은 것이다.</item>
/// </list>
/// 읽지 못한 것은 계획에 넣지 않는다. 엔진은 계획에 없는 property를 가장 조심스럽게 다룬다.
/// </summary>
internal sealed partial class ClosedCode : IDisposable
{
    /// <summary>어셈블리 하나. Name은 확장자를 뺀 파일 이름이다.</summary>
    sealed class Code(string name, PEReader pe)
    {
        public string Name => name;

        public PEReader Pe => pe;

        public MetadataReader Reader { get; } = pe.GetMetadataReader();

        public Dictionary<string, TypeDefinitionHandle> Types { get; } = [with(StringComparer.Ordinal)];

        /// <summary>다른 어셈블리로 옮긴 형식마다 그 어셈블리.</summary>
        public Dictionary<string, string> Moved => field ??= MovedFrom(Reader);

        /// <summary>.NET의 멤버를 가리키는 토큰마다 허락한 것이면 null, 아니면 까닭.</summary>
        public Dictionary<int, string?> Members { get; } = [];

        /// <summary>실리는 파일과 따로 출력 폴더에 바로 놓인, 이름이 같고 내용이 다른 것(<see cref="AddBeside"/>).</summary>
        public Code? Beside { get; init; }

        /// <summary>테스트 프레임워크가 하는 일이 더 있는 클래스와 메서드마다, 그렇게 만드는 특성의 이름.</summary>
        public Dictionary<EntityHandle, string>? Fixtures { get; set; }

        static Dictionary<string, string> MovedFrom(MetadataReader reader)
        {
            Dictionary<string, string> found = [with(StringComparer.Ordinal)];
            foreach (var type in reader.ExportedTypes.Select(reader.GetExportedType).Where(static one => one.Implementation.Kind == HandleKind.AssemblyReference))
                found.TryAdd((type.Namespace.IsNil ? "" : reader.GetString(type.Namespace) + ".") + reader.GetString(type.Name), reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)type.Implementation).Name));
            return found;
        }
    }

    /// <param name="IsBlank">틀린 코드가 이 형식의 빈 물건을 만드는가(<see cref="WhenBlank"/>).</param>
    readonly record struct Node(Code Code, EntityHandle Handle, bool IsBlank = false);

    /// <summary>본문을 훑는 방식. 닿을 수 있는 것을 볼 때는 닫히지 않은 것을 만나면 멈추고, 테스트 쪽 코드만 볼 때는 끝까지 본다.</summary>
    enum Scan
    {
        Reachable,
        Own,
    }

    readonly List<string> folders;
    readonly HashSet<string> tools, products, own;
    readonly Dictionary<string, Code?> codes = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>다 본 것. 닫혔으면 null이고, 아니면 까닭이다.</summary>
    readonly Dictionary<Node, string?> known = [];

    /// <summary>본 것마다 곧장 가리키는 것과, 거기서 곧장 쓰는 것 가운데 시간이거나 실행마다 달라지거나(<see cref="Closed.Varies"/>) 함께 쓰는 것(<see cref="SharedFields"/>).</summary>
    readonly Dictionary<Node, (List<Node> Next, PropertyReach Kinds)> seen = [];

    readonly Dictionary<Node, (List<Node> Next, PropertyReach Times)> looked = [];
    readonly Dictionary<(Code, TypeReferenceHandle), Node?> resolved = [];
    readonly Dictionary<(Code, int, Scan), PropertyReach> kindsAt = [];
    readonly Dictionary<(Code, int), bool> sharedAt = [];

    /// <summary>클래스마다, 그것을 곧장 물려받은 클래스. 그 안의 테스트는 물려받은 것마다 한 번씩 돈다.</summary>
    readonly Dictionary<Node, List<Node>> heirs = [];

    ClosedCode(string folder, IEnumerable<string> tools, IEnumerable<string> projects, IEnumerable<string> products)
    {
        folders = [folder];
        this.tools = Names(tools);
        this.products = Names(products);
        own = Names(projects);

        static HashSet<string> Names(IEnumerable<string> files) => [with(StringComparer.OrdinalIgnoreCase), .. files.Select(f => Path.GetFileNameWithoutExtension(f))];
    }

    /// <summary>
    /// 앱 하나의 계획. <paramref name="tools"/>와 <paramref name="projects"/>와 <paramref name="products"/>는 출력 폴더의 파일이고, <paramref name="loaded"/>는 구현 실행이 다른 폴더에서 불러온 어셈블리의 파일이다.
    /// </summary>
    public static PlannedApp Of(
        string folder, IEnumerable<string> tools, IEnumerable<string> projects, IEnumerable<string> products, IReadOnlyCollection<string> loaded)
    {
        using var code = new ClosedCode(folder, tools, projects, products);
        List<PlannedProperty> properties = [];
        foreach (var test in code.Tests(loaded))
        {
            try
            {
                properties.AddRange([.. code.Properties(test)]);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException or ArgumentException or KeyNotFoundException or IndexOutOfRangeException or OverflowException)
            {
                // 이 어셈블리의 property는 계획에 없다.
            }
        }

        return new(properties);
    }

    public void Dispose()
    {
        foreach (var code in Codes) code.Pe.Dispose();
    }

    IEnumerable<Code> Codes => codes.Values.OfType<Code>().SelectMany(static code => code.Beside is { } beside ? [code, beside] : (Code[])[code]);

    /// <summary>property가 있는 어셈블리들: 앱, 앱이 참조한 테스트 라이브러리, 나중에 불러온 플러그인.</summary>
    List<Code> Tests(IReadOnlyCollection<string> loaded)
    {
        var placed = Directory.EnumerateFiles(folders[0], "*.dll", SearchOption.AllDirectories).ToLookup(static f => f.EndsWith(".resources.dll", StringComparison.OrdinalIgnoreCase));
        satellites = placed[true].ToLookup(static f => Path.GetFileName(f)[..^".resources.dll".Length], StringComparer.OrdinalIgnoreCase);
        List<string> files = [.. placed[false].Order(StringComparer.Ordinal), .. loaded];
        List<Code> tests = [];
        foreach (var file in Together.Where(files, HasProperties))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (tools.Contains(name) || products.Contains(name)) continue;
            // 그 폴더에만 있는 것을 참조할 수 있다. 앱의 폴더를 먼저 본다.
            if (Path.GetDirectoryName(file)! is var at && !folders.Contains(at, StringComparer.Ordinal)) folders.Add(at);
            own.Add(name);
            if (Load(name) is { } test && !tests.Contains(test)) tests.Add(test);
        }

        // 물려받기만 하는 어셈블리에는 property가 없다.
        foreach (var code in tests.Concat(own.Where(name => !products.Contains(name)).Select(Load).OfType<Code>()).Distinct().ToList())
            foreach (var type in code.Reader.TypeDefinitions)
                if (NodeOf(code, code.Reader.GetTypeDefinition(type).BaseType) is { } above) (heirs.TryGetValue(above, out var some) ? some : heirs[above] = []).Add(new(code, type));
        return tests;
    }

    static bool HasProperties(string file)
    {
        try
        {
            using var pe = new PEReader(File.OpenRead(file));
            if (!pe.HasMetadata) return false;
            var reader = pe.GetMetadataReader();
            return reader.AssemblyReferences.Any(r => reader.StringComparer.Equals(reader.GetAssemblyReference(r).Name, "Proofmark"))
                && reader.CustomAttributes.Any(a => EngineStubs.AttributeType(reader, reader.GetCustomAttribute(a)) == ("Proofmark", "PropositionAttribute"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            return false;
        }
    }

    static string AssemblyName(MetadataReader reader) => reader.GetString(reader.GetAssemblyDefinition().Name);

    /// <summary>한 어셈블리의 property들.</summary>
    IEnumerable<PlannedProperty> Properties(Code code)
    {
        var reader = code.Reader;
        var name = AssemblyName(reader);
        var build = reader.GetGuid(reader.GetModuleDefinition().Mvid);
        foreach (var handle in reader.MethodDefinitions)
        {
            var method = reader.GetMethodDefinition(handle);
            var mark = method.GetCustomAttributes().FirstOrDefault(a => EngineStubs.AttributeType(reader, reader.GetCustomAttribute(a)) == ("Proofmark", "PropositionAttribute"));
            if (mark.IsNil) continue;
            var (reach, leftOut) = ReachOf(code, handle);
            yield return new(IdOf(reader, method, mark), name, MetadataTokens.GetToken(handle), reach, CallsOf(new(code, handle))) { Build = build, LeftOut = leftOut };
        }
    }

    /// <summary>property가 닿는 것과, 틀린 코드로 돌리지 않는 까닭(<see cref="PlannedProperty.LeftOut"/>).</summary>
    (PropertyReach Reach, string? LeftOut) ReachOf(Code code, MethodDefinitionHandle test)
    {
        var type = code.Reader.GetMethodDefinition(test).GetDeclaringType();
        Node[] roots = [new(code, test), new(code, type)];
        var framed = FrameOf(code, type, test);
        var open = Walk(roots[0]) ?? Walk(roots[1]) ?? ReaderIn(roots);
        var reach = (framed is null ? PropertyReach.Direct : PropertyReach.None)
            // 닫히지 않은 것은 어디에 닿는지 다 알지 못하므로 늘 실행마다 달라질 수 있고, 이웃과 함께 쓰는 것이 있을 수 있다.
            | (open is null ? PropertyReach.Closed | KindsOf(roots) : PropertyReach.Varies | PropertyReach.Shares | TimesOf(roots));
        string?[] reasons = [open, framed, reach.HasFlag(PropertyReach.Timed) ? TimeIn(roots, open is null) : null, OrderIn(roots)];
        if (reasons.OfType<string>().ToList() is { Count: > 0 } why) return (reach, string.Join("; ", why));
        // 본문을 모두 따라가야 하므로, 다른 까닭이 없을 때만 본다.
        var (once, more) = SettledIn(roots, (reach & (PropertyReach.Varies | PropertyReach.Timed)) != 0);
        return (reach | more, once);
    }

    /// <summary>닫힌 property가 닿는 것 가운데 실행마다 달라지거나 함께 쓰는 것. 시간은 제품이 아닌 코드가 볼 수 있을 때만 보는 것이고, 제품만 보면 실행마다 달라질 뿐이다.</summary>
    PropertyReach KindsOf(params Node[] roots)
    {
        var kinds = PropertyReach.None;
        foreach (var node in Reached(roots, node => seen[node].Next))
        {
            var one = seen[node].Kinds & ~PropertyReach.Limits;
            if (one.HasFlag(PropertyReach.Timed)) one |= PropertyReach.Varies;
            kinds |= products.Contains(node.Code.Name) ? one & ~PropertyReach.Timed : one;
        }

        return kinds | LimitsOf(roots, node => products.Contains(node.Code.Name) ? PropertyReach.None : seen[node].Kinds, node => seen[node].Next);
    }

    /// <summary>제 한도를 둘 수 있는가. 모듈 초기화는 앱이 뜰 때 한 번 돌 뿐이고 사례가 기다리는 시간을 정하지 않으므로 거기서부터는 보지 않는다.</summary>
    static PropertyReach LimitsOf(Node[] roots, Func<Node, PropertyReach> kinds, Func<Node, List<Node>> next) =>
        Reached(roots, node => IsModule(node) ? [] : next(node)).Any(node => kinds(node).HasFlag(PropertyReach.Limits)) ? PropertyReach.Limits : PropertyReach.None;

    /// <summary>
    /// 닫히지 않은 property의 테스트 쪽 코드가 시간을 알 수 있는가, 제 한도를 둘 수 있는가: .NET의 시계나 스레드나 네이티브를 쓰거나, 패키지에 시간의 길이나 시각을 넘기거나 받는다. 제품과 패키지의 본문은 보지 않는다. 드라이버가 안에서
    /// 시계를 쓴다고 그것을 쓰는 테스트가 시간을 아는 것은 아니다.
    /// </summary>
    PropertyReach TimesOf(params Node[] roots)
    {
        return Reached(roots, Next).Any(node => Kinds(node).HasFlag(PropertyReach.Timed)) ? PropertyReach.Timed | LimitsOf(roots, Kinds, Next) : LimitsOf(roots, Kinds, Next);

        List<Node> Next(Node node) => IsOwn(node.Code) ? InOwn(node).Next : [];

        PropertyReach Kinds(Node node) => IsOwn(node.Code) ? InOwn(node).Times : PropertyReach.None;
    }

    /// <summary>테스트 쪽의 코드가 시간이나 순서를 볼 수 있는 자리 하나. 제품 안의 것은 테스트에 보이지 않는다. 네이티브 메서드는 볼 자리가 없고, 닫히지 않은 까닭이 이미 그 이름을 말한다.</summary>
    string? TimeIn(Node[] roots, bool isClosed)
    {
        const string Sees = "can see time or order";
        foreach (var node in Reached(roots, at => isClosed ? seen[at].Next : IsOwn(at.Code) ? InOwn(at).Next : []).Where(at => isClosed ? !products.Contains(at.Code.Name) : IsOwn(at.Code)))
        {
            var reader = node.Code.Reader;
            if (node.Handle.Kind != HandleKind.MethodDefinition)
            {
                if ((isClosed ? seen[node].Kinds : InOwn(node).Times).HasFlag(PropertyReach.Timed)) return $"{Sees}: {SourceName(reader, (TypeDefinitionHandle)node.Handle)} has a finalizer";
                continue;
            }

            foreach (var (_, token) in Tokens(node))
                if (!IsOfIterator(node, token) && VariesAt(node.Code, token, isClosed ? Scan.Reachable : Scan.Own).HasFlag(PropertyReach.Timed)) return $"{Sees}: it uses {MemberOf(reader, token)} in {PlaceOf(reader, (MethodDefinitionHandle)node.Handle)}";
        }

        return isClosed ? Sees : null;
    }

    /// <summary>다른 어셈블리의 멤버를 가리키는 토큰의 이름.</summary>
    static string MemberOf(MetadataReader reader, int token)
    {
        var handle = MetadataTokens.EntityHandle(token);
        if (handle.Kind == HandleKind.MethodSpecification) handle = reader.GetMethodSpecification((MethodSpecificationHandle)handle).Method;
        var member = reader.GetMemberReference((MemberReferenceHandle)handle);
        var (type, name) = (ParentOf(reader, member) is { Kind: HandleKind.TypeReference } parent ? Closed.NameOf(reader, (TypeReferenceHandle)parent) : "", reader.GetString(member.Name));
        if (name == ".ctor") return "new " + type;
        // 속성과 이벤트는 쓴 대로 적는다.
        foreach (var part in (ReadOnlySpan<string>)["get_", "set_", "add_", "remove_"]) if (name.StartsWith(part, StringComparison.Ordinal)) name = name[part.Length..];
        return type.Length == 0 ? name : type + "." + name;
    }

    /// <summary>
    /// 메서드의 이름을 사용자가 쓴 대로 적은 것. 컴파일러가 만든 것의 이름에는 그것이 나온 메서드의 이름이 들어 있다: 람다 "&lt;이름&gt;b__0", 지역 함수 "&lt;이름&gt;g__안의 이름|0_0", 비동기 메서드와 이터레이터의 형식 "&lt;이름&gt;d__0".
    /// </summary>
    static string PlaceOf(MetadataReader reader, MethodDefinitionHandle handle)
    {
        var method = reader.GetMethodDefinition(handle);
        var (name, type) = (reader.GetString(method.Name), method.GetDeclaringType());
        var written = name.StartsWith('<') ? Inside(name) : name;
        // 바깥 형식이 있으면서 '<'로 시작하는 형식은 컴파일러가 만든 것이다. 파일 전용 형식은 바깥 형식이 없다.
        while (reader.GetTypeDefinition(type) is var made && made.GetDeclaringType() is { IsNil: false } outer && reader.GetString(made.Name) is ['<', ..] holder)
        {
            if (Inside(holder) is { Length: > 0 } from) written = from;
            type = outer;
        }

        return written switch
        {
            ".ctor" => "the constructor of " + SourceName(reader, type),
            ".cctor" => "the static initialization of " + SourceName(reader, type),
            _ => SourceName(reader, type) + "." + written,
        };

        static string Inside(string made) => made.TrimStart('<') is var rest && rest.IndexOf('>') is > 0 and var end ? rest[..end] : "";
    }

    /// <summary>시간을 두고 말하는 것 둘.</summary>
    const PropertyReach Times = PropertyReach.Timed | PropertyReach.Limits;

    static IEnumerable<Node> Reached(Node[] roots, Func<Node, List<Node>> next)
    {
        HashSet<Node> met = [.. roots];
        Stack<Node> left = new(met);
        while (left.TryPop(out var node))
        {
            yield return node;
            foreach (var to in next(node)) if (met.Add(to)) left.Push(to);
        }
    }

    (List<Node> Next, PropertyReach Times) InOwn(Node node)
    {
        if (looked.TryGetValue(node, out var before)) return before;
        List<Node> next = [];
        Look(node, next, Scan.Own, out var kinds);
        return looked[node] = (next, kinds & Times);
    }

    /// <summary>테스트 쪽의 코드인가: 테스트 앱이나, 제품이 아닌 프로젝트나, property가 있는 어셈블리.</summary>
    bool IsOwn(Code code) => own.Contains(code.Name) && !products.Contains(code.Name);

    /// <summary>
    /// 한 property를 부르면 도는 테스트 코드(본문, 필드의 초기화, 거기서 부르는 것)가 곧장 부르는 제품 메서드. 픽스처만 부르는 것과 패키지만 부르는 것은 없다. 가상 메서드는 이름이 같은 것을
    /// 모두 넣는다: 어느 것이 불릴지 여기서 알 수 없다.
    /// </summary>
    Dictionary<string, IReadOnlyList<int>> CallsOf(Node root)
    {
        Dictionary<string, HashSet<int>> rows = [with(StringComparer.OrdinalIgnoreCase)];
        HashSet<string> names = [with(StringComparer.Ordinal)];
        // 테스트 클래스의 인스턴스도 이 property를 부를 때 만든다.
        var home = root.Code.Reader.GetMethodDefinition((MethodDefinitionHandle)root.Handle).GetDeclaringType();
        HashSet<Node> met = [root, new(root.Code, home), .. root.Code.Reader.GetTypeDefinition(home).GetMethods().Where(m => root.Code.Reader.StringComparer.Equals(root.Code.Reader.GetMethodDefinition(m).Name, ".ctor")).Select(m => new Node(root.Code, m))];
        Stack<Node> left = new(met);
        while (left.TryPop(out var node))
        {
            var reader = node.Code.Reader;
            if (node.Handle.Kind == HandleKind.TypeDefinition)
            {
                if (!IsOwn(node.Code)) continue;
                // 그 형식을 쓰면 저절로 도는 것: 상태 기계와 정적 생성자. 람다의 형식에는 부르지 않는 다른 람다도 들어 있다.
                foreach (var step in reader.GetTypeDefinition((TypeDefinitionHandle)node.Handle).GetMethods())
                    if (reader.GetString(reader.GetMethodDefinition(step).Name) is "MoveNext" or ".cctor" && met.Add(new(node.Code, step))) left.Push(new(node.Code, step));
            }
            else if (IsOwn(node.Code))
            {
                foreach (var to in InOwn(node).Next) if (met.Add(to)) left.Push(to);
                names.UnionWith(Called(node));
            }
            else if (products.Contains(node.Code.Name)) RowsOf(node.Code.Name).Add(MetadataTokens.GetRowNumber(node.Handle));
        }

        foreach (var product in products)
            if (Load(product) is { } code) RowsOf(product).UnionWith(OverridableOf(code).Where(v => names.Contains(v.Name)).Select(static v => v.Row));
        return rows.Where(static r => r.Value.Count > 0).ToDictionary(r => AssemblyName(Load(r.Key)!.Reader), static r => (IReadOnlyList<int>)[.. r.Value.Order()], StringComparer.Ordinal);

        HashSet<int> RowsOf(string product) => rows.TryGetValue(product, out var some) ? some : rows[product] = [];
    }

    readonly Dictionary<Code, List<(string Name, int Row)>> overridable = [];

    /// <summary>제품의 가상 메서드. 이름은 명시적으로 구현한 인터페이스의 이름을 뺀 것이다.</summary>
    List<(string Name, int Row)> OverridableOf(Code code) => overridable.TryGetValue(code, out var known) ? known : overridable[code] =
    [
        .. code.Reader.MethodDefinitions.Select(h => (Handle: h, Method: code.Reader.GetMethodDefinition(h))).Where(static m => (m.Method.Attributes & MethodAttributes.Virtual) != 0)
            .Select(m => (code.Reader.GetString(m.Method.Name) is var name ? name[(name.LastIndexOf('.') + 1)..] : "", MetadataTokens.GetRowNumber(m.Handle))),
    ];

    /// <summary>이 메서드가 부르는 메서드의 이름.</summary>
    static IEnumerable<string> Called(Node node)
    {
        var reader = node.Code.Reader;
        // call, callvirt, ldftn, ldvirtftn
        foreach (var (_, token) in Tokens(node).Where(static t => t.Operation is 0x28 or 0x6F or 0xFE06 or 0xFE07))
        {
            var handle = MetadataTokens.EntityHandle(token);
            if (handle.Kind == HandleKind.MethodSpecification) handle = reader.GetMethodSpecification((MethodSpecificationHandle)handle).Method;
            if (handle.Kind == HandleKind.MemberReference) yield return reader.GetString(reader.GetMemberReference((MemberReferenceHandle)handle).Name);
            else if (handle.Kind == HandleKind.MethodDefinition) yield return reader.GetString(reader.GetMethodDefinition((MethodDefinitionHandle)handle).Name);
        }
    }

    /// <summary>메서드의 본문에 있는 토큰과 그 명령. 본문이 없으면 비었다.</summary>
    static IEnumerable<(int Operation, int Token)> Tokens(Node node)
    {
        var method = node.Code.Reader.GetMethodDefinition((MethodDefinitionHandle)node.Handle);
        if (method.RelativeVirtualAddress == 0) yield break;
        var il = node.Code.Pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!;
        for (var at = 0; at < il.Length;)
        {
            var operation = il[at++] is 0xFE ? 0xFE00 | il[at++] : il[at - 1];
            if (IsToken(operation)) yield return (operation, BitConverter.ToInt32(il, at));
            at += SizeOf(il, at, operation);
        }
    }

    /// <summary>명령의 인자가 차지하는 바이트. switch만 길이가 다르다.</summary>
    static int SizeOf(byte[] il, int at, int operation) => operation == 0x45 ? 4 + 4 * BitConverter.ToInt32(il, at) : DiskProbe.OperandSize(operation);

    /// <summary>
    /// 생성기가 이 property에 붙인 ID(`ADR 0022`의 문법, 생성기의 PropertyIds). 메타데이터만으로 정할 수 없는 모양이면 null이다.
    /// </summary>
    static string? IdOf(MetadataReader reader, MethodDefinition method, CustomAttributeHandle mark)
    {
        var blob = reader.GetBlobReader(reader.GetCustomAttribute(mark).Value);
        if (blob.ReadUInt16() != 1) return null;
        for (var left = blob.ReadUInt16(); left > 0; left--)
        {
            // 이름 있는 인자: 속성(0x54), 문자열(0x0E), 이름, 값
            if ((blob.ReadByte(), blob.ReadByte()) is not (0x54, 0x0E)) return null;
            var name = blob.ReadSerializedString();
            if (blob.ReadSerializedString() is { } given && name == "Id") return given;
        }

        var id = new StringBuilder(SourceName(reader, method.GetDeclaringType())).Append('.').Append(reader.GetString(method.Name));
        if (method.GetGenericParameters().Count is > 0 and var arity) id.Append(CultureInfo.InvariantCulture, $"`{arity}");
        var types = method.DecodeSignature(IdTypes.Instance, null).ParameterTypes;
        if (types.Contains(null)) return null;
        return types.Length == 0 ? id.ToString() : id.Append('(').AppendJoin(',', types).Append(')').ToString();
    }

    /// <summary>네임스페이스와 바깥 형식까지의 이름. 중첩은 +로 잇는다.</summary>
    static string NameOf(MetadataReader reader, TypeDefinitionHandle handle) => reader.GetTypeDefinition(handle) is var type && type.GetDeclaringType() is { IsNil: false } outer
        ? NameOf(reader, outer) + "+" + reader.GetString(type.Name) : (type.Namespace.IsNil ? "" : reader.GetString(type.Namespace) + ".") + reader.GetString(type.Name);

    /// <summary>소스에 적은 이름. 파일 전용 형식의 메타데이터 이름은 "&lt;파일&gt;F해시__이름"이다.</summary>
    static string SourceName(MetadataReader reader, TypeDefinitionHandle handle)
    {
        var type = reader.GetTypeDefinition(handle);
        var name = reader.GetString(type.Name);
        if (name.StartsWith('<') && name.IndexOf(">F", StringComparison.Ordinal) is > 0 and var mark && name.IndexOf("__", mark, StringComparison.Ordinal) is > 0 and var end) name = name[(end + 2)..];
        return type.GetDeclaringType() is { IsNil: false } outer ? SourceName(reader, outer) + "+" + name : (type.Namespace.IsNil ? "" : reader.GetString(type.Namespace) + ".") + name;
    }

    /// <summary>서명의 형식을 ID에 적는 이름으로. 리플렉션의 Type.ToString과 같은 표기다. 그렇게 정할 수 없으면 null이다.</summary>
    sealed class IdTypes : ISignatureTypeProvider<string?, object?>
    {
        public static IdTypes Instance { get; } = new();

        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => "System." + typeCode;

        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => SourceName(reader, handle);

        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => reader.GetTypeReference(handle) is var type && type.ResolutionScope.Kind == HandleKind.TypeReference
            ? GetTypeFromReference(reader, (TypeReferenceHandle)type.ResolutionScope, 0) + "+" + reader.GetString(type.Name) : (type.Namespace.IsNil ? "" : reader.GetString(type.Namespace) + ".") + reader.GetString(type.Name);

        public string? GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) => reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);

        public string? GetSZArrayType(string? elementType) => elementType is null ? null : elementType + "[]";

        public string? GetArrayType(string? elementType, ArrayShape shape) => elementType is null ? null : elementType + (shape.Rank == 1 ? "[*]" : "[" + new string(',', shape.Rank - 1) + "]");

        public string? GetByReferenceType(string? elementType) => elementType is null ? null : elementType + "&";

        public string? GetPointerType(string? elementType) => elementType is null ? null : elementType + "*";

        public string? GetPinnedType(string? elementType) => elementType;

        public string? GetModifiedType(string? modifier, string? unmodifiedType, bool isRequired) => unmodifiedType;

        public string? GetGenericInstantiation(string? genericType, ImmutableArray<string?> typeArguments) => genericType is null || typeArguments.Contains(null) ? null : genericType + "[" + string.Join(',', typeArguments) + "]";

        /// <summary>ID는 형식 인자의 번호를 형식마다 따로 세고, 메타데이터는 바깥 형식의 것부터 이어서 센다.</summary>
        public string? GetGenericTypeParameter(object? genericContext, int index) => null;

        public string GetGenericMethodParameter(object? genericContext, int index) => "!!" + index.ToString(CultureInfo.InvariantCulture);

        public string? GetFunctionPointerType(MethodSignature<string?> signature) => null;
    }

    /// <summary>테스트 프레임워크의 것인데 하는 일이 "이 메서드가 테스트다"뿐이거나, 다른 테스트와 함께 돌지를 정할 뿐인 특성.</summary>
    static readonly HashSet<string> Markers =
    [
        "TestClassAttribute", "TestMethodAttribute", "TestCategoryAttribute", "OwnerAttribute", "PriorityAttribute", "DescriptionAttribute", "WorkItemAttribute", "GitHubWorkItemAttribute", "TestPropertyAttribute",
        "FactAttribute", "TraitAttribute", "CollectionAttribute", "CollectionBehaviorAttribute",
        "TestAttribute", "TestFixtureAttribute", "CategoryAttribute", "AuthorAttribute", "PropertyAttribute", "OrderAttribute", "DisplayNameAttribute",
        "ParallelizeAttribute", "DoNotParallelizeAttribute", "ParallelizableAttribute", "NonParallelizableAttribute", "LevelOfParallelismAttribute", "NotInParallelAttribute",
    ];

    /// <summary>붙은 메서드나 클래스의 테스트에만 걸리는 특성: 인자, 되풀이, 건너뛰기, 시간 한도. 여기 없는 것이 메서드에 있으면 그 클래스의 준비 코드일 수 있다.</summary>
    static readonly HashSet<string> Locals =
    [
        "DataRowAttribute", "DynamicDataAttribute", "DataTestMethodAttribute", "DataSourceAttribute", "IgnoreAttribute", "TimeoutAttribute", "RetryAttribute", "OSConditionAttribute", "CIConditionAttribute", "ExpectedExceptionAttribute",
        "TheoryAttribute", "InlineDataAttribute", "MemberDataAttribute", "ClassDataAttribute",
        "TestCaseAttribute", "TestCaseSourceAttribute", "CombinatorialAttribute", "PairwiseAttribute", "SequentialAttribute", "ExplicitAttribute", "MaxTimeAttribute", "CancelAfterAttribute", "RepeatAttribute", "PlatformAttribute",
        "ArgumentsAttribute", "MethodDataSourceAttribute", "SkipAttribute", "DependsOnAttribute",
    ];

    /// <summary>
    /// 새 인스턴스로 그 메서드만 부르는 것이 테스트 프레임워크가 부르는 것과 다를 수 있는 까닭. 같으면 null이다: 준비, 뒷정리, 되풀이, 인자가 없고, 형식은 인자 없는 생성자를 가지며 인터페이스와 다른 어셈블리의 기반 형식이 없고,
    /// 다른 클래스가 물려받지 않는다. 그 메서드와 클래스와 기반 클래스만 본다: 어셈블리의 준비와 다른 클래스의 것은 프레임워크를 시작하지 않으면 돌지 않는다(Q670).
    /// </summary>
    string? FrameOf(Code code, TypeDefinitionHandle handle, MethodDefinitionHandle test)
    {
        var reader = code.Reader;
        var fixtures = code.Fixtures ??= FixturesOf(code);
        if (fixtures.TryGetValue(test, out var mark)) return $"has [{mark}], so the test framework does more than call it";
        if (heirs.TryGetValue(new(code, handle), out var some)) return $"is in a class that {SourceName(some[0].Code.Reader, (TypeDefinitionHandle)some[0].Handle)} inherits, so the test framework calls it there too";
        // 정적 클래스에는 abstract와 sealed가 함께 붙는다. 만들 인스턴스가 없을 뿐 부를 수 있다.
        var isStatic = (reader.GetTypeDefinition(handle).Attributes & (TypeAttributes.Abstract | TypeAttributes.Sealed)) == (TypeAttributes.Abstract | TypeAttributes.Sealed);
        if (!isStatic && (reader.GetTypeDefinition(handle).Attributes & TypeAttributes.Abstract) != 0) return "is in an abstract class";
        var method = reader.GetMethodDefinition(test);
        // 재정의한 메서드에는 기반 메서드의 특성도 걸린다.
        if ((method.Attributes & (MethodAttributes.Virtual | MethodAttributes.NewSlot)) == MethodAttributes.Virtual) return "overrides a method of its base class";
        if (method.GetGenericParameters().Count > 0 || method.DecodeSignature(IdTypes.Instance, null).ParameterTypes.Length > 0) return "takes arguments";
        for (var at = handle; ;)
        {
            var type = reader.GetTypeDefinition(at);
            var name = SourceName(reader, at);
            if (fixtures.TryGetValue(at, out mark)) return $"is in {name}, which has [{mark}], so the test framework runs more than the property";
            if (type.GetInterfaceImplementations().Count > 0) return $"is in {name}, which implements an interface, so the test framework may call more than the property";
            if (type.GetGenericParameters().Count > 0) return "is in a generic class";
            // 프레임워크가 채워 넣는 속성(TestContext)
            if (type.GetProperties().Any(p => Types(reader, reader.GetBlobBytes(reader.GetPropertyDefinition(p).Signature), Blob.Property).Any(t => IsTool(reader, t)))) return $"is in {name}, which has a property that the test framework fills in";
            if (type.BaseType.Kind == HandleKind.TypeDefinition) at = (TypeDefinitionHandle)type.BaseType;
            else if (type.BaseType.Kind == HandleKind.TypeReference && reader.GetTypeReference((TypeReferenceHandle)type.BaseType) is var above && reader.StringComparer.Equals(above.Name, "Object") && reader.StringComparer.Equals(above.Namespace, "System")) break;
            else return $"is in {name}, which inherits a class of another assembly";
        }

        return isStatic || reader.GetTypeDefinition(handle).GetMethods().Any(m => reader.GetMethodDefinition(m) is var made && reader.StringComparer.Equals(made.Name, ".ctor") && made.DecodeSignature(IdTypes.Instance, null).ParameterTypes.Length == 0)
            ? null : $"is in {SourceName(reader, handle)}, which has no constructor without parameters";
    }

    Dictionary<EntityHandle, string> FixturesOf(Code code)
    {
        var reader = code.Reader;
        Dictionary<EntityHandle, string> found = [];
        foreach (var attribute in reader.CustomAttributes.Select(reader.GetCustomAttribute))
        {
            // 어셈블리에 붙은 것은 프레임워크가 시작할 때의 것이고, 인자에 붙은 것은 인자가 있는 메서드의 것이라 어차피 아니다.
            var owner = attribute.Parent.Kind switch
            {
                HandleKind.TypeDefinition => (TypeDefinitionHandle)attribute.Parent,
                HandleKind.MethodDefinition => reader.GetMethodDefinition((MethodDefinitionHandle)attribute.Parent).GetDeclaringType(),
                HandleKind.FieldDefinition => reader.GetFieldDefinition((FieldDefinitionHandle)attribute.Parent).GetDeclaringType(),
                HandleKind.PropertyDefinition when reader.GetPropertyDefinition((PropertyDefinitionHandle)attribute.Parent).GetAccessors() is var some => reader.GetMethodDefinition(some.Getter.IsNil ? some.Setter : some.Getter).GetDeclaringType(),
                _ => default,
            };
            if (owner.IsNil || IsKnown(attribute, out var type, out var isLocal)) continue;
            // 다른 메서드에 붙은 모르는 것은 이 클래스의 준비 코드라는 표시일 수 있다.
            found.TryAdd(isLocal || (attribute.Parent.Kind == HandleKind.MethodDefinition && IsProperty((MethodDefinitionHandle)attribute.Parent)) ? attribute.Parent : owner, WrittenName(type));
        }

        return found;

        bool IsProperty(MethodDefinitionHandle method) => reader.GetMethodDefinition(method).GetCustomAttributes().Any(a => EngineStubs.AttributeType(reader, reader.GetCustomAttribute(a)) == ("Proofmark", "PropositionAttribute"));

        // 사용자가 대괄호 안에 쓴 이름.
        string WrittenName(EntityHandle type)
        {
            var name = type.Kind switch
            {
                HandleKind.TypeDefinition => reader.GetString(reader.GetTypeDefinition((TypeDefinitionHandle)type).Name),
                HandleKind.TypeReference => reader.GetString(reader.GetTypeReference((TypeReferenceHandle)type).Name),
                _ => "?",
            };
            name = name.Split('`')[0];
            return name.EndsWith("Attribute", StringComparison.Ordinal) ? name[..^"Attribute".Length] : name;
        }

        // 프레임워크가 그것 때문에 하는 일이 없는 특성인가.
        bool IsKnown(CustomAttribute attribute, out EntityHandle type, out bool isLocal)
        {
            isLocal = false;
            type = MarkOf(reader, attribute.Constructor);
            // 사용자나 패키지가 만든 특성은 프레임워크의 것을 물려받아 테스트를 감쌀 수 있다.
            if (type.Kind == HandleKind.TypeDefinition) return IsPlainAttribute(new(code, type));
            if (type.Kind != HandleKind.TypeReference) return false;
            if (Resolve(code, (TypeReferenceHandle)type) is { } node) return IsPlainAttribute(node);
            if (!IsTool(reader, type)) return !IsLost(code, (TypeReferenceHandle)type);
            var name = reader.GetString(reader.GetTypeReference((TypeReferenceHandle)type).Name);
            // 인자가 있는 픽스처는 인자마다 한 번씩 돈다.
            if (Markers.Contains(name)) return name != "TestFixtureAttribute" || reader.GetBlobBytes(attribute.Value) is [1, 0, 0, 0];
            isLocal = Locals.Contains(name);
            return false;
        }
    }

    /// <summary>System.Attribute만 물려받고 인터페이스가 없는 특성인가.</summary>
    bool IsPlainAttribute(Node node)
    {
        while (true)
        {
            var reader = node.Code.Reader;
            var type = reader.GetTypeDefinition((TypeDefinitionHandle)node.Handle);
            if (type.GetInterfaceImplementations().Count > 0) return false;
            if (NodeOf(node.Code, type.BaseType) is { } above) node = above;
            else return type.BaseType.Kind == HandleKind.TypeReference && reader.GetTypeReference((TypeReferenceHandle)type.BaseType) is var end && reader.StringComparer.Equals(end.Name, "Attribute") && reader.StringComparer.Equals(end.Namespace, "System");
        }
    }

    bool IsTool(MetadataReader reader, EntityHandle type) => PackageOf(reader, type) is not (null or "Proofmark") and var name && tools.Contains(name);

    /// <summary>형식이 있다고 적힌 어셈블리의 이름. 이 어셈블리의 것이면 없다.</summary>
    static string? PackageOf(MetadataReader reader, EntityHandle type)
    {
        while (type.Kind == HandleKind.TypeReference) type = reader.GetTypeReference((TypeReferenceHandle)type).ResolutionScope;
        return type.Kind == HandleKind.AssemblyReference ? reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)type).Name) : null;
    }

    /// <summary>우리가 보는 어셈블리의 형식이면 그것. 형식 인자는 보지 않는다.</summary>
    Node? NodeOf(Code code, EntityHandle type)
    {
        type = Named(code.Reader, type);
        return type.IsNil ? null : type.Kind == HandleKind.TypeDefinition ? new(code, type) : type.Kind == HandleKind.TypeReference ? Resolve(code, (TypeReferenceHandle)type) : null;
    }

    /// <summary>서명으로 적은 형식(TypeSpec)이면 그 안의 이름 있는 형식의 정의나 참조. 배열이나 형식 매개 변수면 nil이다.</summary>
    static EntityHandle Named(MetadataReader reader, EntityHandle type)
    {
        if (type.Kind != HandleKind.TypeSpecification) return type;
        var blob = reader.GetBlobReader(reader.GetTypeSpecification((TypeSpecificationHandle)type).Signature);
        // 제네릭 형식(0x15)이거나, 형식 인자가 없는데도 서명으로 적은 형식. 뒤의 것은 NuGet의 어셈블리 933개에 하나도 없었지만 .NET은 받아들인다.
        var kind = blob.ReadByte();
        if (kind == 0x15) kind = blob.ReadByte();
        return kind is 0x11 or 0x12 ? blob.ReadTypeHandle() : default;
    }

    /// <summary>특성의 형식.</summary>
    static EntityHandle MarkOf(MetadataReader reader, EntityHandle constructor) =>
        constructor.Kind == HandleKind.MethodDefinition ? reader.GetMethodDefinition((MethodDefinitionHandle)constructor).GetDeclaringType() : Named(reader, reader.GetMemberReference((MemberReferenceHandle)constructor).Parent);

    Code? Load(string name)
    {
        if (codes.TryGetValue(name, out var code)) return code;
        if (tools.Contains(name) || FileOf(name) is not { } file) return codes[name] = null;
        var image = File.ReadAllBytes(file);
        return codes[name] = Read(image, BesideOf(name, file, image) is { } other ? Read(other) : null);

        Code? Read(byte[] image, Code? beside = null)
        {
            var pe = new PEReader(new MemoryStream(image, writable: false));
            if (!pe.HasMetadata) return null;
            Code made = new(name, pe) { Beside = beside };
            // 패키지로 놓인 .NET의 어셈블리. 공유 프레임워크에 있을 때처럼 멤버의 이름으로 본다.
            if (Definitions.IsOfFramework(name, made.Reader))
            {
                pe.Dispose();
                return null;
            }

            foreach (var type in made.Reader.TypeDefinitions) made.Types.TryAdd(NameOf(made.Reader, type), type);
            return made;
        }
    }

    /// <summary>깊이 우선으로 따라간다. 닫히지 않은 것을 만나면 거기까지 온 길의 것이 모두 닫히지 않은 것이다.</summary>
    string? Walk(Node root)
    {
        if (known.TryGetValue(root, out var before)) return before;
        List<(Node Node, List<Node> Next, int At)> path = [];
        // 다 본 것은 닫혔다고 적어 둔다. 고리는 뿌리까지 다 본 뒤에야 확실하므로, 닫히지 않은 것을 만나면 이번에 본 것을 지운다.
        List<Node> now = [];
        string? reason = null;
        Enter(root);
        while (path.Count > 0 && reason is null)
        {
            var (node, next, at) = path[^1];
            if (at == next.Count)
            {
                path.RemoveAt(path.Count - 1);
                continue;
            }

            path[^1] = (node, next, at + 1);
            if (known.TryGetValue(next[at], out var earlier)) reason = earlier;
            else Enter(next[at]);
        }

        if (reason is null) return null;
        foreach (var node in now) known.Remove(node);
        foreach (var (node, _, _) in path) known[node] = reason;
        return reason;

        void Enter(Node node)
        {
            known[node] = null;
            now.Add(node);
            List<Node> next = [];
            reason = Look(node, next, Scan.Reachable, out var kinds);
            seen[node] = (next, kinds);
            path.Add((node, next, 0));
        }
    }

    /// <summary>
    /// 한 메서드나 형식이 곧장 가리키는 것. 닫히지 않은 것이면 까닭을 돌려준다. <paramref name="kinds"/>는 곧장 쓰는 것 가운데 시간이거나 실행마다 달라지거나 함께 쓰는 것이다.
    /// </summary>
    string? Look(Node node, List<Node> next, Scan scan, out PropertyReach kinds)
    {
        var (code, reader) = (node.Code, node.Code.Reader);
        kinds = PropertyReach.None;
        if (code.Beside is { } beside && scan == Scan.Reachable) AddBeside(node, beside, next);
        if (node.IsBlank) return WhenBlank(node, next);
        if (node.Handle.Kind == HandleKind.TypeDefinition)
        {
            var type = reader.GetTypeDefinition((TypeDefinitionHandle)node.Handle);
            if ((type.Attributes & TypeAttributes.Import) != 0) return "uses the COM type " + NameOf(reader, (TypeDefinitionHandle)node.Handle);
            foreach (var handle in type.GetMethods())
            {
                var one = reader.GetMethodDefinition(handle);
                if ((one.Attributes & MethodAttributes.Virtual) != 0 || reader.StringComparer.Equals(one.Name, ".cctor") || (reader.StringComparer.Equals(one.Name, ".ctor") && one.GetParameters().Count == 0) || IsFound(one)) next.Add(new(code, handle));
            }

            foreach (var above in type.GetInterfaceImplementations().Select(i => reader.GetInterfaceImplementation(i).Interface).Append(type.BaseType))
                if (!above.IsNil && Touch(code, above, next) is { } wrong) return wrong;
            // 인터페이스의 정적 메서드와 연산자를 구현한 것은 가상이 아니다. 형식 인자로 부르면 부르는 쪽에는 인터페이스의 이름뿐이다.
            foreach (var written in type.GetMethodImplementations().Select(i => reader.GetMethodImplementation(i).MethodBody))
                if (Follow(code, MetadataTokens.GetToken(written), next, scan) is { } wrong) return wrong;
            // 필드의 형식은 IL 어디에도 없을 수 있다: 구조체를 견주면 .NET이 필드마다 그 형식의 Equals를 부르고, 단언은 필드의 값도 읽는다.
            foreach (var held in type.GetFields().Select(reader.GetFieldDefinition).Where(static f => (f.Attributes & FieldAttributes.Static) == 0).SelectMany(f => Types(reader, reader.GetBlobBytes(f.Signature), Blob.Field)))
                if ((Touch(code, held, next) ?? (scan == Scan.Reachable && ReadsFields ? AddLoaded(code, MetadataTokens.GetToken(held), next) : null)) is { } wrong) return wrong;
            // 종료자는 언제 돌지 모른다.
            if (type.GetMethods().Any(m => reader.StringComparer.Equals(reader.GetMethodDefinition(m).Name, "Finalize"))) kinds = PropertyReach.Timed;
            if ((AddMarks(code, type, next) ?? (scan == Scan.Reachable ? AddMarked(code, type, next) : null)) is { } unknown) return unknown;
            // 그 어셈블리의 모듈 초기화도 돈다.
            var module = MetadataTokens.TypeDefinitionHandle(1);
            if (reader.GetTypeDefinition(module).GetMethods().Count > 0 && node.Handle != (EntityHandle)module) next.Add(new(code, module));
            return null;

            // 단언이 리플렉션으로 부를 수 있는 것. 부르는 쪽의 IL에는 이름이 없다: 값을 견주거나 글로 적으려고 속성을 읽고, 정해진 이름의 메서드를 찾아 부른다. 정적 속성까지 찾는 것은 NUnit뿐이다.
            bool IsFound(MethodDefinition one) => reader.GetString(one.Name) is var name && (Found.Contains(name) || (name.StartsWith("get_", StringComparison.Ordinal) && ((one.Attributes & MethodAttributes.Static) == 0 || tools.Contains("nunit.framework"))));
        }

        var method = reader.GetMethodDefinition((MethodDefinitionHandle)node.Handle);
        var owner = method.GetDeclaringType();
        next.Add(new(code, owner));
        // 테스트 클래스의 물건은 테스트 도구가 만들어서, 그것을 쓴다고 적힌 IL이 없다.
        if (scan == Scan.Reachable && ((IsOwn(code) ? AddLoaded(code, MetadataTokens.GetToken(owner), next) : null) ?? AddLoaded(code, method, next) ?? AddTraced(code, method, next)) is { } lost) return lost + Here();
        if ((method.Attributes & MethodAttributes.Abstract) != 0) return null;
        // 네이티브의 것이라고 적은 메서드에 IL 본문도 있을 수 있다. .NET은 그 본문을 돌리지 않는다.
        const MethodImplAttributes Outside = MethodImplAttributes.CodeTypeMask | MethodImplAttributes.ManagedMask | MethodImplAttributes.InternalCall;
        if (method.RelativeVirtualAddress == 0 || (method.Attributes & MethodAttributes.PinvokeImpl) != 0 || (method.ImplAttributes & Outside) != 0)
        {
            // 런타임이 채우는 대리자의 생성자와 Invoke. 넘긴 메서드는 만든 자리에서 따라간다.
            if ((method.ImplAttributes & MethodImplAttributes.CodeTypeMask) == MethodImplAttributes.Runtime && IsOfFramework(code, reader.GetTypeDefinition(owner).BaseType, "System", "MulticastDelegate")) return null;
            // 네이티브 코드로는 무엇이든 알 수 있다. 시간도 그렇고, 제 한도까지 기다릴 수도 있다.
            kinds = Times;
            return "has no IL body" + Here();
        }

        if (products.Contains(code.Name) && WhenWrong(code, (MethodDefinitionHandle)node.Handle, next) is { } made) return made + Here();
        var body = code.Pe.GetMethodBody(method.RelativeVirtualAddress);
        var il = body.GetILBytes()!;
        if (RegistrationsOf(code).TryGetValue((MethodDefinitionHandle)node.Handle, out var starts))
        {
            next.AddRange(starts);
            return null;
        }

        for (var at = 0; at < il.Length;)
        {
            var operation = il[at++] is 0xFE ? 0xFE00 | il[at++] : il[at - 1];
            if (operation == 0x29 && scan == Scan.Reachable) return "calls through a function pointer" + Here();
            // 비우지 않은 스택의 메모리
            if (operation == 0xFE0F && !body.LocalVariablesInitialized) kinds |= PropertyReach.Varies;
            if (IsToken(operation))
            {
                var token = BitConverter.ToInt32(il, at);
                if (Follow(code, token, next, scan) is { } wrong && scan == Scan.Reachable) return wrong + Here();
                if (scan == Scan.Reachable && AddLoaded(code, token, next) is { } unknown) return unknown + Here();
                if (!IsOfIterator(node, token)) kinds |= VariesAt(code, token, scan);
                // ldsfld, ldsflda, stsfld
                if (operation is 0x7E or 0x7F or 0x80 && scan == Scan.Reachable && !IsOwnStart(token) && IsShared(code, token)) kinds |= PropertyReach.Shares;
            }

            at += SizeOf(il, at, operation);
        }

        return null;

        // 정적 생성자는 한 번 돌고, 제 형식의 필드를 채우는 것은 그 필드를 쓰는 코드가 따로 있어야 보인다. 그래서 쓰지 않는 잠금이나 캐시가 있다고 함께 쓰는 것은 아니다.
        bool IsOwnStart(int token) => reader.StringComparer.Equals(method.Name, ".cctor") && MetadataTokens.EntityHandle(token) is { Kind: HandleKind.FieldDefinition } field && reader.GetFieldDefinition((FieldDefinitionHandle)field).GetDeclaringType() == owner;

        string Here() => " in " + PlaceOf(reader, (MethodDefinitionHandle)node.Handle);
    }

    readonly Dictionary<Code, Dictionary<MethodDefinitionHandle, List<Node>>> registrations = [];

    /// <summary>
    /// 이 어셈블리의 모듈 초기화가 돌리는 등록과, 그것마다 이어서 돌리는 정적 생성자들. 모듈 초기화가 곧장 부르는 메서드와 거기서 이어지는 정적 생성자만 본다. 비슷하게 생겼어도 property의 본문에서 닿는 것은 여기 없다.
    /// </summary>
    Dictionary<MethodDefinitionHandle, List<Node>> RegistrationsOf(Code code)
    {
        if (registrations.TryGetValue(code, out var before)) return before;
        Dictionary<MethodDefinitionHandle, List<Node>> found = registrations[code] = [];
        var reader = code.Reader;
        Stack<MethodDefinitionHandle> left = new();
        if (StartOf(reader, MetadataTokens.TypeDefinitionHandle(1)) is { IsNil: false } first && reader.GetMethodDefinition(first).RelativeVirtualAddress is not 0 and var address)
        {
            var il = code.Pe.GetMethodBody(address).GetILBytes()!;
            for (var at = 0; at < il.Length;)
            {
                var operation = il[at++] is 0xFE ? 0xFE00 | il[at++] : il[at - 1];
                if (operation == 0x28 && MetadataTokens.EntityHandle(BitConverter.ToInt32(il, at)) is { Kind: HandleKind.MethodDefinition } called) left.Push((MethodDefinitionHandle)called);
                at += SizeOf(il, at, operation);
            }
        }

        while (left.TryPop(out var handle))
        {
            if (found.ContainsKey(handle) || Registration(code, handle) is not { } starts) continue;
            found[handle] = starts;
            foreach (var start in starts) left.Push((MethodDefinitionHandle)start.Handle);
        }

        return found;
    }

    static MethodDefinitionHandle StartOf(MetadataReader reader, TypeDefinitionHandle type) => reader.GetTypeDefinition(type).GetMethods().FirstOrDefault(m => reader.StringComparer.Equals(reader.GetMethodDefinition(m).Name, ".cctor"));

    /// <summary>
    /// TUnit의 생성기가 만든 등록이면, 그것이 부르는 정적 생성자들. 아니면 null이다. 이름이 아니라 하는 일로 본다: 받는 것도 돌려주는 것도 없고, 부르는 것은 모두 TUnit의 등록이거나 그 인자를 만드는 것이고, 제 형식의 필드에만 쓴다.
    /// 등록한 대리자와 형식은 따라가지 않는다. 프레임워크를 시작하지 않으면 다른 클래스의 테스트와 준비 코드는 돌지 않는다(Q670).
    /// </summary>
    List<Node>? Registration(Code code, MethodDefinitionHandle start)
    {
        var reader = code.Reader;
        var method = reader.GetMethodDefinition(start);
        var owner = method.GetDeclaringType();
        // 정적이고 인자가 없는 void
        if (method.RelativeVirtualAddress == 0 || reader.GetBlobBytes(method.Signature) is not [0x00, 0x00, 0x01]) return null;
        var il = code.Pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!;
        var (registers, runs) = (false, false);
        List<EntityHandle> named = [];
        for (var at = 0; at < il.Length;)
        {
            var operation = il[at++] is 0xFE ? 0xFE00 | il[at++] : il[at - 1];
            if (operation == 0x29) return null;
            if (IsToken(operation))
            {
                var token = BitConverter.ToInt32(il, at);
                var handle = MetadataTokens.EntityHandle(token);
                if (operation is 0x28 or 0x6F or 0x73)
                {
                    var isOne = Calls(code, handle, Closed.Registers);
                    if (!isOne && !Calls(code, handle, (names, parent, called, _) => Closed.Names(names, parent, called) && IsOfFramework(code, parent)) && !(operation == 0x73 && IsEmpty(handle))) return null;
                    registers |= isOne;
                    runs |= NameOf(handle) == "RunClassConstructor";
                }
                else if (operation == 0xD0) named.Add(handle);
                else if (operation is 0x7E or 0x80 ? !IsKept(handle, operation == 0x80) : operation != 0xFE06) return null;
            }

            at += SizeOf(il, at, operation);
        }

        if (!registers) return null;
        if (!runs) return [];
        // 정적 생성자를 돌리는 형식은 모두 여기 있는 것이어야 한다. 제품의 것이면 등록이 아니라 보통 코드로 따라간다.
        return named.Any(static t => t.Kind != HandleKind.TypeDefinition) ? null : [.. named.Select(t => StartOf(reader, (TypeDefinitionHandle)t)).Where(static m => !m.IsNil).Select(m => new Node(code, m))];

        // 하는 일이 없는 물건인가(속성의 자료를 알리는 것): 생성자는 Object의 생성자만 부르고, 정적 생성자와 종료자가 없다.
        bool IsEmpty(EntityHandle handle) => handle.Kind == HandleKind.MethodDefinition && reader.GetMethodDefinition((MethodDefinitionHandle)handle) is var made && made.RelativeVirtualAddress != 0
            && code.Pe.GetMethodBody(made.RelativeVirtualAddress).GetILBytes() is [0x02, 0x28, .. var rest] && rest is [_, _, _, _, 0x2A] or [_, _, _, _, 0x00, 0x2A]
            && Calls(code, MetadataTokens.EntityHandle(BitConverter.ToInt32(rest)), (_, parent, called, _) => called == ".ctor" && IsOfFramework(code, parent, "System", "Object"))
            && reader.GetTypeDefinition(made.GetDeclaringType()) is var type && IsOfFramework(code, type.BaseType, "System", "Object") && StartOf(reader, made.GetDeclaringType()).IsNil
            && !type.GetMethods().Any(m => reader.StringComparer.Equals(reader.GetMethodDefinition(m).Name, "Finalize"));

        // 컴파일러가 람다를 담아 두는 필드, 등록이 돌려준 수를 두는 필드, TUnit의 표. 다른 필드를 읽으면 그 형식의 정적 생성자가 돈다.
        bool IsKept(EntityHandle handle, bool isStored) => handle.Kind != HandleKind.FieldDefinition ? !isStored && Calls(code, handle, Closed.Registers)
            : reader.GetFieldDefinition((FieldDefinitionHandle)handle) is var field && (IsLambda(field) || (isStored && field.GetDeclaringType() == owner && reader.GetBlobBytes(field.Signature) is [0x06, 0x08]));

        bool IsLambda(FieldDefinition field) => reader.GetString(field.Name).StartsWith("<>9", StringComparison.Ordinal) && reader.GetTypeDefinition(field.GetDeclaringType()) is var holder && holder.GetDeclaringType() == owner && reader.GetString(holder.Name).StartsWith("<>c", StringComparison.Ordinal);

        string? NameOf(EntityHandle handle) => handle.Kind == HandleKind.MemberReference ? reader.GetString(reader.GetMemberReference((MemberReferenceHandle)handle).Name) : null;
    }

    bool Calls(Code code, EntityHandle handle, Func<MetadataReader, TypeReferenceHandle, string, IReadOnlySet<string>, bool> fits)
    {
        var reader = code.Reader;
        if (handle.Kind == HandleKind.MethodSpecification) handle = reader.GetMethodSpecification((MethodSpecificationHandle)handle).Method;
        return handle.Kind == HandleKind.MemberReference && reader.GetMemberReference((MemberReferenceHandle)handle) is var member && ParentOf(reader, member) is { Kind: HandleKind.TypeReference } parent
            && fits(reader, (TypeReferenceHandle)parent, reader.GetString(member.Name), tools);
    }

    /// <summary>네 테스트 프레임워크의 단언이 사용자의 형식에서 이름으로 찾아 부르는 메서드(MSTest 4.5.3, xUnit 4.0.4, NUnit 5.0.0, TUnit 1.96.0의 IL에서 확인).</summary>
    static readonly HashSet<string> Found = ["Equals", "CompareTo", "Contains", "ContainsKey", "TryGetValue", "TryParse", "op_Implicit", "GetAwaiter", "GetResult"];

    static bool IsToken(int operation) => operation is 0x27 or 0x28 or >= 0x6F and <= 0x71 or 0x73 or 0x74 or 0x75 or 0x79 or >= 0x7B and <= 0x81 or 0x8C or 0x8D or 0x8F or >= 0xA3 and <= 0xA5 or 0xC2 or 0xC6 or 0xD0 or 0xFE06 or 0xFE07 or 0xFE15 or 0xFE16 or 0xFE1C;

    string? Follow(Code code, int token, List<Node> next, Scan scan)
    {
        var reader = code.Reader;
        var handle = MetadataTokens.EntityHandle(token);
        switch (handle.Kind)
        {
            case HandleKind.MethodDefinition:
                next.Add(new(code, handle));
                return null;
            case HandleKind.FieldDefinition:
                next.Add(new(code, reader.GetFieldDefinition((FieldDefinitionHandle)handle).GetDeclaringType()));
                return null;
            case HandleKind.TypeDefinition or HandleKind.TypeReference or HandleKind.TypeSpecification:
                return Touch(code, handle, next);
            case HandleKind.MethodSpecification:
                var made = reader.GetMethodSpecification((MethodSpecificationHandle)handle);
                foreach (var type in Types(reader, reader.GetBlobBytes(made.Signature), Blob.Arguments)) if (Touch(code, type, next) is { } bad) return bad;
                if (scan == Scan.Reachable && IsFollowed(made.Method) && AddArguments(code, reader.GetBlobBytes(made.Signature), 1, next) is { } lost) return lost;
                return Follow(code, MetadataTokens.GetToken(made.Method), next, scan);
            case HandleKind.MemberReference:
                var member = reader.GetMemberReference((MemberReferenceHandle)handle);
                if (member.Parent.Kind == HandleKind.MethodDefinition) return Follow(code, MetadataTokens.GetToken(member.Parent), next, scan);
                if (Touch(code, member.Parent, next) is { } wrong) return wrong;
                if (scan == Scan.Reachable && member.Parent.Kind == HandleKind.TypeSpecification && IsFollowed(handle) && reader.GetBlobBytes(reader.GetTypeSpecification((TypeSpecificationHandle)member.Parent).Signature) is [0x15, ..] and var whole
                    && AddArguments(code, whole, StubBody.ArgumentsAt(whole), next) is { } missing) return missing;
                var name = reader.GetString(member.Name);
                if (ParentOf(reader, member) is not { Kind: HandleKind.TypeDefinition or HandleKind.TypeReference } parent) return IsOfArray(reader, member) ? null : "refers to " + name + " in a way that is not known";
                if (NodeOf(code, parent) is { } found) return member.GetKind() == MemberReferenceKind.Field ? null : Own(code, token, found, next);
                return code.Members.TryGetValue(token, out var verdict) ? verdict : code.Members[token] = Closed.OfFramework(reader, member, (TypeReferenceHandle)parent, tools);
            default:
                return "refers to " + handle.Kind;
        }

        // 우리가 본문을 따라가는 메서드인가. 그러면 그 안에서 제품의 제네릭 메서드에 형식 인자를 건넬 수 있다.
        bool IsFollowed(EntityHandle method) => method.Kind == HandleKind.MethodDefinition || (ParentOf(reader, reader.GetMemberReference((MemberReferenceHandle)method)) is { Kind: HandleKind.TypeDefinition or HandleKind.TypeReference } parent && NodeOf(code, parent) is not null);
    }

    /// <summary>멤버가 있는 형식의 정의나 참조. 이름 있는 형식의 것이 아니면 null이다.</summary>
    static EntityHandle? ParentOf(MetadataReader reader, MemberReference member) => Named(reader, member.Parent) is { IsNil: false } parent ? parent : null;

    /// <summary>배열의 멤버인가. 그것은 런타임의 것이다. 형식 매개 변수의 멤버는 그 자리에 온 형식의 것이라 무엇이든 될 수 있다. NuGet의 어셈블리 933개에는 그런 것이 하나도 없었다.</summary>
    static bool IsOfArray(MetadataReader reader, MemberReference member) =>
        member.Parent.Kind == HandleKind.TypeSpecification && reader.GetBlobReader(reader.GetTypeSpecification((TypeSpecificationHandle)member.Parent).Signature).ReadByte() is 0x14 or 0x1D;

    PropertyReach VariesAt(Code code, int token, Scan scan)
    {
        if (kindsAt.TryGetValue((code, token, scan), out var before)) return before;
        var reader = code.Reader;
        var handle = MetadataTokens.EntityHandle(token);
        if (handle.Kind == HandleKind.MethodSpecification) handle = reader.GetMethodSpecification((MethodSpecificationHandle)handle).Method;
        var kind = PropertyReach.None;
        if (handle.Kind == HandleKind.MemberReference && reader.GetMemberReference((MemberReferenceHandle)handle) is var member && ParentOf(reader, member) is { Kind: HandleKind.TypeReference } parent)
        {
            var found = Resolve(code, (TypeReferenceHandle)parent);
            if (found is null) kind = Closed.Varies(reader, member, (TypeReferenceHandle)parent);
            // 닫힌 코드에서는 패키지의 본문까지 따라가 보므로 시계를 직접 만난다.
            if (kind == PropertyReach.None && scan == Scan.Own && (found is { } other ? !IsOwn(other.Code) && !products.Contains(other.Code.Name) : Closed.TellsTime(reader, (TypeReferenceHandle)parent)) && HasTime(reader, member)) kind = PropertyReach.Timed;
            // 우리가 보는 코드(제품, 다른 프로젝트, 닫힌 코드의 패키지)에 넘긴 것은 그 본문이 말한다.
            if (found is not { } followed || (scan == Scan.Own && !IsOwn(followed.Code) && !products.Contains(followed.Code.Name))) kind |= Closed.Limits(reader, member, (TypeReferenceHandle)parent) ? PropertyReach.Limits : PropertyReach.None;
        }

        return kindsAt[(code, token, scan)] = kind;
    }

    /// <summary>
    /// 이터레이터를 만든 스레드가 지금의 스레드인지 묻는, 컴파일러가 넣은 부름인가. 사용자가 스레드를 보는 것이 아니다. 컴파일러는 이터레이터의 생성자와 열거자를 주는 메서드에만 넣는다. 사용자의 코드는 MoveNext와, finally마다 따로 된 메서드에 있다.
    /// </summary>
    static bool IsOfIterator(Node node, int token)
    {
        var reader = node.Code.Reader;
        var method = reader.GetMethodDefinition((MethodDefinitionHandle)node.Handle);
        return MetadataTokens.EntityHandle(token) is { Kind: HandleKind.MemberReference } member && reader.StringComparer.Equals(reader.GetMemberReference((MemberReferenceHandle)member).Name, "get_CurrentManagedThreadId")
            && (reader.StringComparer.Equals(method.Name, ".ctor") || reader.GetString(method.Name) is var name && (name.EndsWith(".GetEnumerator", StringComparison.Ordinal) || name.EndsWith(".GetAsyncEnumerator", StringComparison.Ordinal)))
            && reader.GetTypeDefinition(method.GetDeclaringType()).GetFields().Any(field => reader.StringComparer.Equals(reader.GetFieldDefinition(field).Name, "<>l__initialThreadId"));
    }

    /// <summary>바뀔 수 있는 정적 필드인가. .NET이 내놓은 정적 필드는 모두 읽기 전용이다.</summary>
    bool IsShared(Code code, int token)
    {
        if (!sharedAt.TryGetValue((code, token), out var known)) sharedAt[(code, token)] = known = IsShared(code, MetadataTokens.EntityHandle(token));
        return known;
    }

    bool IsShared(Code code, EntityHandle handle)
    {
        var reader = code.Reader;
        if (handle.Kind == HandleKind.FieldDefinition) return SharedFields.IsShared(reader, reader.GetFieldDefinition((FieldDefinitionHandle)handle), Find);
        if (handle.Kind != HandleKind.MemberReference) return true;
        var member = reader.GetMemberReference((MemberReferenceHandle)handle);
        if (ParentOf(reader, member) is not { } parent || Find(reader, parent) is not var (other, type)) return false;
        var name = reader.GetString(member.Name);
        foreach (var field in other.GetTypeDefinition(type).GetFields().Select(other.GetFieldDefinition))
            if (other.StringComparer.Equals(field.Name, name)) return SharedFields.IsShared(other, field, Find);
        // 기반 형식이 물려준 것이다. 찾아가지 않고 바뀐다고 본다.
        return true;
    }

    /// <summary>우리가 보는 어셈블리의 형식이면 그 정의.</summary>
    (MetadataReader Reader, TypeDefinitionHandle Type)? Find(MetadataReader reader, EntityHandle type)
    {
        if (type.Kind == HandleKind.TypeDefinition) return (reader, (TypeDefinitionHandle)type);
        return type.Kind == HandleKind.TypeReference && Codes.FirstOrDefault(c => c.Reader == reader) is { } code && Resolve(code, (TypeReferenceHandle)type) is { } found ? (found.Code.Reader, (TypeDefinitionHandle)found.Handle) : null;
    }

    /// <summary>시각이나 시간의 길이를 주고받는 메서드인가.</summary>
    static bool HasTime(MetadataReader reader, MemberReference member) => member.GetKind() == MemberReferenceKind.Method
        && Types(reader, reader.GetBlobBytes(member.Signature), Blob.Method).Any(t => t.Kind == HandleKind.TypeReference && reader.GetTypeReference((TypeReferenceHandle)t) is var type && reader.StringComparer.Equals(type.Namespace, "System")
            && reader.GetString(type.Name) is "TimeSpan" or "DateTime" or "DateTimeOffset" or "TimeProvider");

    /// <summary>우리가 보는 형식의 메서드를 가리키는 토큰마다, 불릴 수 있는 메서드와 닫히지 않았으면 까닭.</summary>
    readonly Dictionary<(Code, int), (string? Reason, List<Node> Found)> owned = [];

    /// <summary>
    /// 이름이 같은 메서드 전부. 서명까지 같은 것이 그 형식에 없으면 기반 형식의 것도 본다. 폴더의 패키지가 부르는 쪽을 빌드한 것보다 새 판이면, 부르던 메서드는 기반 클래스로 옮겨 가고 이름만 같은 것이 남아 있을 수 있다.
    /// </summary>
    string? Own(Code user, int token, Node type, List<Node> next)
    {
        if (!owned.TryGetValue((user, token), out var known))
        {
            List<Node> found = [];
            owned[(user, token)] = known = (Search(found), found);
        }

        next.AddRange(known.Found);
        return known.Reason;

        string? Search(List<Node> found)
        {
            var member = user.Reader.GetMemberReference((MemberReferenceHandle)MetadataTokens.EntityHandle(token));
            var (name, wanted) = (user.Reader.GetString(member.Name), user.Reader.GetBlobBytes(member.Signature));
            for (var at = type; ;)
            {
                var reader = at.Code.Reader;
                var definition = reader.GetTypeDefinition((TypeDefinitionHandle)at.Handle);
                var isFound = false;
                foreach (var handle in definition.GetMethods())
                {
                    var method = reader.GetMethodDefinition(handle);
                    if (!reader.StringComparer.Equals(method.Name, name)) continue;
                    found.Add(new(at.Code, handle));
                    isFound |= IsSame(user, wanted, at.Code, reader.GetBlobBytes(method.Signature));
                }

                if (isFound || definition.BaseType.IsNil) return null;
                if (NodeOf(at.Code, definition.BaseType) is { } above)
                {
                    at = above;
                    continue;
                }

                // .NET의 기반 형식이 물려준 멤버. 그 형식이 허락한 것이어야 한다.
                return Named(reader, definition.BaseType) is { Kind: HandleKind.TypeReference } framework && Closed.IsAllowed(reader, (TypeReferenceHandle)framework, name) ? null : "uses " + name + " of a base type that is not known";
            }
        }
    }

    /// <summary>두 어셈블리에 적힌 메서드의 서명이 같은가. 토큰은 어셈블리마다 달라 그것이 가리키는 형식으로 견준다.</summary>
    bool IsSame(Code code, byte[] signature, Code other, byte[] given)
    {
        List<Range> places = [], others = [];
        var (types, matched) = (Types(code.Reader, signature, Blob.Method, places), Types(other.Reader, given, Blob.Method, others));
        if (types.Count != matched.Count) return false;
        var (left, right) = (0, 0);
        for (var i = 0; i < types.Count; i++)
        {
            if (!signature.AsSpan(left..places[i].Start.Value).SequenceEqual(given.AsSpan(right..others[i].Start.Value)) || !IsSame(code, types[i], other, matched[i])) return false;
            (left, right) = (places[i].End.Value, others[i].End.Value);
        }

        return signature.AsSpan(left).SequenceEqual(given.AsSpan(right));
    }

    bool IsSame(Code code, EntityHandle type, Code other, EntityHandle given)
    {
        var (one, two) = (NodeOf(code, type), NodeOf(other, given));
        if (one is not null || two is not null) return one == two;
        // 우리가 보지 않는 것. .NET의 어셈블리들은 같은 형식을 서로 넘겨주므로(System.Runtime과 netstandard) 어느 어셈블리의 것인지는 따지지 않는다.
        return type.Kind == HandleKind.TypeReference && given.Kind == HandleKind.TypeReference && IdTypes.Instance.GetTypeFromReference(code.Reader, (TypeReferenceHandle)type, 0) == IdTypes.Instance.GetTypeFromReference(other.Reader, (TypeReferenceHandle)given, 0)
            && (AssemblyOf(code.Reader, type) == AssemblyOf(other.Reader, given) || (IsOfFramework(code, (TypeReferenceHandle)type) && IsOfFramework(other, (TypeReferenceHandle)given)));
    }

    /// <summary>참조한 형식이 든 어셈블리의 이름.</summary>
    static string? AssemblyOf(MetadataReader reader, EntityHandle type)
    {
        while (type.Kind == HandleKind.TypeReference) type = reader.GetTypeReference((TypeReferenceHandle)type).ResolutionScope;
        return type.Kind == HandleKind.AssemblyReference ? reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)type).Name) : null;
    }

    const string Lost = "uses a type that is not in the output folder";

    /// <summary>코드가 가리킨 형식. 우리가 보는 어셈블리의 것이면 따라간다. .NET의 형식은 이름만으로는 아무 일도 하지 않는다.</summary>
    string? Touch(Code code, EntityHandle type, List<Node> next)
    {
        switch (type.Kind)
        {
            case HandleKind.TypeDefinition:
                next.Add(new(code, type));
                return null;
            case HandleKind.TypeReference:
                if (Resolve(code, (TypeReferenceHandle)type) is { } found) next.Add(found);
                else if (IsLost(code, (TypeReferenceHandle)type)) return Lost;
                return null;
            case HandleKind.TypeSpecification:
                foreach (var inner in Types(code.Reader, code.Reader.GetBlobBytes(code.Reader.GetTypeSpecification((TypeSpecificationHandle)type).Signature), Blob.Type)) if (Touch(code, inner, next) is { } wrong) return wrong;
                return null;
            default:
                return null;
        }
    }

    Node? Resolve(Code code, TypeReferenceHandle handle)
    {
        if (resolved.TryGetValue((code, handle), out var before)) return before;
        var reader = code.Reader;
        var type = reader.GetTypeReference(handle);
        var (name, space, scope) = (reader.GetString(type.Name), reader.GetString(type.Namespace), type.ResolutionScope);
        while (scope.Kind == HandleKind.TypeReference)
        {
            var above = reader.GetTypeReference((TypeReferenceHandle)scope);
            (name, space, scope) = (reader.GetString(above.Name) + "+" + name, reader.GetString(above.Namespace), above.ResolutionScope);
        }

        Node? found = null;
        if (scope.Kind == HandleKind.AssemblyReference) found = Locate(reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)scope).Name), space.Length == 0 ? name : space + "." + name);
        return resolved[(code, handle)] = found;
    }

    /// <summary>그 이름의 어셈블리에 있거나, 거기서 다른 어셈블리로 옮겨 가며 넘긴다고 적어 둔 형식.</summary>
    Node? Locate(string assembly, string type)
    {
        HashSet<Code> met = [];
        while (Load(assembly) is { } code && met.Add(code))
        {
            if (code.Types.TryGetValue(type, out var definition)) return new(code, definition);
            var outer = type.IndexOf('+') is > 0 and var end ? type[..end] : type;
            if (!code.Moved.TryGetValue(outer, out var to)) return null;
            assembly = to;
        }

        return null;
    }

    /// <summary>.NET의 어셈블리에 있는 그 형식인가. 이름이 같은 사용자나 패키지의 형식은 아니다.</summary>
    bool IsOfFramework(Code code, EntityHandle type, string space, string name) => type.Kind == HandleKind.TypeReference && IsOfFramework(code, (TypeReferenceHandle)type)
        && code.Reader.GetTypeReference((TypeReferenceHandle)type) is { ResolutionScope.Kind: HandleKind.AssemblyReference } found && code.Reader.StringComparer.Equals(found.Name, name) && code.Reader.StringComparer.Equals(found.Namespace, space);

    bool IsOfFramework(Code code, TypeReferenceHandle type) => !IsTool(code.Reader, type) && Resolve(code, type) is null && !IsLost(code, type);

    /// <summary>
    /// 코드를 볼 수 없는 형식인가: 폴더에 있는 어셈블리를 가리키는데 거기 없거나(다른 곳으로 넘긴 형식), 어셈블리가 폴더에도 테스트 프레임워크에도 .NET에도 없다. 네임스페이스가 System이어도 .NET의 것이라고 보지 않는다.
    /// </summary>
    bool IsLost(Code code, TypeReferenceHandle handle)
    {
        EntityHandle scope = handle;
        while (scope.Kind == HandleKind.TypeReference) scope = code.Reader.GetTypeReference((TypeReferenceHandle)scope).ResolutionScope;
        if (scope.Kind != HandleKind.AssemblyReference) return true;
        var name = code.Reader.GetString(code.Reader.GetAssemblyReference((AssemblyReferenceHandle)scope).Name);
        return Load(name) is not null || (!tools.Contains(name) && !Definitions.Frameworks.Value.Contains(name));
    }

    /// <summary>서명 blob의 종류: 형식 하나, 필드, 제네릭 메서드의 형식 인자, 메서드, 속성.</summary>
    enum Blob
    {
        Type,
        Field,
        Arguments,
        Method,
        Property,
    }

    /// <summary>서명 안의 형식 토큰 전부. <paramref name="places"/>에는 그 자리를 적는다.</summary>
    static List<EntityHandle> Types(MetadataReader reader, byte[] blob, Blob kind, List<Range>? places = null)
    {
        List<EntityHandle> found = [];
        var at = kind == Blob.Type ? 0 : 1;
        if (kind == Blob.Method && (blob[0] & 0x10) != 0) StubBody.Number(blob, ref at);
        // 메서드와 속성은 인자 앞에 돌려주는 형식이 하나 있다.
        for (var left = kind is Blob.Type or Blob.Field ? 1 : StubBody.Number(blob, ref at) + (kind == Blob.Arguments ? 0 : 1); left > 0; left--) One();
        return found;

        void One()
        {
            switch (blob[at++])
            {
                case 0x0F or 0x10 or 0x1D or 0x45 or 0x41:
                    One();
                    break;
                case 0x11 or 0x12:
                    Token();
                    break;
                case 0x13 or 0x1E:
                    StubBody.Number(blob, ref at);
                    break;
                case 0x14:
                    One();
                    StubBody.Number(blob, ref at);
                    for (var pass = 0; pass < 2; pass++) for (var left = StubBody.Number(blob, ref at); left > 0; left--) StubBody.Number(blob, ref at);
                    break;
                case 0x15:
                    at++;
                    Token();
                    for (var left = StubBody.Number(blob, ref at); left > 0; left--) One();
                    break;
                case 0x1B:
                    var convention = blob[at++];
                    if ((convention & 0x10) != 0) StubBody.Number(blob, ref at);
                    for (var left = StubBody.Number(blob, ref at) + 1; left > 0; left--) One();
                    break;
                case 0x1F or 0x20:
                    Token();
                    One();
                    break;
            }
        }

        void Token()
        {
            var start = at;
            var coded = StubBody.Number(blob, ref at);
            places?.Add(start..at);
            var row = coded >> 2;
            found.Add((coded & 3) switch { 0 => MetadataTokens.TypeDefinitionHandle(row), 1 => MetadataTokens.TypeReferenceHandle(row), _ => MetadataTokens.TypeSpecificationHandle(row) });
        }
    }
}
