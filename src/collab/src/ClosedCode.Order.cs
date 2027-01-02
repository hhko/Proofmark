using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

namespace Proofmark.Cli;

/// <summary>
/// property가 일이 끝나는 차례를 볼 수 있는가(Q674). 틀린 코드는 원래 코드보다 먼저 끝난다. 그래서 "아직 끝나지 않았다"나 "이것이 먼저 끝난다"만 보는 property는 제품의 답을 보지 않고도 틀린 코드에서 단언으로 떨어진다.
/// <list type="bullet">
/// <item>테스트 쪽의 코드가 얻은 작업을 모두 그 자리에서 기다리거나 그대로 돌려주면, 테스트와 함께 도는 것이 없어 차례를 볼 수 없다. 담아 두거나 버리거나 .NET과 패키지에 넘기면 볼 수 있다고 본다.
/// 그래서 작업을 여럿 모아 기다리는(Task.WhenAll) 맞는 property도 고르지 않는다. 작업을 내는 대리자를 제품에 넘기는 것은 괜찮다: 그것을 부를 제품의 메서드도 틀린 코드에서는 아무것도 부르지 않는다.</item>
/// <item>제품의 생성자와 정적 생성자는 틀린 코드에서도 원래대로 돈다. 거기서 띄운 제품의 일은 함께 틀려지지만(Q613), 때가 되면 저절로 취소되는 토큰은 .NET의 것이라 그대로다. 그것이 취소됐는지는 그 뒤에 부르는 것이 얼마나 걸리는지로 드러난다.</item>
/// </list>
/// </summary>
internal sealed partial class ClosedCode
{
    /// <summary>본 메서드마다, 차례를 볼 수 있는 자리(테스트 쪽)와 때가 되면 취소되는 토큰을 만드는 자리(제품의 생성자). 없으면 null이다.</summary>
    readonly Dictionary<Node, string?> kept = [], timed = [];

    readonly Dictionary<Node, bool> awaitable = [];

    /// <summary>테스트 쪽의 코드가 차례를 볼 수 있는 까닭 하나.</summary>
    string? OrderIn(Node[] roots)
    {
        List<Node> tests = [.. Reached(roots, node => IsOwn(node.Code) && !IsModule(node) ? InOwn(node).Next : [])];
        foreach (var node in tests.Where(node => IsOwn(node.Code) && node.Handle.Kind == HandleKind.MethodDefinition))
            if ((kept.TryGetValue(node, out var before) ? before : kept[node] = new Body(this, node).Keeps()) is { } why) return why;
        foreach (var node in Reached([.. Constructors(tests)], Built))
            if ((timed.TryGetValue(node, out var before) ? before : timed[node] = TimedIn(node)) is { } why) return why;
        return null;
    }

    /// <summary>닿은 것 가운데 제품의 생성자, 그리고 형식에 닿으면 도는 정적 생성자. 틀린 코드에서도 원래대로 돈다.</summary>
    IEnumerable<Node> Constructors(IEnumerable<Node> nodes) =>
        nodes.Where(node => products.Contains(node.Code.Name)).SelectMany(static node => node.Handle.Kind == HandleKind.TypeDefinition ? Methods(node, ".cctor") : NameIn(node) == ".ctor" ? [node] : []);

    /// <summary>생성자가 부르는 다른 생성자. 생성자가 부르는 다른 메서드는 틀린 코드에서 돌지 않는다.</summary>
    List<Node> Built(Node constructor)
    {
        List<Node> named = [];
        foreach (var (_, token) in Tokens(constructor)) Follow(constructor.Code, token, named, Scan.Own);
        return [.. Constructors(named)];
    }

    /// <summary>생성자가 때가 되면 저절로 취소되는 토큰을 만드는 자리.</summary>
    static string? TimedIn(Node constructor)
    {
        var reader = constructor.Code.Reader;
        foreach (var (_, token) in Tokens(constructor))
            if (MetadataTokens.EntityHandle(token) is { Kind: HandleKind.MemberReference } called && reader.GetMemberReference((MemberReferenceHandle)called) is { Parent.Kind: HandleKind.TypeReference } member && Closed.CancelsLater(reader, member))
                return $"{Body.Sees}it uses {MemberOf(reader, token)} in {PlaceOf(reader, (MethodDefinitionHandle)constructor.Handle)}";
        return null;
    }

    static bool IsModule(Node node) => node.Handle == (EntityHandle)MetadataTokens.TypeDefinitionHandle(1);

    static string NameIn(Node method) => method.Code.Reader.GetString(method.Code.Reader.GetMethodDefinition((MethodDefinitionHandle)method.Handle).Name);

    static IEnumerable<Node> Methods(Node type, params string[] names) =>
        type.Code.Reader.GetTypeDefinition((TypeDefinitionHandle)type.Handle).GetMethods().Select(method => new Node(type.Code, method)).Where(method => names.Contains(NameIn(method)));

    /// <summary>서명 속의 형식. 제네릭 매개 변수는 부르는 곳의 인자로 바꾼 것이다. <paramref name="IsAwaitable"/>은 GetAwaiter를 가진, .NET의 것이 아닌 형식이다. <paramref name="Home"/>은 우리가 보는 어셈블리의 형식이면 그 정의다.</summary>
    sealed record Shape(string Name, ImmutableArray<Shape> Args, bool IsAwaitable = false, Node? Home = null, bool IsStruct = false)
    {
        const string Compiler = "System.Runtime.CompilerServices.";

        public bool IsTask => IsAwaitable || Name is "System.Threading.Tasks.Task" or "System.Threading.Tasks.Task`1" or "System.Threading.Tasks.ValueTask" or "System.Threading.Tasks.ValueTask`1"
            || (Name.StartsWith(Compiler + "Configured", StringComparison.Ordinal) && Name.EndsWith(Name.Contains('`') ? "Awaitable`1" : "Awaitable", StringComparison.Ordinal));

        public bool IsAwaiter => Name.StartsWith(Compiler, StringComparison.Ordinal) && Name.Contains("Awaiter", StringComparison.Ordinal);

        /// <summary>컴파일러가 만든 형식이나, 컴파일러가 만든 코드가 부르는 형식인가. 사용자가 쓴 부름이 아니다.</summary>
        public bool IsOfCompiler => Name.StartsWith(Compiler, StringComparison.Ordinal) || Name[(Name.LastIndexOf('.') + 1)..].StartsWith('<');

        public bool IsDelegate => Name.StartsWith("System.Func`", StringComparison.Ordinal) || Name.StartsWith("System.Action`", StringComparison.Ordinal);

        public bool HasTask => IsTask || IsAwaiter || Args.Any(static inner => inner.HasTask);
    }

    /// <summary>제네릭 매개 변수에 들어갈 것: 형식의 것과 메서드의 것.</summary>
    readonly record struct Scope(ImmutableArray<Shape> Type, ImmutableArray<Shape> Method);

    sealed class Shapes(ClosedCode all, Code code) : ISignatureTypeProvider<Shape, Scope>
    {
        static Shape Named(string name, bool isStruct = false) => new(name, [], IsStruct: isStruct);

        bool IsAwaitable(Node type) => all.awaitable.TryGetValue(type, out var before) ? before : all.awaitable[type] = Methods(type, "GetAwaiter").Any();

        public Shape GetPrimitiveType(PrimitiveTypeCode typeCode) => Named(typeCode.ToString(), typeCode is not (PrimitiveTypeCode.String or PrimitiveTypeCode.Object or PrimitiveTypeCode.Void));

        public Shape GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => new(NameOf(reader, handle), [], IsAwaitable(new(code, handle)), new(code, handle), rawTypeKind == 0x11);

        public Shape GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => all.Resolve(code, handle) is var found && new Shape(IdTypes.Instance.GetTypeFromReference(reader, handle, 0), [], found is { } ours && IsAwaitable(ours), found, rawTypeKind == 0x11) is var shape ? shape : throw new InvalidOperationException();

        public Shape GetTypeFromSpecification(MetadataReader reader, Scope genericContext, TypeSpecificationHandle handle, byte rawTypeKind) => reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);

        public Shape GetGenericInstantiation(Shape genericType, ImmutableArray<Shape> typeArguments) => genericType with { Args = typeArguments };

        public Shape GetGenericTypeParameter(Scope genericContext, int index) => index < genericContext.Type.Length ? genericContext.Type[index] : Named("!" + index);

        public Shape GetGenericMethodParameter(Scope genericContext, int index) => index < genericContext.Method.Length ? genericContext.Method[index] : Named("!!" + index);

        public Shape GetSZArrayType(Shape elementType) => new("[]", [elementType]);

        public Shape GetArrayType(Shape elementType, ArrayShape shape) => new("[,]", [elementType]);

        public Shape GetByReferenceType(Shape elementType) => new("&", [elementType]);

        public Shape GetPointerType(Shape elementType) => new("*", [elementType]);

        public Shape GetPinnedType(Shape elementType) => elementType;

        public Shape GetModifiedType(Shape modifier, Shape unmodifiedType, bool isRequired) => unmodifiedType;

        public Shape GetFunctionPointerType(MethodSignature<Shape> signature) => Named("*()");
    }

    /// <summary>누구의 멤버인가. 단언과 property의 엔진은 <see cref="Tool"/>이고, 받은 본문을 부르면 끝까지 기다린다. .NET과 다른 패키지의 것은 <see cref="Other"/>다.</summary>
    enum Owner
    {
        Test,
        Product,
        Tool,
        Other,
    }

    /// <summary>부르는 멤버 하나. <paramref name="Gives"/>는 돌려주는 것이고 생성자면 만든 것이다. <paramref name="Given"/>은 형식 인자다.</summary>
    sealed record Callee(Shape Parent, string Name, Shape Gives, ImmutableArray<Shape> Takes, ImmutableArray<Shape> Given, Owner Owner)
    {
        /// <summary>작업이나 작업을 내는 대리자를, 언제 어떤 차례로 기다리는지 여기서 알 수 없는 곳에 넘기는가. 테스트 쪽의 제네릭 코드는 형식 인자가 작업이면 작업인 줄 모르고 다룬다.</summary>
        public bool TakesTask => Owner is Owner.Test or Owner.Other && !Parent.IsOfCompiler && !(Parent.IsDelegate && Name is ".ctor" or "Invoke")
            && (Owner == Owner.Other ? Takes : []).Concat(Given).Concat(Parent.IsTask ? [] : Parent.Args).Any(static type => type.HasTask);
    }

    /// <summary>명령 하나. <paramref name="To"/>는 다른 일을 하지 않고 늘 뛰는 명령이 가는 자리다.</summary>
    readonly record struct Step(int At, int Operation, int Value, int To);

    /// <summary>메서드 하나의 명령을 차례로 보며, 얻은 작업을 그 자리에서 기다리는지 안다.</summary>
    sealed partial class Body
    {
        public const string Sees = "can see time or order: ";

        readonly ClosedCode all;
        readonly Code code;
        readonly MetadataReader reader;
        readonly MethodDefinitionHandle handle;
        readonly Shapes shapes;
        readonly List<Step> steps = [];
        readonly Dictionary<int, int> index = [];
        readonly ImmutableArray<Shape> locals = [];
        readonly MethodSignature<Shape> own;

        public Body(ClosedCode all, Node node)
        {
            (this.all, code, reader, handle, shapes) = (all, node.Code, node.Code.Reader, (MethodDefinitionHandle)node.Handle, new(all, node.Code));
            var method = reader.GetMethodDefinition(handle);
            own = method.DecodeSignature(shapes, new([], []));
            // 본문이 없으면 볼 것도 없다.
            if (method.RelativeVirtualAddress == 0) return;
            var body = code.Pe.GetMethodBody(method.RelativeVirtualAddress);
            if (!body.LocalSignature.IsNil) locals = reader.GetStandaloneSignature(body.LocalSignature).DecodeLocalSignature(shapes, new([], []));
            var il = body.GetILBytes()!;
            for (var at = 0; at < il.Length;)
            {
                var start = at;
                var operation = il[at++] is 0xFE ? 0xFE00 | il[at++] : il[at - 1];
                var size = SizeOf(il, at, operation);
                var value = size switch { 1 => il[at], 2 => BitConverter.ToUInt16(il, at), 4 => BitConverter.ToInt32(il, at), _ => 0 };
                at += size;
                index[start] = steps.Count;
                // br.s, leave.s, br, leave
                var to = operation is 0x2B or 0xDE ? at + (sbyte)value : operation is 0x38 or 0xDD ? at + value : -1;
                // finally를 거쳐 나가면 곧장 가는 것이 아니다.
                if (body.ExceptionRegions.Any(region => region.Kind == ExceptionRegionKind.Finally && Holds(region, start) && !Holds(region, to))) to = -1;
                steps.Add(new(start, operation, value, to));
            }

            static bool Holds(ExceptionRegion region, int at) => at >= region.TryOffset && at < region.TryOffset + region.TryLength;
        }

        string Place => PlaceOf(reader, handle);

        /// <summary>테스트 쪽의 메서드가 차례를 볼 수 있는 자리.</summary>
        public string? Keeps()
        {
            for (var at = 0; at < steps.Count; at++)
            {
                if (CalleeAt(at) is { } called)
                {
                    if (called.Parent.Name == "System.Runtime.CompilerServices.AsyncVoidMethodBuilder") return $"{Sees}{Place} is async void, so nothing can wait for it";
                    if (called.Parent.IsAwaiter && !(called.Name == "GetResult" || IsAsked(at))) return $"{Sees}it uses {Named(at)} in {Place}";
                    if (called.TakesTask) return $"{Sees}it passes a task to {Named(at)} in {Place}";
                    if (IsRun(at) && called.Gives.IsTask && !IsAwaited(at + 1)) return $"{Sees}it does not await {Named(at)} at once in {Place}";
                }
                else if (IsStoredTask(at) && !IsAwaited(at + 1)) return $"{Sees}it uses a stored task in {Place}";
            }

            return null;
        }

        // call, callvirt, newobj. ldftn과 ldvirtftn은 부르지 않는다.
        bool IsRun(int at) => steps[at].Operation is 0x28 or 0x6F or 0x73;

        /// <summary>스택에 올린 것이 담아 둔 작업인가: 지역 변수, 인자, 필드. 그 주소도 그렇다.</summary>
        bool IsStoredTask(int at)
        {
            if (Local(at) is { IsLoad: true } local) return locals[local.Index].IsTask;
            var (_, operation, value, _) = steps[at];
            // ldarg.0 ~ ldarg.3, ldarg.s, ldarga.s, ldarg, ldarga
            var argument = operation switch { >= 0x02 and <= 0x05 => operation - 0x02, 0x0E or 0x0F or 0xFE09 or 0xFE0A => value, _ => -1 };
            if (own.Header.IsInstance) argument--;
            if (argument >= 0) return own.ParameterTypes[argument].IsTask;
            // ldfld, ldflda, ldsfld, ldsflda
            return operation is 0x7B or 0x7C or 0x7E or 0x7F && FieldOf(value) is { IsTask: true };
        }

        /// <summary>작업이나 그 주소가 스택의 맨 위에 있을 때, 다음에 하는 일이 끝날 때까지 기다리는 것이거나 그대로 돌려주는 것인가.</summary>
        bool IsAwaited(int at)
        {
            while (true)
            {
                at = Skip(at);
                if (at >= steps.Count) return false;
                var operation = steps[at].Operation;
                if (operation == 0x2A) return own.ReturnType.IsTask;
                // initobj: 비어 있는 ValueTask를 만든다.
                if (operation == 0xFE15) return true;
                if (Local(at) is { IsLoad: false })
                {
                    if (Reloaded(at) is not { } next) return false;
                    at = next;
                    continue;
                }

                // 상수 하나와 ConfigureAwait
                if (operation is >= 0x15 and <= 0x20 && CalleeAt(at + 1) is { Name: "ConfigureAwait" })
                {
                    at += 2;
                    continue;
                }

                if (!IsRun(at) || CalleeAt(at) is not { } called) return false;
                if (called.Parent.Name == "System.Runtime.CompilerServices.AsyncHelpers") return called.Name == "Await";
                if (!called.Parent.IsTask) return false;
                switch (called.Name)
                {
                    case "get_Result" or "GetResult":
                        return true;
                    case "Wait":
                        return called.Takes.Length == 0;
                    case "AsTask":
                        at++;
                        continue;
                    case "GetAwaiter":
                        at = Skip(at + 1);
                        if (at < steps.Count && Local(at) is { IsLoad: false }) at = Reloaded(at) ?? steps.Count;
                        return at < steps.Count && IsRun(at) && CalleeAt(at) is { Name: var asked } && (asked == "GetResult" || (asked == "get_IsCompleted" && IsAsked(at)));
                    default:
                        return false;
                }
            }
        }

        /// <summary>지역 변수에 담자마자 그것을 다시 올리면 그다음 자리.</summary>
        int? Reloaded(int at) => Skip(at + 1) is var next && next < steps.Count && Local(next) is { IsLoad: true } back && back.Index == Local(at)!.Value.Index ? next + 1 : null;

        /// <summary>끝났는지를 await가 묻는 것인가: 아니면 상태를 적고 물러나거나(상태 기계), 런타임에 맡긴다(AsyncHelpers).</summary>
        bool IsAsked(int at) => CalleeAt(at) is { Name: "get_IsCompleted" } && at + 6 < steps.Count && steps[at + 1].Operation is 0x2D or 0x3A
            && ((steps[at + 2].Operation == 0x02 && steps[at + 3].Operation is >= 0x15 and <= 0x20 && steps[at + 4].Operation == 0x25 && Local(at + 5) is { IsLoad: false } && steps[at + 6] is { Operation: 0x7D, Value: var state } && FieldNameOf(state) == "<>1__state")
                || (Local(at + 2) is { IsLoad: true } && CalleeAt(at + 3) is { Parent.Name: "System.Runtime.CompilerServices.AsyncHelpers" }));

        /// <summary>하는 일이 없는 명령과 늘 뛰는 명령을 지난다.</summary>
        int Skip(int at)
        {
            for (var most = steps.Count; most > 0 && at < steps.Count && (steps[at].Operation == 0 || steps[at].To >= 0); most--) at = steps[at].Operation == 0 ? at + 1 : index[steps[at].To];
            return at;
        }

        (int Index, bool IsLoad)? Local(int at) => steps[at].Operation switch
        {
            >= 0x06 and <= 0x09 and var operation => (operation - 0x06, true),
            >= 0x0A and <= 0x0D and var operation => (operation - 0x0A, false),
            0x11 or 0x12 or 0xFE0C or 0xFE0D => (steps[at].Value, true),
            0x13 or 0xFE0E => (steps[at].Value, false),
            _ => null,
        };

        /// <summary>그 명령이 부르거나 대리자로 만드는 멤버의, 사용자에게 보일 이름.</summary>
        string Named(int at)
        {
            var member = MetadataTokens.EntityHandle(steps[at].Value);
            if (member.Kind == HandleKind.MethodSpecification) member = reader.GetMethodSpecification((MethodSpecificationHandle)member).Method;
            return member.Kind == HandleKind.MethodDefinition ? PlaceOf(reader, (MethodDefinitionHandle)member) : MemberOf(reader, steps[at].Value);
        }

        Callee? CalleeAt(int at)
        {
            if (at >= steps.Count || steps[at].Operation is not (0x28 or 0x6F or 0x73 or 0xFE06 or 0xFE07)) return null;
            var member = MetadataTokens.EntityHandle(steps[at].Value);
            ImmutableArray<Shape> given = [];
            if (member.Kind == HandleKind.MethodSpecification)
            {
                var made = reader.GetMethodSpecification((MethodSpecificationHandle)member);
                (member, given) = (made.Method, made.DecodeSignature(shapes, new([], [])));
            }

            if (member.Kind == HandleKind.MethodDefinition)
            {
                var method = reader.GetMethodDefinition((MethodDefinitionHandle)member);
                return Made(shapes.GetTypeFromDefinition(reader, method.GetDeclaringType(), 0), reader.GetString(method.Name), method.DecodeSignature(shapes, new([], given)), Owner.Test);
            }

            if (member.Kind != HandleKind.MemberReference) return null;
            var named = reader.GetMemberReference((MemberReferenceHandle)member);
            if (named.GetKind() != MemberReferenceKind.Method || TypeOf(named.Parent) is not { } parent) return null;
            var owner = Owner.Test;
            if (ParentOf(reader, named) is { Kind: HandleKind.TypeReference } from)
            {
                if (all.Resolve(code, (TypeReferenceHandle)from) is { } found) owner = all.products.Contains(found.Code.Name) ? Owner.Product : all.IsOwn(found.Code) ? Owner.Test : Owner.Other;
                else owner = all.IsTool(reader, from) || PackageOf(reader, from) == "Proofmark" ? Owner.Tool : Owner.Other;
            }

            return Made(parent, reader.GetString(named.Name), named.DecodeMethodSignature(shapes, new(parent.Args, given)), owner);

            Callee Made(Shape type, string name, MethodSignature<Shape> signature, Owner whose) => new(type, name, name == ".ctor" ? type : signature.ReturnType, signature.ParameterTypes, given, whose);
        }

        Shape? TypeOf(EntityHandle type) => type.Kind switch
        {
            HandleKind.TypeDefinition => shapes.GetTypeFromDefinition(reader, (TypeDefinitionHandle)type, 0),
            HandleKind.TypeReference => shapes.GetTypeFromReference(reader, (TypeReferenceHandle)type, 0),
            HandleKind.TypeSpecification => shapes.GetTypeFromSpecification(reader, new([], []), (TypeSpecificationHandle)type, 0),
            _ => null,
        };

        Shape? FieldOf(int token) => MetadataTokens.EntityHandle(token) switch
        {
            { Kind: HandleKind.FieldDefinition } field => reader.GetFieldDefinition((FieldDefinitionHandle)field).DecodeSignature(shapes, new([], [])),
            { Kind: HandleKind.MemberReference } field when reader.GetMemberReference((MemberReferenceHandle)field) is var member && TypeOf(member.Parent) is { } parent => member.DecodeFieldSignature(shapes, new(parent.Args, [])),
            _ => null,
        };

        string FieldNameOf(int token) => MetadataTokens.EntityHandle(token) switch
        {
            { Kind: HandleKind.FieldDefinition } field => reader.GetString(reader.GetFieldDefinition((FieldDefinitionHandle)field).Name),
            { Kind: HandleKind.MemberReference } field => reader.GetString(reader.GetMemberReference((MemberReferenceHandle)field).Name),
            _ => "",
        };
    }
}
