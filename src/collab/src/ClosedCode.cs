using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Proofmark.Cli;

/// <summary>
/// 시제품(성능): property 하나가 닿을 수 있는 코드가 모두 메모리 안의 일인가. 본문의 토큰을 따라가며 넉넉하게 잡는다.
/// <list type="bullet">
/// <item>부르거나 대리자로 만든 메서드. 다른 어셈블리의 것은 이름이 같은 것을 모두.</item>
/// <item>코드가 가리킨 형식마다 정적 생성자, 인자 없는 생성자, 가상 메서드 전부(기반 형식과 인터페이스의 것도). 누가 언제 부르는지는 따지지 않는다.</item>
/// <item>리플렉션, 네이티브, 함수 포인터, 목록에 없는 .NET의 멤버를 만나면 닫히지 않은 것이다.</item>
/// </list>
/// </summary>
internal sealed class ClosedCode(string folder, string app, IReadOnlySet<string>? products = null) : IDisposable
{
    sealed class Code(string name, PEReader pe)
    {
        public string Name => name;
        public PEReader Pe => pe;
        public MetadataReader Reader { get; } = pe.GetMetadataReader();
        public Dictionary<string, TypeDefinitionHandle> Types { get; } = [with(StringComparer.Ordinal)];
        public Dictionary<int, string?> Members { get; } = [];
    }

    readonly record struct Node(Code Code, EntityHandle Handle);

    readonly Dictionary<string, Code?> codes = [with(StringComparer.OrdinalIgnoreCase)];
    readonly HashSet<string> tools = [with(StringComparer.OrdinalIgnoreCase), .. TestTools.In(folder, app).Tools.Select(f => Path.GetFileNameWithoutExtension(f))];
    readonly Dictionary<Node, string?> known = [];

    /// <summary>본 것마다 곧장 가리키는 것과, 실행마다 달라지는 것을 곧장 쓰는가(L, T).</summary>
    readonly Dictionary<Node, (List<Node> Next, char? Varies)> seen = [];
    char? varies;

    public int Seen => known.Count;

    public void Dispose()
    {
        foreach (var code in codes.Values) code?.Pe.Dispose();
    }

    /// <summary>
    /// test 어셈블리의 [Proposition] 메서드마다 ID와, 닫히지 않은 까닭(닫혔으면 null)과, 닿을 수 있는 것의 종류. T는 제품이 아닌 코드가 시간을 알 수 있다, L은 어디서든 실행마다 달라지는 값에 닿는다.
    /// </summary>
    public List<(string Id, string? Reason, string Kinds, int Token)> Properties(string test)
    {
        var code = Load(test)!;
        var reader = code.Reader;
        List<(string, string?, string, int)> all = [];
        foreach (var handle in reader.MethodDefinitions)
        {
            var method = reader.GetMethodDefinition(handle);
            CustomAttributeHandle mark = method.GetCustomAttributes().FirstOrDefault(a => AttributeName(reader, a) is "PropositionAttribute");
            if (mark.IsNil) continue;
            var type = method.GetDeclaringType();
            // 메서드의 인자와 제네릭은 ID의 문법이 다르다. 그런 것은 바로 부르지도 않으므로 여기서 빼고, 엔진이 가장 조심스럽게 다룬다.
            if (GivenId(reader, mark) is not { } id)
            {
                if (method.GetGenericParameters().Count > 0 || method.GetParameters().Any(p => reader.GetParameter(p).SequenceNumber > 0)) continue;
                id = NameOf(reader, type) + "." + reader.GetString(method.Name);
            }
            var fixture = Plain(code, type, handle);
            var reason = fixture ?? Walk(new(code, handle)) ?? Walk(new(code, type));
            // C는 닫힌 것, D는 바로 불러도 되는 것이다. 닫히지 않은 것은 어디에 닿는지 다 알지 못하므로 늘 L이다.
            all.Add((id, reason, (fixture is null ? "D" : "") + (reason is null ? "C" + KindsOf(new(code, handle), new(code, type)) : IsTimed(new(code, handle), new(code, type)) ? "TL" : "L"), MetadataTokens.GetToken(handle)));
        }

        return all;
    }

    readonly Dictionary<Node, (List<Node> Next, bool Timed)> own = [];
    bool through, timely;

    /// <summary>
    /// 닫히지 않은 property의 테스트 쪽 코드가 시간을 알 수 있는가: .NET의 시계나 스레드를 쓰거나, 패키지에 시간의 길이나 시각을 넘기거나 받는다. 제품과 패키지의 본문은 보지 않는다. 드라이버가 안에서
    /// 시계를 쓴다고 그것을 쓰는 테스트가 시간을 아는 것은 아니다.
    /// </summary>
    bool IsTimed(params Node[] roots)
    {
        HashSet<Node> met = [.. roots];
        Stack<Node> left = new(roots);
        while (left.TryPop(out var node))
        {
            if (!IsOwn(node.Code.Name)) continue;
            var look = InOwn(node);
            if (look.Timed) return true;
            foreach (var to in look.Next) if (met.Add(to)) left.Push(to);
        }

        return false;
    }

    (List<Node> Next, bool Timed) InOwn(Node node)
    {
        if (own.TryGetValue(node, out var look)) return look;
        List<Node> next = [];
        (varies, through, timely) = (null, true, false);
        Look(node, next);
        through = false;
        return own[node] = (next, varies == 'T' || timely);
    }

    /// <summary>
    /// property마다 그 본문(과 거기서 부르는 테스트 코드)이 곧장 부르는 제품 메서드의 행. 엔진이 읽을 줄로 낸다(엔진의 Mutant). 정적 생성자와 픽스처만 부르는 것, 패키지만 부르는 것
    /// (모델 설정, 마이그레이션)은 없다. 가상 메서드는 이름이 같은 것을 모두 넣는다: 어느 것이 불릴지 여기서 알 수 없다.
    /// </summary>
    public List<string> Faces(string test)
    {
        var code = Load(test)!;
        List<string> lines = [];
        Dictionary<string, List<(string Name, int Row)>> overridable = [with(StringComparer.OrdinalIgnoreCase)];
        foreach (string product in (IEnumerable<string>?)products ?? [])
            if (Load(product) is { Reader: var reader })
            {
                lines.Add($"{reader.GetString(reader.GetAssemblyDefinition().Name)}\t={reader.MethodDefinitions.Count}");
                lines.Add($"{reader.GetString(reader.GetAssemblyDefinition().Name)}\t!{string.Join(',', reader.MethodDefinitions.Where(h => IsObject(reader, reader.GetBlobBytes(reader.GetMethodDefinition(h).Signature))).Select(h => MetadataTokens.GetRowNumber(h)))}");
                overridable[product] = [.. reader.MethodDefinitions.Where(h => (reader.GetMethodDefinition(h).Attributes & MethodAttributes.Virtual) != 0)
                    .Select(h => (reader.GetString(reader.GetMethodDefinition(h).Name) is var name ? name[(name.LastIndexOf('.') + 1)..] : "", MetadataTokens.GetRowNumber(h)))];
            }

        foreach (var handle in code.Reader.MethodDefinitions)
        {
            var method = code.Reader.GetMethodDefinition(handle);
            var mark = method.GetCustomAttributes().FirstOrDefault(a => AttributeName(code.Reader, a) is "PropositionAttribute");
            if (mark.IsNil) continue;
            // 인자나 제네릭이 있는 메서드의 ID는 여기서 모른다. 부르는 것은 모두의 것에 넣는다.
            var id = GivenId(code.Reader, mark) ?? (method.GetGenericParameters().Count > 0 || method.GetParameters().Any(p => code.Reader.GetParameter(p).SequenceNumber > 0) ? "?" + MetadataTokens.GetRowNumber(handle)
                : NameOf(code.Reader, method.GetDeclaringType()) + "." + code.Reader.GetString(method.Name));
            var (rows, names) = Direct(new(code, handle));
            foreach (var (product, some) in overridable)
                if (some.Where(v => names.Contains(v.Name)).Select(v => v.Row).ToList() is { Count: > 0 } more) (rows.TryGetValue(product, out var set) ? set : rows[product] = []).UnionWith(more);
            if (rows.Count == 0) lines.Add($"\t\t{id}");
            foreach (var (product, some) in rows) lines.Add($"{Load(product)!.Reader.GetString(Load(product)!.Reader.GetAssemblyDefinition().Name)}\t{string.Join(',', some.Order())}\t{id}");
        }

        return lines;
    }

    /// <summary>한 테스트 메서드에서 테스트 코드만 따라가며 닿는 제품 메서드와, 부르는 이름 전부.</summary>
    (Dictionary<string, HashSet<int>> Rows, HashSet<string> Names) Direct(Node root)
    {
        Dictionary<string, HashSet<int>> rows = [with(StringComparer.OrdinalIgnoreCase)];
        HashSet<string> names = [with(StringComparer.Ordinal)];
        HashSet<Node> met = [root];
        Stack<Node> left = new(met);
        while (left.TryPop(out var node))
        {
            var reader = node.Code.Reader;
            if (node.Handle.Kind != HandleKind.MethodDefinition)
            {
                if (!IsOwn(node.Code.Name) || node.Handle.Kind != HandleKind.TypeDefinition) continue;
                // 상태 기계만 따라간다. 람다의 형식에는 정적 생성자의 람다도 들어 있다.
                foreach (var step in reader.GetTypeDefinition((TypeDefinitionHandle)node.Handle).GetMethods())
                    if (reader.StringComparer.Equals(reader.GetMethodDefinition(step).Name, "MoveNext") && met.Add(new(node.Code, step))) left.Push(new(node.Code, step));
            }
            else if (IsOwn(node.Code.Name))
            {
                foreach (var to in InOwn(node).Next) if (met.Add(to)) left.Push(to);
                names.UnionWith(Called(node));
            }
            else if (products?.Contains(node.Code.Name) == true) (rows.TryGetValue(node.Code.Name, out var set) ? set : rows[node.Code.Name] = []).Add(MetadataTokens.GetRowNumber(node.Handle));
        }

        return (rows, names);
    }

    /// <summary>값이 아니라 물건을 돌려주는 서명인가: 서비스 모음, DB 문맥, 호스트. 그런 것이 비면 본문이 단언에 닿기 전에 예외로 끝나기 쉽다. 모음과 문자열은 빈 값이 있다.</summary>
    static bool IsObject(MetadataReader reader, byte[] blob)
    {
        var at = 1;
        if ((blob[0] & 0x10) != 0) StubBody.Number(blob, ref at);
        StubBody.Number(blob, ref at);
        return One();

        bool One()
        {
            while (blob[at] is 0x1F or 0x20)
            {
                at++;
                StubBody.Number(blob, ref at);
            }

            var kind = blob[at++];
            if (kind == 0x15)
            {
                kind = blob[at++];
                var (space, name) = Name();
                StubBody.Number(blob, ref at);
                return space == "System.Threading.Tasks" && name is "Task`1" or "ValueTask`1" ? One() : kind == 0x12 && !space.StartsWith("System.Collections", StringComparison.Ordinal);
            }

            return kind == 0x12 && Name() is var (at1, name1) && !at1.StartsWith("System.Collections", StringComparison.Ordinal) && !(at1 == "System.Threading.Tasks" && name1 == "Task");
        }

        (string Space, string Name) Name()
        {
            var coded = StubBody.Number(blob, ref at);
            if ((coded & 3) == 0 && reader.GetTypeDefinition(MetadataTokens.TypeDefinitionHandle(coded >> 2)) is var type) return (reader.GetString(type.Namespace), reader.GetString(type.Name));
            if ((coded & 3) == 1 && reader.GetTypeReference(MetadataTokens.TypeReferenceHandle(coded >> 2)) is var other) return (reader.GetString(other.Namespace), reader.GetString(other.Name));
            return ("", "");
        }
    }

    /// <summary>이 메서드가 부르는 메서드의 이름.</summary>
    static IEnumerable<string> Called(Node node)
    {
        var reader = node.Code.Reader;
        var method = reader.GetMethodDefinition((MethodDefinitionHandle)node.Handle);
        if (method.RelativeVirtualAddress == 0) yield break;
        var il = node.Code.Pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!;
        for (var at = 0; at < il.Length;)
        {
            var operation = il[at++] is 0xFE ? 0xFE00 | il[at++] : il[at - 1];
            if (operation is 0x28 or 0x6F or 0xFE06 or 0xFE07)
            {
                var handle = MetadataTokens.EntityHandle(BitConverter.ToInt32(il, at));
                if (handle.Kind == HandleKind.MethodSpecification) handle = reader.GetMethodSpecification((MethodSpecificationHandle)handle).Method;
                if (handle.Kind == HandleKind.MemberReference) yield return reader.GetString(reader.GetMemberReference((MemberReferenceHandle)handle).Name);
                else if (handle.Kind == HandleKind.MethodDefinition) yield return reader.GetString(reader.GetMethodDefinition((MethodDefinitionHandle)handle).Name);
            }

            at += operation == 0x45 ? 4 + 4 * BitConverter.ToInt32(il, at) : DiskProbe.OperandSize(operation);
        }
    }

    readonly HashSet<string> projects = [with(StringComparer.OrdinalIgnoreCase), app, .. ProductAssemblies.Projects(Path.Combine(folder, app + ".deps.json")).Select(f => Path.GetFileNameWithoutExtension(f))];

    /// <summary>테스트 쪽의 코드인가: 테스트 앱이나, 제품이 아닌 프로젝트.</summary>
    bool IsOwn(string name) => projects.Contains(name) && products?.Contains(name) != true;

    /// <summary>패키지의 것을 부르면서 시간을 주고받는가.</summary>
    static bool HasTime(MetadataReader reader, MemberReference member) => member.GetKind() == MemberReferenceKind.Method
        && Types(reader, reader.GetBlobBytes(member.Signature), method: true).Any(t => t.Kind == HandleKind.TypeReference && reader.GetTypeReference((TypeReferenceHandle)t) is var type && reader.StringComparer.Equals(type.Namespace, "System")
            && reader.GetString(type.Name) is "TimeSpan" or "DateTime" or "DateTimeOffset" or "TimeProvider");

    string KindsOf(params Node[] roots)
    {
        HashSet<Node> met = [.. roots];
        Stack<Node> left = new(roots);
        var (timed, lucky) = (false, false);
        while (left.TryPop(out var node))
        {
            var (next, one) = seen[node];
            if (one is not null)
            {
                lucky = true;
                timed |= one == 'T' && products?.Contains(node.Code.Name) != true;
            }

            foreach (var to in next) if (met.Add(to)) left.Push(to);
        }

        return (timed ? "T" : "") + (lucky ? "L" : "");
    }

    /// <summary>특성에 직접 적은 ID. 없으면 null이고, 읽지 못하는 모양이면 빈 문자열이라 어느 property와도 맞지 않는다.</summary>
    static string? GivenId(MetadataReader reader, CustomAttributeHandle handle)
    {
        var blob = reader.GetBlobReader(reader.GetCustomAttribute(handle).Value);
        if (blob.ReadUInt16() != 1) return "";
        string? id = null;
        for (var left = blob.ReadUInt16(); left > 0; left--)
        {
            // 이름 있는 인자: 속성(0x54), 문자열(0x0E), 이름, 값
            if ((blob.ReadByte(), blob.ReadByte()) is not (0x54, 0x0E)) return "";
            var name = blob.ReadSerializedString();
            var value = blob.ReadSerializedString();
            if (name == "Id") id = value;
        }

        return id;
    }

    static string? AttributeName(MetadataReader reader, CustomAttributeHandle handle) => TypeOf(reader, reader.GetCustomAttribute(handle).Constructor) is { IsNil: false } type
        ? type.Kind == HandleKind.TypeReference ? reader.GetString(reader.GetTypeReference((TypeReferenceHandle)type).Name) : type.Kind == HandleKind.TypeDefinition ? "+" + reader.GetString(reader.GetTypeDefinition((TypeDefinitionHandle)type).Name) : "?" : "?";

    static EntityHandle TypeOf(MetadataReader reader, EntityHandle constructor) => constructor.Kind == HandleKind.MemberReference ? reader.GetMemberReference((MemberReferenceHandle)constructor).Parent : reader.GetMethodDefinition((MethodDefinitionHandle)constructor).GetDeclaringType();

    /// <summary>테스트 프레임워크의 것인데 하는 일이 "이 메서드가 테스트다"뿐인 특성.</summary>
    static readonly HashSet<string> Markers = ["TestClassAttribute", "TestMethodAttribute", "TestCategoryAttribute", "FactAttribute", "TraitAttribute", "TestAttribute", "TestFixtureAttribute", "CategoryAttribute", "ParallelizeAttribute", "DoNotParallelizeAttribute",
        // 만들어진 코드와 어셈블리의 표시
        "ParallelizableAttribute", "LevelOfParallelismAttribute"];

    /// <summary>
    /// 직접 불러도 테스트 프레임워크가 부르는 것과 같은가. 이 어셈블리 전체에 픽스처가 없고(그 특성은 어디에 있든 이 테스트에 걸릴 수 있다), 형식은 인자 없는 생성자를 가지며 인터페이스와 다른 어셈블리의 기반 형식이 없다.
    /// </summary>
    string? Plain(Code code, TypeDefinitionHandle handle, MethodDefinitionHandle test)
    {
        var reader = code.Reader;
        if (!code.Members.TryGetValue(-1, out var fixture))
        {
            fixture = null;
            foreach (var a in reader.CustomAttributes)
            {
                var type = TypeOf(reader, reader.GetCustomAttribute(a).Constructor);
                // 사용자가 만든 특성은 프레임워크의 것을 물려받아 테스트를 감쌀 수 있다. 어느 것인지 가리지 않고 모두 뺀다.
                if (type.Kind == HandleKind.TypeDefinition)
                {
                    if (Bases(code, (TypeDefinitionHandle)type).Any(b => b is not "System.Attribute" and not "System.Object")) fixture ??= "has the attribute " + NameOf(reader, (TypeDefinitionHandle)type);
                    continue;
                }

                if (type.Kind != HandleKind.TypeReference) continue;
                var at = reader.GetTypeReference((TypeReferenceHandle)type);
                if (at.ResolutionScope.Kind != HandleKind.AssemblyReference) continue;
                var assembly = reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)at.ResolutionScope).Name);
                if (assembly != "Proofmark" && tools.Contains(assembly) && !Markers.Contains(reader.GetString(at.Name))) fixture ??= "has the attribute " + reader.GetString(at.Name);
            }

            code.Members[-1] = fixture;
        }

        if (fixture is not null) return fixture;
        var method = reader.GetMethodDefinition(test);
        if (method.GetParameters().Any(p => reader.GetParameter(p).SequenceNumber > 0)) return "takes arguments";
        for (var at = handle; ;)
        {
            var type = reader.GetTypeDefinition(at);
            if (type.GetInterfaceImplementations().Count > 0) return "has a test class with an interface";
            if (type.GetGenericParameters().Count > 0) return "has a generic test class";
            // 프레임워크가 채워 넣는 속성(TestContext)
            foreach (var p in type.GetProperties())
                if (Types(reader, reader.GetBlobBytes(reader.GetPropertyDefinition(p).Signature), property: true).Any(t => IsTool(reader, t))) return "has a member of the test framework's type";
            if (type.BaseType.Kind == HandleKind.TypeDefinition) at = (TypeDefinitionHandle)type.BaseType;
            else if (type.BaseType.Kind == HandleKind.TypeReference && reader.GetTypeReference((TypeReferenceHandle)type.BaseType) is var above && reader.GetString(above.Name) == "Object") break;
            else return "has a test class with a base type from another assembly";
        }

        return reader.GetTypeDefinition(handle).GetMethods().Any(m => reader.GetMethodDefinition(m) is var made && reader.StringComparer.Equals(made.Name, ".ctor") && made.GetParameters().Count == 0) ? null : "has a test class without a constructor that takes no arguments";
    }

    bool IsTool(MetadataReader reader, EntityHandle type) => type.Kind == HandleKind.TypeReference && reader.GetTypeReference((TypeReferenceHandle)type) is { ResolutionScope.Kind: HandleKind.AssemblyReference } at
        && reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)at.ResolutionScope).Name) is not "Proofmark" and var name && tools.Contains(name);

    IEnumerable<string> Bases(Code code, TypeDefinitionHandle handle)
    {
        var reader = code.Reader;
        for (EntityHandle at = handle; at.Kind == HandleKind.TypeDefinition && !at.IsNil;)
        {
            var type = reader.GetTypeDefinition((TypeDefinitionHandle)at);
            foreach (var i in type.GetInterfaceImplementations()) yield return "interface";
            at = type.BaseType;
            if (!at.IsNil) yield return at.Kind == HandleKind.TypeDefinition ? "System.Object" : at.Kind == HandleKind.TypeReference ? reader.GetString(reader.GetTypeReference((TypeReferenceHandle)at).Namespace) + "." + reader.GetString(reader.GetTypeReference((TypeReferenceHandle)at).Name) : "?";
        }
    }

    static string NameOf(MetadataReader reader, TypeDefinitionHandle handle)
    {
        var type = reader.GetTypeDefinition(handle);
        if (type.GetDeclaringType() is { IsNil: false } outer) return NameOf(reader, outer) + "+" + reader.GetString(type.Name);
        return (type.Namespace.IsNil ? "" : reader.GetString(type.Namespace) + ".") + reader.GetString(type.Name);
    }

    Code? Load(string name)
    {
        if (codes.TryGetValue(name, out var code)) return code;
        var file = Path.Combine(folder, name + ".dll");
        if (tools.Contains(name) || !File.Exists(file)) return codes[name] = null;
        var pe = new PEReader(new MemoryStream(File.ReadAllBytes(file), writable: false));
        if (!pe.HasMetadata) return codes[name] = null;
        code = new(name, pe);
        foreach (var type in code.Reader.TypeDefinitions) code.Types.TryAdd(NameOf(code.Reader, type), type);
        return codes[name] = code;
    }

    /// <summary>깊이 우선으로 따라간다. 닫히지 않은 것을 만나면 거기까지 온 길의 것이 모두 닫히지 않은 것이다.</summary>
    string? Walk(Node root)
    {
        if (known.TryGetValue(root, out var before)) return before;
        List<(Node Node, List<Node> Next, int At)> path = [];
        // 다 본 것은 닫혔다고 적어 둔다. 고리는 뿌리까지 다 본 뒤에야 확실하므로, 닫히지 않은 것을 만나면 이번에 본 것을 지운다.
        List<Node> now = [];
        string? reason = null;
        void Enter(Node node)
        {
            known[node] = null;
            now.Add(node);
            List<Node> next = [];
            varies = null;
            reason = Look(node, next);
            seen[node] = (next, varies);
            path.Add((node, next, 0));
        }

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
    }

    /// <summary>한 메서드나 형식이 곧장 가리키는 것. 닫히지 않은 것이면 까닭을 돌려준다.</summary>
    string? Look(Node node, List<Node> next)
    {
        var (code, reader) = (node.Code, node.Code.Reader);
        if (node.Handle.Kind == HandleKind.TypeDefinition)
        {
            var type = reader.GetTypeDefinition((TypeDefinitionHandle)node.Handle);
            foreach (var handle in type.GetMethods())
            {
                var one = reader.GetMethodDefinition(handle);
                if ((one.Attributes & MethodAttributes.Virtual) != 0 || reader.StringComparer.Equals(one.Name, ".cctor") || (reader.StringComparer.Equals(one.Name, ".ctor") && one.GetParameters().Count == 0)) next.Add(new(code, handle));
            }

            foreach (var above in type.GetInterfaceImplementations().Select(i => reader.GetInterfaceImplementation(i).Interface).Append(type.BaseType))
                if (!above.IsNil && Touch(code, above, next) is { } wrong) return wrong;
            // 종료자는 언제 돌지 모른다.
            if (type.GetMethods().Any(m => reader.StringComparer.Equals(reader.GetMethodDefinition(m).Name, "Finalize"))) varies = 'T';
            // 그 어셈블리의 모듈 초기화도 돈다.
            if (reader.GetTypeDefinition(MetadataTokens.TypeDefinitionHandle(1)).GetMethods().Count > 0 && node.Handle != (EntityHandle)MetadataTokens.TypeDefinitionHandle(1)) next.Add(new(code, MetadataTokens.TypeDefinitionHandle(1)));
            return null;
        }

        var method = reader.GetMethodDefinition((MethodDefinitionHandle)node.Handle);
        var owner = method.GetDeclaringType();
        next.Add(new(code, owner));
        if ((method.Attributes & MethodAttributes.Abstract) != 0) return null;
        string Here() => " in " + NameOf(reader, owner) + "." + reader.GetString(method.Name);
        if (method.RelativeVirtualAddress == 0) return (method.ImplAttributes & MethodImplAttributes.CodeTypeMask) == MethodImplAttributes.Runtime ? null : "has no IL body" + Here();
        if ((method.ImplAttributes & MethodImplAttributes.CodeTypeMask) != MethodImplAttributes.IL) return "has native code" + Here();
        var body = code.Pe.GetMethodBody(method.RelativeVirtualAddress);
        var il = body.GetILBytes()!;
        var hashes = reader.StringComparer.Equals(method.Name, "GetHashCode");
        for (var at = 0; at < il.Length;)
        {
            var operation = il[at++] is 0xFE ? 0xFE00 | il[at++] : il[at - 1];
            if (operation == 0x29) return "calls through a function pointer" + Here();
            // 비우지 않은 스택의 메모리
            if (operation == 0xFE0F && !body.LocalVariablesInitialized) varies ??= 'L';
            if (IsToken(operation))
            {
                var token = BitConverter.ToInt32(il, at);
                if (Follow(code, token, next) is { } wrong && !through) return wrong + Here();
                if (varies != 'T' && Varies(code, token, hashes) is { } one) varies = one;
            }

            at += operation == 0x45 ? 4 + 4 * BitConverter.ToInt32(il, at) : DiskProbe.OperandSize(operation);
        }

        return null;
    }

    static bool IsToken(int operation) => operation is 0x27 or 0x28 or >= 0x6F and <= 0x71 or 0x73 or 0x74 or 0x75 or 0x79 or >= 0x7B and <= 0x81 or 0x8C or 0x8D or 0x8F or >= 0xA3 and <= 0xA5 or 0xC2 or 0xC6 or 0xD0 or 0xFE06 or 0xFE07 or 0xFE15 or 0xFE16 or 0xFE1C;

    string? Follow(Code code, int token, List<Node> next)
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
                foreach (var type in Types(reader, reader.GetBlobBytes(made.Signature), generic: true)) if (Touch(code, type, next) is { } bad) return bad;
                return Follow(code, MetadataTokens.GetToken(made.Method), next);
            case HandleKind.MemberReference:
                var member = reader.GetMemberReference((MemberReferenceHandle)handle);
                var parent = member.Parent;
                if (parent.Kind == HandleKind.MethodDefinition) return Follow(code, MetadataTokens.GetToken(parent), next);
                if (Touch(code, parent, next) is { } wrong) return wrong;
                if (parent.Kind == HandleKind.TypeSpecification)
                {
                    var blob = reader.GetBlobBytes(reader.GetTypeSpecification((TypeSpecificationHandle)parent).Signature);
                    // 배열과 형식 매개 변수의 멤버는 런타임의 것이다.
                    if (blob[0] != 0x15) return null;
                    parent = StubBody.Named(blob.AsSpan(2));
                }

                var name = reader.GetString(member.Name);
                if (parent.Kind == HandleKind.TypeDefinition) return Own(new(code, parent), name, next);
                if (parent.Kind != HandleKind.TypeReference) return "refers to " + name + " in a way that is not known";
                if (Resolve(code, (TypeReferenceHandle)parent) is { } found)
                {
                    if (through && !timely && !projects.Contains(found.Code.Name)) timely = HasTime(reader, member);
                    return member.GetKind() == MemberReferenceKind.Field ? null : Own(found, name, next);
                }

                return code.Members.TryGetValue(token, out var verdict) ? verdict : code.Members[token] = Closed.OfFramework(reader, member, (TypeReferenceHandle)parent, tools);
            default:
                return "refers to " + handle.Kind;
        }
    }

    readonly Dictionary<(Code, int, bool), char?> kinds = [];

    char? Varies(Code code, int token, bool hashes)
    {
        if (kinds.TryGetValue((code, token, hashes), out var before)) return before;
        var reader = code.Reader;
        var handle = MetadataTokens.EntityHandle(token);
        if (handle.Kind == HandleKind.MethodSpecification) handle = reader.GetMethodSpecification((MethodSpecificationHandle)handle).Method;
        char? kind = null;
        if (handle.Kind == HandleKind.MemberReference)
        {
            var member = reader.GetMemberReference((MemberReferenceHandle)handle);
            var parent = member.Parent;
            if (parent.Kind == HandleKind.TypeSpecification && reader.GetBlobBytes(reader.GetTypeSpecification((TypeSpecificationHandle)parent).Signature) is [0x15, ..] blob) parent = StubBody.Named(blob.AsSpan(2));
            if (parent.Kind == HandleKind.TypeReference && Resolve(code, (TypeReferenceHandle)parent) is null) kind = Closed.Varies(reader, member, (TypeReferenceHandle)parent, hashes);
        }

        return kinds[(code, token, hashes)] = kind;
    }

    /// <summary>이름이 같은 메서드 전부. 그 형식에 없으면 기반 형식의 것이다.</summary>
    string? Own(Node type, string name, List<Node> next)
    {
        for (var at = type; ;)
        {
            var reader = at.Code.Reader;
            var definition = reader.GetTypeDefinition((TypeDefinitionHandle)at.Handle);
            List<Node> same = [.. definition.GetMethods().Where(m => reader.StringComparer.Equals(reader.GetMethodDefinition(m).Name, name)).Select(m => new Node(at.Code, m))];
            if (same.Count > 0)
            {
                next.AddRange(same);
                return null;
            }

            if (definition.GetFields().Any(f => reader.StringComparer.Equals(reader.GetFieldDefinition(f).Name, name))) return null;
            var above = definition.BaseType;
            if (above.IsNil) return null;
            if (above.Kind == HandleKind.TypeSpecification) above = StubBody.Named(reader.GetBlobBytes(reader.GetTypeSpecification((TypeSpecificationHandle)above).Signature).AsSpan(2));
            if (above.Kind == HandleKind.TypeDefinition) at = new(at.Code, above);
            else if (above.Kind == HandleKind.TypeReference && Resolve(at.Code, (TypeReferenceHandle)above) is { } found) at = found;
            // .NET의 기반 형식이 물려준 멤버. 그 형식이 허락한 것이어야 한다.
            else return above.Kind == HandleKind.TypeReference && Closed.IsAllowed(reader, (TypeReferenceHandle)above, name) ? null : "uses " + name + " of a base type that is not known";
        }
    }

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
                else if (IsLost(code, (TypeReferenceHandle)type)) return "uses a type that is not in the output folder";
                return null;
            case HandleKind.TypeSpecification:
                foreach (var inner in Types(code.Reader, code.Reader.GetBlobBytes(code.Reader.GetTypeSpecification((TypeSpecificationHandle)type).Signature))) if (Touch(code, inner, next) is { } wrong) return wrong;
                return null;
            default:
                return null;
        }
    }

    readonly Dictionary<(Code, TypeReferenceHandle), Node?> resolved = [];

    Node? Resolve(Code code, TypeReferenceHandle handle)
    {
        if (resolved.TryGetValue((code, handle), out var before)) return before;
        var reader = code.Reader;
        var type = reader.GetTypeReference(handle);
        var name = reader.GetString(type.Name);
        EntityHandle scope = type.ResolutionScope;
        var space = type.Namespace.IsNil ? "" : reader.GetString(type.Namespace);
        while (scope.Kind == HandleKind.TypeReference)
        {
            var above = reader.GetTypeReference((TypeReferenceHandle)scope);
            name = reader.GetString(above.Name) + "+" + name;
            space = above.Namespace.IsNil ? "" : reader.GetString(above.Namespace);
            scope = above.ResolutionScope;
        }

        Node? found = null;
        if (scope.Kind == HandleKind.AssemblyReference && Load(reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)scope).Name)) is { } other && other.Types.TryGetValue(space.Length == 0 ? name : space + "." + name, out var definition)) found = new(other, definition);
        return resolved[(code, handle)] = found;
    }

    /// <summary>폴더에 있는 어셈블리를 가리키는데 그 형식을 찾지 못했다(다른 곳으로 넘긴 형식).</summary>
    bool IsLost(Code code, TypeReferenceHandle handle)
    {
        EntityHandle scope = handle;
        while (scope.Kind == HandleKind.TypeReference) scope = code.Reader.GetTypeReference((TypeReferenceHandle)scope).ResolutionScope;
        return scope.Kind != HandleKind.AssemblyReference || Load(code.Reader.GetString(code.Reader.GetAssemblyReference((AssemblyReferenceHandle)scope).Name)) is not null;
    }

    /// <summary>서명 안의 형식 토큰 전부.</summary>
    static List<EntityHandle> Types(MetadataReader reader, byte[] blob, bool generic = false, bool property = false, bool method = false)
    {
        List<EntityHandle> found = [];
        var at = 0;
        if (generic)
        {
            at = 1;
            for (var left = StubBody.Number(blob, ref at); left > 0; left--) One();
        }
        else if (method)
        {
            at = 1;
            if ((blob[0] & 0x10) != 0) StubBody.Number(blob, ref at);
            for (var left = StubBody.Number(blob, ref at) + 1; left > 0; left--) One();
        }
        else if (property)
        {
            at = 1;
            for (var left = StubBody.Number(blob, ref at) + 1; left > 0; left--) One();
        }
        else One();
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
            var coded = StubBody.Number(blob, ref at);
            var row = coded >> 2;
            found.Add((coded & 3) switch { 0 => MetadataTokens.TypeDefinitionHandle(row), 1 => MetadataTokens.TypeReferenceHandle(row), _ => MetadataTokens.TypeSpecificationHandle(row) });
        }
    }

    public static int Show(IReadOnlyList<string> args, TextWriter stdout)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        using var code = new ClosedCode(args[1], args[2]);
        var all = code.Properties(args[2]);
        var took = clock.ElapsedMilliseconds;
        stdout.Write($"{args[2]}: {all.Count(p => p.Reason is null)} of {all.Count} closed ({took} ms, {code.Seen} methods and types)\n");
        foreach (var group in all.Where(p => p.Reason is null).GroupBy(p => p.Kinds)) stdout.Write($"  kind '{group.Key}' {group.Count()}: {string.Join(' ', group.Take(60).Select(p => p.Id[(p.Id.LastIndexOf('.') + 1)..]))}\n");
        foreach (var group in all.Where(p => p.Reason is not null).GroupBy(p => p.Reason).OrderByDescending(g => g.Count())) stdout.Write($"  {group.Count()} {group.Key} ({group.First().Id})\n");
        return 0;
    }
}
