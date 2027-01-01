using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Proofmark.Cli;

/// <summary>
/// 엔진 stub을 하나도 거부하지 못한 property에만 더 돌리는 틀린 코드(#368). 메서드마다 받은 값에서 셈한 엉뚱한 답을 낸다. 답을 셈하는 것은 도는 프로세스의 <see cref="WrongAnswers"/>이고, 여기서는 그것을 부르는 본문을 만든다.
/// 바꾸는 메서드는 엔진 stub과 같다. <paramref name="Writes"/>는 <see cref="WrongAnswers.WritesFile"/>의 내용이다.
/// </summary>
internal sealed record ScrambledAnswers(IReadOnlyList<StubbedAssembly> Assemblies, string Writes)
{
    /// <summary>리포트에 나오는 이름.</summary>
    public const string Name = "scrambled";
}

internal static partial class EngineStubs
{
    /// <summary>제품 어셈블리들을 엉뚱한 답을 내게 고친다. 같은 바이트면 늘 같은 바이트다.</summary>
    public static ScrambledAnswers Scrambled(IReadOnlyList<byte[]> product, Definitions definitions)
    {
        var (makeable, parents) = (Makeable(product), Parents(product));
        List<StubbedAssembly> assemblies = [];
        List<string> lines = [];
        var place = 0;
        foreach (var image in product)
        {
            using var pe = new PEReader(new MemoryStream(image, writable: false));
            var reader = pe.GetMetadataReader();
            var name = reader.GetString(reader.GetAssemblyDefinition().Name);
            var methods = Written(reader, makeable, parents, definitions);
            var stub = new StubImage(image, pe) { TellsRun = true };
            foreach (var (method, tellsEnd) in methods)
            {
                var body = new StubBody(reader, stub, method, negative: false, makeable, definitions) { Pe = pe, TellsEnd = tellsEnd, MethodPlace = place };
                body.Write();
                if (body.WrittenFields.Count > 0) lines.Add($"{name}\t{place}\t{string.Join(' ', body.WrittenFields.Order())}\n");
                place++;
            }

            assemblies.Add(new(name, methods.Count == 0 ? image : stub.Build()));
        }

        return new(assemblies, string.Concat(lines));
    }
}

internal sealed partial class StubBody
{
    /// <summary>엉뚱한 답을 내는 본문이면 이 메서드의 번호(제품 전체에서 하나뿐이다). 메서드가 다르면 답도 다르다. null이면 엔진 stub이다.</summary>
    public int? MethodPlace { get; init; }

    /// <summary>답이 있는 메서드의 원래 본문이 제 물건에서 쓰는 필드의 행 번호.</summary>
    public IReadOnlyCollection<int> WrittenFields { get; private set; } = [];

    /// <summary>받은 것을 읽은 것(<see cref="WrongAnswers.Read"/>)을 담는 지역 변수의 형식: object[]. 배열의 빈 값은 지역 변수에서 읽지 않으므로 다른 것과 섞이지 않는다.</summary>
    static readonly byte[] Received = [0x1D, 0x1C];

    int parts;

    bool HasSelf => (signature[0] & 0x20) != 0;

    /// <summary>본문의 맨 앞: 받은 것을 바꾸기 전에 모두 읽는다.</summary>
    void ReadReceived(MethodDefinition definition, List<byte[]> types)
    {
        // 값 하나를 쌓은 위에 읽은 것과 번호가 더 쌓인다.
        depth = Math.Max(depth, 8);
        HashSet<int> unset = [.. ParametersThat(definition, static of => of == ParameterAttributes.Out)];
        var self = HasSelf ? 1 : 0;
        Emit([0x20], types.Count + self); // ldc.i4
        Emit([0x8D], Framework("System", "Object")); // newarr
        if (HasSelf) Put(0, SelfPlace(definition) is { } own ? [0x10, .. own] : [Class]);
        foreach (var (at, type) in types.Index())
            if (!unset.Contains(at)) Put(at + self, type);
        Emit([0x20], MethodPlace!.Value);
        Call(nameof(WrongAnswers.Read), [0x00, 0x02, .. Received, .. Received, 0x08]);
        locals.Add(Received);
        code.AddRange([0xFE, 0x0E, (byte)LocalOfReceived, (byte)(LocalOfReceived >> 8)]); // stloc

        void Put(int at, byte[] type)
        {
            if (!CanBox(type)) return;
            code.Add(0x25); // dup
            Emit([0x20], at);
            Box(at, type);
            code.Add(0xA2); // stelem.ref
        }
    }

    int LocalOfReceived => countBefore + locals.FindIndex(static type => type.AsSpan().SequenceEqual(Received));

    void LoadReceived() => code.AddRange([0xFE, 0x0C, (byte)LocalOfReceived, (byte)(LocalOfReceived >> 8)]); // ldloc

    static IEnumerable<int> ParametersThat(MetadataReader reader, MethodDefinition definition, Func<ParameterAttributes, bool> chosen) =>
        definition.GetParameters().Select(reader.GetParameter).Where(one => one.SequenceNumber > 0 && chosen(one.Attributes & (ParameterAttributes.In | ParameterAttributes.Out))).Select(static one => one.SequenceNumber - 1);

    IEnumerable<int> ParametersThat(MethodDefinition definition, Func<ParameterAttributes, bool> chosen) => ParametersThat(reader, definition, chosen);

    /// <summary>메서드의 물건이 구조체이면 그 형식. 클래스면 null이다.</summary>
    byte[]? SelfPlace(MethodDefinition definition)
    {
        var owner = definition.GetDeclaringType();
        var type = reader.GetTypeDefinition(owner);
        // 인터페이스의 기본 구현의 물건은 참조다.
        if (type.BaseType.IsNil || EngineStubs.Unscoped(EngineStubs.NameOf(reader, type.BaseType)) is not ("System.ValueType" or "System.Enum")) return null;
        return type.GetGenericParameters().Count is > 0 and var count ? Itself(reader, owner, count) : [ValueType, .. Compressed(MetadataTokens.GetRowNumber(owner) << 2)];
    }

    /// <summary>Span과 ReadOnlySpan은 그 내용을 배열로 옮겨 읽는다. 다른 ref struct와 포인터, 어떤 구조체인지 모르는 자리는 읽지 않는다.</summary>
    bool CanBox(byte[] type) => type is [ByRef, .. var place] ? IsByRefLike(place) == false : SpanOf(type) is not null || IsByRefLike(type) != true;

    byte[]? SpanOf(byte[] type) => Argument(type, "System", "Span`1") ?? Argument(type, "System", "ReadOnlySpan`1");

    /// <summary>인자 하나를 상자에 담아 쌓는다.</summary>
    void Box(int argument, byte[] type)
    {
        byte[] at = [(byte)argument, (byte)(argument >> 8)];
        if (SpanOf(type) is not null)
        {
            code.AddRange([0xFE, 0x0A, .. at]); // ldarga
            Emit([0x28], image.MemberRef(TokenOf(type), "ToArray", [0x20, 0x00, 0x1D, TypeVariable, 0x00]));
            return;
        }

        code.AddRange([0xFE, 0x09, .. at]); // ldarg
        if (type is [ByRef, .. var place])
        {
            Emit([0x71], TokenOf(place)); // ldobj
            type = place;
        }

        if (type[0] is Class or 0x0E or 0x1C or 0x1D or 0x14 || type is [GenericInstance, Class, ..]) return;
        Emit([0x8C], TokenOf(type)); // box
    }

    /// <summary>쌓은 빈 값을 엉뚱한 답으로 바꾼다. 엔진 stub이면 그대로 둔다.</summary>
    void Scramble(byte[] type)
    {
        if (MethodPlace is null || type[0] == ByRef || IsByRefLike(type) == true) return;
        LoadReceived();
        Emit([0x20], ++parts);
        CallOf(nameof(WrongAnswers.Of), type, MethodVariable, 0x00, [MethodVariable, 0x00, .. Received, 0x08]);
    }

    /// <summary>답을 쌓은 뒤, 돌려주기 바로 앞. 답이 없는 메서드는 받은 것과 제 물건을 바꾸고, 답이 있는 것은 원래 쓰던 제 필드만 바꾼다(#368).</summary>
    void ChangeReceived(MethodDefinition definition, MethodBodyBlock body, List<byte[]> types, bool isSilent)
    {
        if (isSilent)
        {
            LoadReceived();
            Call(nameof(WrongAnswers.Change), [0x00, 0x01, Void, .. Received]);
            HashSet<int> kept = [.. ParametersThat(definition, static of => of is ParameterAttributes.In or ParameterAttributes.Out)];
            var self = HasSelf ? 1 : 0;
            foreach (var (at, type) in types.Index())
            {
                var argument = at + self;
                if (type is [ByRef, .. var place] && !kept.Contains(at) && IsByRefLike(place) == false && !IsClosure(place))
                {
                    code.AddRange([0xFE, 0x09, (byte)argument, (byte)(argument >> 8), 0xFE, 0x09, (byte)argument, (byte)(argument >> 8)]);
                    Emit([0x71], TokenOf(place)); // ldobj
                    Scramble(place);
                    Emit([0x81], TokenOf(place)); // stobj
                }
                else if (Argument(type, "System", "Span`1") is { } item)
                {
                    code.AddRange([0xFE, 0x09, (byte)argument, (byte)(argument >> 8)]);
                    LoadReceived();
                    Emit([0x20], ++parts);
                    byte[] span = type[..^item.Length];
                    Emit([0x28], image.MethodSpec(image.MemberRef(image.ToolTypeRef(typeof(WrongAnswers)), nameof(WrongAnswers.ChangeSpan), [0x10, 0x01, 0x03, Void, .. span, MethodVariable, 0x00, .. Received, 0x08]), [0x0A, 0x01, .. item]));
                }
            }
        }
        else
        {
            if (!HasSelf) return;
            WrittenFields = new OwnWrites(reader, Pe!, definition.GetDeclaringType()).In(body);
            if (WrittenFields.Count == 0) return;
            LoadReceived();
            Emit([0x20], MethodPlace!.Value);
            Call(nameof(WrongAnswers.ChangeWritten), [0x00, 0x02, Void, .. Received, 0x08]);
        }

        if (!HasSelf || SelfPlace(definition) is not { } own || !CanBox([ByRef, .. own])) return;
        // 구조체는 상자에 담은 것을 바꿨으므로 제자리에 다시 넣는다.
        code.Add(0x02); // ldarg.0
        LoadReceived();
        CallOf(nameof(WrongAnswers.Self), own, MethodVariable, 0x00, Received, count: 1);
        Emit([0x81], TokenOf(own)); // stobj
    }

    void Call(string name, byte[] signature) => Emit([0x28], image.MemberRef(image.ToolTypeRef(typeof(WrongAnswers)), name, signature));

    /// <summary>형식 인자가 하나인 것: static !!0 Name&lt;T&gt;(...)</summary>
    void CallOf(string name, byte[] type, byte returned, byte number, byte[] takes, byte count = 3) =>
        Emit([0x28], image.MethodSpec(image.MemberRef(image.ToolTypeRef(typeof(WrongAnswers)), name, [0x10, 0x01, count, returned, number, .. takes]), [0x0A, 0x01, .. type]));
}

/// <summary>
/// 본문이 제 물건(this)의 어느 필드에 쓰는가. 스택에 올린 것이 this인지를 명령마다 따라가며 보고, 확실할 때만 센다: 다른 물건에 쓰는 것을 잘못 세면, 원래 바꾸지 않는 상태가 바뀌어 약한 property가 증명된다.
/// 컴파일러가 만든 자동 속성의 set은 그 필드에 쓰는 것이다. 다른 도우미 메서드, 필드의 주소로 쓰는 것, 필드가 가리키는 물건을 바꾸는 것은 세지 않는다(#368).
/// </summary>
internal sealed class OwnWrites(MetadataReader reader, PEReader pe, TypeDefinitionHandle owner)
{
    public HashSet<int> In(MethodBodyBlock body) => In(body, isSetter: false);

    HashSet<int> In(MethodBodyBlock body, bool isSetter)
    {
        HashSet<int> found = [];
        var il = body.GetILBytes()!;
        // 갈라져 온 길마다의 스택. 두 길에서 다르면 아는 것이 없는 것으로 본다.
        Dictionary<int, List<bool>> arriving = [];
        foreach (var region in body.ExceptionRegions)
        {
            arriving[region.HandlerOffset] = region.Kind is ExceptionRegionKind.Catch or ExceptionRegionKind.Filter ? [false] : [];
            if (region.Kind == ExceptionRegionKind.Filter) arriving[region.FilterOffset] = [false];
        }

        List<bool> stack = [];
        var isReached = true;
        for (var at = 0; at < il.Length;)
        {
            if (arriving.TryGetValue(at, out var other)) stack = !isReached ? [.. other] : stack.Count == other.Count ? [.. stack.Zip(other, static (one, two) => one && two)] : [];
            else if (!isReached) stack = [];
            isReached = true;
            var operation = il[at++] is 0xFE ? 0xFE00 | il[at++] : il[at - 1];
            var start = at;
            at += operation == 0x45 ? 4 + 4 * BitConverter.ToInt32(il, at) : DiskProbe.OperandSize(operation);
            var token = at - start == 4 ? BitConverter.ToInt32(il, start) : 0;
            switch (operation)
            {
                case 0x02: // ldarg.0
                    stack.Add(true);
                    continue;
                case 0x0E: // ldarg.s
                    stack.Add(il[start] == 0);
                    continue;
                case 0x10 when il[start] == 0: // starg.s 0: this가 바뀌면 더 알 수 없다
                    return [];
                case 0x25: // dup
                    stack.Add(stack is [.., var top] && top);
                    continue;
                case 0x7D: // stfld
                    Pop(stack, 1);
                    if (stack is [.., true] && FieldOf(token) is { } field) found.Add(MetadataTokens.GetRowNumber(field));
                    Pop(stack, 1);
                    continue;
                case 0x28 or 0x6F or 0x73 or 0x29: // call, callvirt, newobj, calli
                    if (Shape(token) is not var (takes, hasSelf, gives))
                    {
                        stack.Clear();
                        continue;
                    }

                    Pop(stack, takes + (operation == 0x29 ? 1 : 0));
                    if (hasSelf && operation != 0x73)
                    {
                        if (!isSetter && stack is [.., true] && SetterOf(token) is { } setter) found.UnionWith(In(pe.GetMethodBody(reader.GetMethodDefinition(setter).RelativeVirtualAddress), isSetter: true));
                        Pop(stack, 1);
                    }

                    if (gives || operation == 0x73) stack.Add(false);
                    continue;
                case 0x2A or 0x7A or 0xDC or 0xFE11 or 0xFE1A or 0x27: // ret, throw, endfinally, endfilter, rethrow, jmp
                    stack = [];
                    isReached = false;
                    continue;
            }

            var (pops, pushes) = Effect(operation);
            Pop(stack, pops);
            for (; pushes > 0; pushes--) stack.Add(false);
            if (operation is 0xDD or 0xDE) stack = []; // leave
            if (operation is (>= 0x2B and <= 0x37) or 0xDE) Arrive(at + (sbyte)il[start]);
            else if (operation is (>= 0x38 and <= 0x44) or 0xDD) Arrive(at + token);
            else if (operation == 0x45) for (var place = start + 4; place < at; place += 4) Arrive(at + BitConverter.ToInt32(il, place));
            if (operation is 0x2B or 0x38 or 0xDD or 0xDE) isReached = false;
        }

        return found;

        void Arrive(int to) => arriving[to] = arriving.TryGetValue(to, out var before) ? before.Count == stack.Count ? [.. before.Zip(stack, static (one, two) => one && two)] : [] : [.. stack];
    }

    static void Pop(List<bool> stack, int count) => stack.RemoveRange(Math.Max(0, stack.Count - count), Math.Min(stack.Count, count));

    /// <summary>제 형식(이나 같은 어셈블리의 기반 형식)의 필드. 제네릭 형식은 제 필드를 이름으로 가리킨다.</summary>
    FieldDefinitionHandle? FieldOf(int token)
    {
        var handle = MetadataTokens.EntityHandle(token);
        if (handle.Kind == HandleKind.FieldDefinition) return (FieldDefinitionHandle)handle;
        if (handle.Kind != HandleKind.MemberReference) return null;
        var member = reader.GetMemberReference((MemberReferenceHandle)handle);
        if (!IsOwner(member.Parent)) return null;
        foreach (var field in reader.GetTypeDefinition(owner).GetFields()) if (reader.GetFieldDefinition(field).Name == member.Name) return field;
        return null;
    }

    /// <summary>컴파일러가 만든, 제 형식의 set이면 그 메서드.</summary>
    MethodDefinitionHandle? SetterOf(int token)
    {
        var handle = MetadataTokens.EntityHandle(token);
        if (handle.Kind == HandleKind.MemberReference && reader.GetMemberReference((MemberReferenceHandle)handle) is var member && IsOwner(member.Parent))
        {
            foreach (var one in reader.GetTypeDefinition(owner).GetMethods())
                if (reader.GetMethodDefinition(one).Name == member.Name) handle = one;
        }

        if (handle.Kind != HandleKind.MethodDefinition) return null;
        var method = reader.GetMethodDefinition((MethodDefinitionHandle)handle);
        return method.RelativeVirtualAddress != 0 && reader.GetString(method.Name).Split('.')[^1].StartsWith("set_", StringComparison.Ordinal)
            && method.GetCustomAttributes().Any(one => EngineStubs.AttributeType(reader, reader.GetCustomAttribute(one)).Name == "CompilerGeneratedAttribute") ? (MethodDefinitionHandle)handle : null;
    }

    bool IsOwner(EntityHandle type) => EngineStubs.NameOf(reader, type) is { Length: > 0 } name && name == EngineStubs.NameOf(reader, owner);

    /// <summary>부르는 메서드가 받는 수, 물건이 있는지, 돌려주는 것이 있는지.</summary>
    (int Takes, bool HasSelf, bool Gives)? Shape(int token)
    {
        var handle = MetadataTokens.EntityHandle(token);
        if (handle.Kind == HandleKind.MethodSpecification) handle = reader.GetMethodSpecification((MethodSpecificationHandle)handle).Method;
        BlobHandle? found = handle.Kind switch
        {
            HandleKind.MethodDefinition => reader.GetMethodDefinition((MethodDefinitionHandle)handle).Signature,
            HandleKind.MemberReference => reader.GetMemberReference((MemberReferenceHandle)handle).Signature,
            HandleKind.StandaloneSignature => reader.GetStandaloneSignature((StandaloneSignatureHandle)handle).Signature,
            _ => null,
        };
        if (found is not { } blob) return null;
        var signature = reader.GetBlobBytes(blob);
        var at = 1;
        if ((signature[0] & 0x10) != 0) StubBody.Number(signature, ref at);
        var takes = StubBody.Number(signature, ref at);
        while (signature[at] is 0x1F or 0x20)
        {
            at++;
            StubBody.Number(signature, ref at);
        }

        return (takes, (signature[0] & 0x60) == 0x20, signature[at] != 0x01);
    }

    /// <summary>명령이 스택에서 꺼내고 쌓는 수(III.3, III.4). 위에서 따로 다룬 것은 없다.</summary>
    static (int Pops, int Pushes) Effect(int operation) => operation switch
    {
        0x00 or 0x01 or 0x2B or 0x38 or 0xDD or 0xDE or 0xFE12 or 0xFE13 or 0xFE14 or 0xFE16 or 0xFE19 or 0xFE1E => (0, 0),
        >= 0x02 and <= 0x09 or 0x0E or 0x0F or 0x11 or 0x12 or >= 0x14 and <= 0x23 or 0x72 or 0x7E or 0x7F or 0xD0 or 0xFE00 or 0xFE06 or 0xFE09 or 0xFE0A or 0xFE0C or 0xFE0D or 0xFE1C => (0, 1),
        >= 0x0A and <= 0x0D or 0x10 or 0x13 or 0x26 or 0x2C or 0x2D or 0x39 or 0x3A or 0x45 or 0x80 or 0xFE0B or 0xFE0E or 0xFE15 => (1, 0),
        >= 0x2E and <= 0x37 or >= 0x3B and <= 0x44 or >= 0x51 and <= 0x57 or 0x70 or 0x81 or 0xDF => (2, 0),
        >= 0x58 and <= 0x64 or >= 0x90 and <= 0x9A or 0x8F or 0xA3 or >= 0xD6 and <= 0xDB or >= 0xFE01 and <= 0xFE05 => (2, 1),
        >= 0x9B and <= 0xA2 or 0xA4 or 0xFE17 or 0xFE18 => (3, 0),
        _ => (1, 1),
    };
}
