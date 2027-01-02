using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Proofmark.Cli;

/// <summary>
/// 엔진 stub을 하나도 거부하지 못한 property에만 더 돌리는 틀린 코드(#368, Q686). 메서드마다 받은 값에서 셈한 엉뚱한 답을 낸다. 답을 셈하는 것은 도는 프로세스의 <see cref="WrongAnswers"/>이고, 여기서는 그것을 부르는 본문을 만든다. 바꾸는 메서드는 엔진 stub과 같다.
/// </summary>
internal static class ScrambledAnswers
{
    /// <summary>리포트에 나오는 이름.</summary>
    public const string Name = "scrambled";
}

internal static partial class EngineStubs
{
    /// <summary>제품 어셈블리들을 엉뚱한 답을 내게 고친다. 같은 바이트면 늘 같은 바이트다.</summary>
    public static IReadOnlyList<StubbedAssembly> Scrambled(IReadOnlyList<byte[]> product, Definitions definitions)
    {
        var (makeable, parents) = (Makeable(product), Parents(product));
        List<StubbedAssembly> assemblies = [];
        var place = 0;
        foreach (var image in product)
        {
            using var pe = new PEReader(new MemoryStream(image, writable: false));
            var reader = pe.GetMetadataReader();
            var methods = Written(reader, makeable, parents, definitions);
            var stub = new StubImage(image, pe) { TellsRun = true, KeepsReading = true };
            foreach (var (method, tellsEnd) in methods) new StubBody(reader, stub, method, negative: false, definitions) { Pe = pe, TellsEnd = tellsEnd, MethodPlace = place++ }.Write(stub);
            assemblies.Add(new(reader.GetString(reader.GetAssemblyDefinition().Name), methods.Count == 0 ? image : stub.Build()));
        }

        return assemblies;
    }
}

internal sealed partial class StubBody
{
    /// <summary>엉뚱한 답을 내는 본문이면 이 메서드의 번호(제품 전체에서 하나뿐이다). 메서드가 다르면 답도 다르다. null이면 엔진 stub이다.</summary>
    public int? MethodPlace { get; init; }

    /// <summary>받은 것을 읽은 것(<see cref="WrongAnswers.Read"/>)을 담는 지역 변수의 형식: object[]. 배열의 빈 값은 지역 변수에서 읽지 않으므로 다른 것과 섞이지 않는다.</summary>
    static readonly byte[] Received = [0x1D, 0x1C];

    int parts;

    bool HasSelf => (signature[0] & 0x20) != 0;

    /// <summary>본문의 맨 앞: 받은 것을 바꾸기 전에 모두 읽는다.</summary>
    void ReadReceived(MethodDefinition definition, List<byte[]> types)
    {
        // 값 하나를 쌓은 위에 읽은 것과 번호가 더 쌓인다.
        depth = Math.Max(depth, 8);
        HashSet<int> unset = [.. definition.GetParameters().Select(reader.GetParameter).Where(static one => (one.Attributes & (ParameterAttributes.In | ParameterAttributes.Out)) == ParameterAttributes.Out).Select(static one => one.SequenceNumber - 1)];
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
        // static !!0 Of<T>(!!0, object[], int)
        Emit([0x28], image.MethodSpec(image.MemberRef(image.ToolTypeRef(typeof(WrongAnswers)), nameof(WrongAnswers.Of), [0x10, 0x01, 0x03, MethodVariable, 0x00, MethodVariable, 0x00, .. Received, 0x08]), [0x0A, 0x01, .. type]));
    }

    /// <summary>답이 없는 메서드가 돌려주기 바로 앞: 받은 배열과 목록을 바꾼다.</summary>
    void ChangeReceived()
    {
        LoadReceived();
        Call(nameof(WrongAnswers.Change), [0x00, 0x01, Void, .. Received]);
    }

    void Call(string name, byte[] signature) => Emit([0x28], image.MemberRef(image.ToolTypeRef(typeof(WrongAnswers)), name, signature));
}
