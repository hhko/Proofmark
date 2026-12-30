using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Text;

namespace Proofmark.Cli;

/// <summary>
/// 어셈블리 이미지 하나에서 메서드 본문 일부만 바꾼 새 이미지를 만든다(#226, <see cref="EngineStubs"/>와 <see cref="DiskProbe"/>가 쓴다). 형식은 ECMA-335 II.22~II.25이고 읽기는 SDK의
/// System.Reflection.Metadata로 한다.
/// 원래의 바이트는 거의 그대로 둔다: 새 본문과 새 메타데이터를 담은 절 하나를 뒤에 붙이고, 헤더가 그것을 가리키게 한다. 메타데이터에는 행을 테이블 끝에만
/// 더하므로(정렬해야 하는 것은 본문이 가리키지 않는 형식 인자와 특성의 표뿐이다. <see cref="SortGenerics"/>) 있던 토큰, 힙의 오프셋, 바꾸지 않은 본문, 리소스, 상수 데이터가 모두 제자리에 있다. MetadataBuilder로
/// 어셈블리를 처음부터 다시 쓰면 그것들을 하나씩 옮겨야 하고, 빠뜨린 것이 stub 실행의 예외가 되어 올바른 property가 증명되지 않는다.
/// 행과 힙이 늘면 인덱스의 폭(2바이트나 4바이트)이 바뀔 수 있어 테이블은 다시 부호화한다. 같은 입력과 같은 순서의 호출은 늘 같은 바이트다.
/// </summary>
internal sealed class StubImage
{
    const int StringHeapFlag = 1, GuidHeapFlag = 2, BlobHeapFlag = 4, ExtraDataFlag = 0x40;
    const int TableCount = 45;
    const int SectionHeaderSize = 40;

    /// <summary>
    /// 테이블마다 열의 종류(II.22). 2와 4는 상수, s, g, b는 문자열, GUID, blob 힙, T번호는 그 테이블의 행 번호, 그 밖의 대문자는 부호화한 토큰(<see cref="Coded"/>)이다.
    /// </summary>
    static readonly string[][] Columns =
    [
        .. new[]
        {
            "2 s g g g", "RS s s", "4 s s TD T4 T6", "T4", "2 s b", "T6", "4 2 2 s b T8", "T8", "2 2 s", "T2 TD", "MP s b", "2 HC b", "CA AT b", "FM b", "2 DS b", "2 4 T2",
            "4 T4", "b", "T2 T20", "T20", "2 s TD", "T2 T23", "T23", "2 s b", "2 T6 SE", "T2 MD MD", "s", "b", "2 MF s T26", "4 T4", "4 4", "4", "4 2 2 2 2 4 b s s", "4", "4 4 4",
            "2 2 2 2 4 b s s b", "4 T35", "4 4 4 T35", "4 s b", "4 4 s s IM", "4 4 s IM", "T2 T2", "2 2 TM s", "MD b", "T42 TD",
        }.Select(row => row.Split(' ')),
    ];

    /// <summary>부호화한 토큰(II.24.2.6)마다 태그의 비트 수와 태그 순서의 테이블. -1은 쓰지 않는 태그다.</summary>
    static readonly Dictionary<string, (int Bits, int[] Tables)> Coded = new(StringComparer.Ordinal)
    {
        ["TD"] = (2, [2, 1, 27]),
        ["HC"] = (2, [4, 8, 23]),
        ["CA"] = (5, [6, 4, 1, 2, 8, 9, 10, 0, 14, 23, 20, 17, 26, 27, 32, 35, 38, 39, 40, 42, 44, 43]),
        ["FM"] = (1, [4, 8]),
        ["DS"] = (2, [2, 6, 32]),
        ["MP"] = (3, [2, 1, 26, 6, 27]),
        ["SE"] = (1, [20, 23]),
        ["MD"] = (1, [6, 10]),
        ["MF"] = (1, [4, 6]),
        ["IM"] = (2, [38, 35, 39]),
        ["AT"] = (3, [-1, -1, 6, 10]),
        ["RS"] = (2, [0, 26, 35, 1]),
        ["TM"] = (1, [2, 6]),
    };

    readonly byte[] original;
    readonly PEHeaders headers;
    readonly List<(string Name, byte[] Bytes)> streams = [];
    readonly byte[] root;
    readonly byte[] tablesHeader;
    readonly List<uint[]>[] rows = new List<uint[]>[TableCount];
    readonly Dictionary<string, uint> strings = [with(StringComparer.Ordinal)];
    readonly Dictionary<string, uint> blobs = [with(StringComparer.Ordinal)];
    readonly Dictionary<string, int> added = [with(StringComparer.Ordinal)];
    readonly List<byte> newStrings = [];
    readonly List<byte> newBlobs = [];
    readonly List<byte> newUserStrings = [];
    readonly Dictionary<string, int> userStrings = [with(StringComparer.Ordinal)];
    readonly List<(int Method, byte[] Code, int Locals, int Stack, byte[] Regions)> bodies = [];
    readonly List<(int Offset, byte[] Operation, int Token)> patches = [];
    readonly int methods;
    readonly bool isUnoptimized;
    int holder;

    public StubImage(byte[] image, PEReader pe)
    {
        original = image;
        headers = pe.PEHeaders;
        var metadata = image.AsSpan(headers.MetadataStartOffset, headers.MetadataSize);
        var version = BinaryPrimitives.ReadInt32LittleEndian(metadata[12..]);
        var at = 16 + version + 4;
        root = metadata[..at].ToArray();
        int count = BinaryPrimitives.ReadUInt16LittleEndian(metadata[(at - 2)..]);
        for (var i = 0; i < count; i++)
        {
            var (offset, size) = (BinaryPrimitives.ReadInt32LittleEndian(metadata[at..]), BinaryPrimitives.ReadInt32LittleEndian(metadata[(at + 4)..]));
            var name = metadata[(at + 8)..];
            name = name[..name.IndexOf((byte)0)];
            streams.Add((Encoding.ASCII.GetString(name), metadata.Slice(offset, size).ToArray()));
            at += 8 + Align(name.Length + 1, 4);
        }

        // "#-"는 편집하며 계속하기(EnC)가 쓰는 느슨한 형식이고 빌드가 내지 않는다.
        var tables = streams.SingleOrDefault(s => s.Name == "#~").Bytes ?? throw new BadImageFormatException("The assembly has no compressed metadata tables.");
        tablesHeader = tables[..24];
        ReadRows(tables, pe.GetMetadataReader());
        methods = rows[6].Count;
        isUnoptimized = Definitions.IsUnoptimized(pe.GetMetadataReader());
    }

    int HeapSize(string name) => streams.FirstOrDefault(s => s.Name == name).Bytes?.Length ?? 0;

    // ---- 더하기 ----

    /// <summary>메서드 본문을 바꾼다. <paramref name="locals"/>는 지역 변수의 서명 blob이고, 비면 지역 변수가 없다. 지역 변수는 기본값으로 시작한다.</summary>
    public void Replace(MethodDefinitionHandle method, byte[] code, byte[] locals)
    {
        bodies.Add((MetadataTokens.GetRowNumber(method), code, locals.Length == 0 ? 0 : Row(17, [Blob(locals)]), 8, []));
        // 런타임이 async를 맡는 메서드(MethodImplAttributes.Async)의 본문은 Task가 아니라 그 값을 돌려준다. 새 본문은 늘 Task를 돌려주므로 표시를 지운다.
        rows[6][MetadataTokens.GetRowNumber(method) - 1][1] &= ~0x2000u;
    }

    /// <summary>원래 본문 앞에 <paramref name="code"/>를 붙인다. 스택에 남기는 것이 없어야 한다.</summary>
    public void Before(MethodDefinitionHandle method, MethodBodyBlock body, byte[] code) =>
        bodies.Add((MetadataTokens.GetRowNumber(method), [.. code, .. body.GetILBytes()!], body.LocalSignature.IsNil ? 0 : MetadataTokens.GetToken(body.LocalSignature), Math.Max(8, body.MaxStack), Regions([], body, code.Length)));

    /// <summary>
    /// 답만 바꿀 때 쓸 것(<see cref="ResultFormat.WaySwapped"/>). Self는 이 메서드 자신을 부를 토큰(메서드이거나, 넘겨받은 자리를 부를 서명), Later는 답이 작업이라 끝난 뒤에 바꾸는가, Saves는 되돌릴 ref 인자(번호,
    /// 형식의 토큰, 서명), Await는 자신이 돌려준 작업을 기다릴 메서드의 토큰, Silent는 답이 없는가다.
    /// </summary>
    public sealed record Answer(int Self, int Arguments, byte[] Returned, int ReturnedToken, bool Later, List<(int Argument, int Token, byte[] Type)> Saves, int Await = 0, bool Silent = false);

    /// <summary>
    /// 답을 바꾸는 일을 맡는 정적 메서드. 스위치 형식에 둔다. Signature는 그 서명이고, 인자는 원래 메서드의 것이다(인스턴스 메서드면 자신이 처음). Generics는 형식 인자마다 원래 것의 행과 그 제약들(TypeDefOrRef), Given은
    /// 원래 메서드가 부르며 줄 형식 인자(MethodSpec의 서명, 없으면 비어 있다)다. Place가 0이 아니면 원래 메서드는 형식 밖에서 이름으로 부를 수 없는 것이다: 이 토큰으로 제 자리를 얻어 넘긴다. Found가 0이 아니면 이 메서드를
    /// 이름이 아니라 찾은 자리로 부른다(<see cref="AddSearch"/>). 그 서명의 토큰이다. Await는 런타임이 async를 맡는 메서드가 받은 작업을 기다릴 메서드의 토큰이고, 아니면 0이다.
    /// </summary>
    public sealed record Outside(string Name, byte[] Signature, (int Row, int[] Constraints)[] Generics, byte[] Given, int Place, int Found, int Await);

    /// <summary>
    /// 스위치 형식(<see cref="ResultFormat.SwitchType"/>)의 토큰. Original과 OriginalSilent는 메서드가 시작하며 원래 본문을 도는지 묻는 메서드다. Mode는 묻기 전에 먼저 볼 스위치의 값이고, 묻는 메서드가 스스로 보면 0이다.
    /// LendPlace, Take, TakePlace는 인자로 넘기지 않을 것을 맡기고 찾는 메서드, Find는 밖의 메서드의 자리를 찾는 메서드다. 나머지는 엔진이 값을 넣는 필드와 그 Invoke다.
    /// </summary>
    sealed record Switch(int Mode, int Original, int OriginalSilent, int LendPlace, int Take, int TakePlace, int Find, int Leave, int Left, int After, int Given);

    Switch? toggle;

    Switch AddSwitch()
    {
        var self = Row(2, [0x181, String(ResultFormat.SwitchType), 0, Code("TD", CoreTypeRef("System", "Object")), (uint)rows[4].Count + 1, (uint)rows[6].Count + 1]);
        byte[] number = Generic("Func", 0x08, 0x08), act = Generic("Action", 0x08), last = Generic("Func", 0x1C, 0x1C, 0x08, 0x1C, 0x1C);
        const uint Public = 0x16, Private = 0x11;
        int mode = Field(Public, ResultFormat.SwitchMode, [0x08]), enter = Field(Public, ResultFormat.SwitchEnter, number), silent = Field(Public, ResultFormat.SwitchEnterSilent, number);
        int leave = Field(Public, ResultFormat.SwitchLeave, act), after = Field(Public, ResultFormat.SwitchAfter, last), lent = Field(Private, "Lent", [0x1D, 0x18]);
        // 스레드마다 하나씩 있는 필드: [ThreadStatic]. 특성의 표는 임자의 차례여야 한다(II.22.10).
        var owner = Code("CA", lent);
        rows[12].Insert(rows[12].FindLastIndex(row => row[0] <= owner) + 1, [owner, Code("AT", MemberRef(CoreTypeRef("System", "ThreadStaticAttribute"), ".ctor", [0x20, 0x00, 0x01])), Blob([0x01, 0x00, 0x00, 0x00])]);
        AddSwitchInitializer(self, Generic("Action", 0x1C));
        var entered = MemberRef(TypeSpec(number), "Invoke", [0x20, 1, 0x13, 1, 0x13, 0]);
        var (lend, lendPlace, take, takePlace) = AddLending(lent);
        var (ask, askSilent) = (AddQuestion("Ask", mode, enter, entered, lend), AddQuestion("AskSilent", mode, silent, entered, lend));
        // 최적화하지 않는 빌드에서는 JIT가 작은 메서드도 부르는 쪽에 넣지 않아 부름이 하나 더 든다. 그래서 스위치의 값을 메서드마다 먼저 보고, 물을 때만 부른다.
        // 최적화하는 빌드에서는 메서드에 더하는 IL이 짧아야 한다: JIT는 짧은 재귀를 자신 안에 한 번 펼쳐 스택을 반만 쓰는데, 길어져 그러지 않으면 두 배가 든다.
        if (!isUnoptimized) (ask, askSilent) = (AddCheck("Original", mode, ask), AddCheck("OriginalSilent", mode, askSilent));
        return new(isUnoptimized ? mode : 0, ask, askSilent, lendPlace, take, takePlace, AddSearch(self, places => Field(Private, "Places", places)),
            leave, MemberRef(TypeSpec(act), "Invoke", [0x20, 1, 0x01, 0x13, 0]), after, MemberRef(TypeSpec(last), "Invoke", [0x20, 4, 0x13, 4, 0x13, 0, 0x13, 1, 0x13, 2, 0x13, 3]));

        byte[] Generic(string name, params byte[] arguments) => [0x15, 0x12, .. StubBody.Coded(CoreTypeRef("System", name + "`" + arguments.Length)), (byte)arguments.Length, .. arguments];

        int Field(uint flags, string name, byte[] type)
        {
            rows[4].Add([flags, String(name), Blob([0x06, .. type])]);
            return 4 << 24 | rows[4].Count;
        }
    }

    /// <summary>스위치 형식에 정적 메서드를 더하고 그 토큰을 돌려준다.</summary>
    int AddHelper(string name, byte[] signature, Il code, MethodImplAttributes inlining = 0, params ReadOnlySpan<byte[]> locals)
    {
        List<byte> types = [];
        foreach (var local in locals) types.AddRange(local);
        rows[6].Add([0, (uint)inlining, 0x93, String(name), Blob(signature), (uint)rows[8].Count + 1]);
        bodies.Add((rows[6].Count, code.Done(), locals.Length == 0 ? 0 : Row(17, [Blob([0x07, (byte)locals.Length, .. types])]), 8, []));
        return 6 << 24 | rows[6].Count;
    }

    /// <summary>메서드가 시작하며 부르는 것: bool Original(int 메서드의 행). 원래 본문을 돌면 참이다. 모두 원래 본문인 동안에는 스위치의 값 하나만 보므로 JIT가 부르는 쪽에 넣게 하고, 묻는 일은 떼어 둔다.</summary>
    int AddCheck(string name, int mode, int ask)
    {
        var code = new Il();
        code.Op(0xFE, 0x13); // volatile.
        code.Token(0x7E, mode); // ldsfld
        code.Number(ResultFormat.ModeOriginal);
        code.Jump(0x3B, "original"); // beq
        code.Argument(0);
        code.Token(0x28, ask); // call
        code.Op(0x2A); // ret
        code.Label("original");
        code.Op(0x17, 0x2A); // ldc.i4.1, ret
        return AddHelper(name, [0x00, 1, 0x02, 0x08], code, MethodImplAttributes.AggressiveInlining);
    }

    /// <summary>원래 본문을 도는지 정하는 메서드: bool Ask(int 메서드의 행). 스위치의 값이 0이면 stub이고, 아니면 엔진에 묻는다. 원래 본문이 아니면 할 일을 맡기고(<see cref="AddLending"/>) 거짓을 준다.</summary>
    int AddQuestion(string name, int mode, int enter, int entered, int lend)
    {
        var code = new Il();
        code.Op(0xFE, 0x13); // volatile.
        code.Token(0x7E, mode); // ldsfld
        code.Jump(0x3A, "ask"); // brtrue
        code.Number(ResultFormat.WayBlank);
        code.Jump(0x38, "told"); // br
        code.Label("ask");
        code.Token(0x7E, enter);
        code.Argument(0);
        code.Token(0x6F, entered); // callvirt
        code.Label("told");
        code.Store(0);
        code.Load(0);
        code.Jump(0x39, "original"); // brfalse
        code.Argument(0);
        code.Load(0);
        code.Token(0x28, lend); // call
        code.Op(0x16, 0x2A); // ldc.i4.0, ret
        code.Label("original");
        code.Op(0x17, 0x2A); // ldc.i4.1, ret
        return AddHelper(name, [0x00, 1, 0x02, 0x08], code, MethodImplAttributes.NoInlining, [0x08]);
    }

    /// <summary>
    /// 원래 메서드가 밖의 메서드에 인자 말고 넘길 것을 맡기고 찾는 메서드들: void Lend(int 메서드의 행, int 할 일), void LendPlace(nint 자리), int Take(int 메서드의 행), nint TakePlace(). 인자로 넘기면 인자가 많은
    /// 메서드의 프레임이 커진다. 부르기 바로 앞에 맡기고 불린 것이 처음에 찾지만, 그 사이에 런타임이 불린 것을 컴파일하며 제품의 다른 코드를 돌릴 수 있다(어셈블리를 찾는 처리기). 그래서 스레드마다 쌓아 두고 마지막 것부터 찾는다.
    /// 불린 것이 시작하지 못하면 맡긴 것이 남으므로, 행이 같은 것이 나올 때까지 버린다. 배열의 처음은 쌓은 것의 끝이고, 그 뒤로 셋씩 행, 할 일, 자리다. LendPlace와 TakePlace는 마지막에 맡기고 찾은 것의 자리를 다룬다.
    /// </summary>
    (int Lend, int LendPlace, int Take, int TakePlace) AddLending(int lent)
    {
        byte[] array = [0x1D, 0x18], number = [0x08];
        Il lend = new(), place = new(), take = new(), taken = new();
        lend.Token(0x7E, lent); // ldsfld
        lend.Jump(0x3A, "made"); // brtrue
        lend.Number(49);
        lend.Token(0x8D, CoreTypeRef("System", "IntPtr")); // newarr
        lend.Token(0x80, lent); // stsfld
        lend.Label("made");
        Top(lend);
        lend.Load(1);
        lend.Op(0x19, 0x58); // ldc.i4.3, add
        lend.Load(0);
        lend.Op(0x8E, 0x69); // ldlen, conv.i4
        lend.Jump(0x3F, "fits"); // blt
        lend.Token(0x7F, lent); // ldsflda
        lend.Load(0);
        lend.Op(0x8E, 0x69, 0x18, 0x5A); // ldlen, conv.i4, ldc.i4.2, mul
        lend.Token(0x28, MethodSpec(MemberRef(CoreTypeRef("System", "Array"), "Resize", [0x10, 1, 2, 0x01, 0x10, 0x1D, 0x1E, 0, 0x08]), [0x0A, 1, 0x18]));
        lend.Token(0x7E, lent);
        lend.Store(0);
        lend.Label("fits");
        for (var i = 0; i < 2; i++)
        {
            Slot(lend, i + 1);
            lend.Argument(i);
            lend.Op(0xD3, 0x9B); // conv.i, stelem.i
        }

        lend.Load(0);
        lend.Op(0x16); // ldc.i4.0
        lend.Load(1);
        lend.Op(0x19, 0x58, 0xD3, 0x9B, 0x2A); // ldc.i4.3, add, conv.i, stelem.i, ret

        Top(place);
        Slot(place, 0);
        place.Argument(0);
        place.Op(0x9B, 0x2A);

        Top(take);
        take.Label("again");
        take.Load(1);
        take.Op(0x19, 0x59); // ldc.i4.3, sub
        take.Store(1);
        Slot(take, 1);
        take.Op(0x97, 0x69); // ldelem.i, conv.i4
        take.Argument(0);
        take.Jump(0x40, "again"); // bne.un
        take.Load(0);
        take.Op(0x16);
        take.Load(1);
        take.Op(0xD3, 0x9B);
        Slot(take, 2);
        take.Op(0x97, 0x69, 0x2A);

        Top(taken);
        Slot(taken, 3);
        taken.Op(0x97, 0x2A);
        return (AddHelper("Lend", [0x00, 2, 0x01, 0x08, 0x08], lend, 0, array, number), AddHelper("LendPlace", [0x00, 1, 0x01, 0x18], place, 0, array, number),
            AddHelper("Take", [0x00, 1, 0x08, 0x08], take, 0, array, number), AddHelper("TakePlace", [0x00, 0, 0x18], taken, 0, array, number));

        // 지역 변수 0은 배열, 1은 쌓은 것의 끝
        void Top(Il code)
        {
            code.Token(0x7E, lent);
            code.Store(0);
            code.Load(0);
            code.Op(0x16, 0x97, 0x69); // ldc.i4.0, ldelem.i, conv.i4
            code.Store(1);
        }

        static void Slot(Il code, int after)
        {
            code.Load(0);
            code.Load(1);
            code.Number(after);
            code.Op(0x58); // add
        }
    }

    /// <summary>
    /// 제네릭 클래스의 인스턴스 메서드가 부를 밖의 메서드의 자리를 찾는 메서드: nint Find(object 자신, int 원래 메서드, int 밖의 메서드). 둘은 메서드의 토큰이다. 런타임은 형식 인자가 참조인 것들의 코드를 하나로 쓰므로,
    /// 이름으로 부르면 그 코드가 형식 인자를 찾아야 하고 자신을 프레임에 더 적어 둔다. 원래 코드는 그러지 않는다. 그래서 자신의 형식에서 여기서 찾고, 찾은 것은 그 형식이 살아 있는 동안 담아 둔다.
    /// </summary>
    int AddSearch(int self, Func<byte[], int> field)
    {
        int type = CoreTypeRef("System", "Type"), module = CoreTypeRef("System.Reflection", "Module"), method = CoreTypeRef("System.Reflection", "MethodBase"), info = CoreTypeRef("System.Reflection", "MethodInfo");
        int handle = CoreTypeRef("System", "RuntimeMethodHandle");
        byte[] ofType = [0x12, .. StubBody.Coded(type)], ofModule = [0x12, .. StubBody.Coded(module)], ofMethod = [0x12, .. StubBody.Coded(method)], ofInfo = [0x12, .. StubBody.Coded(info)], ofHandle = [0x11, .. StubBody.Coded(handle)];
        byte[] ofKnown = [0x15, 0x12, .. StubBody.Coded(CoreTypeRef("System.Collections.Concurrent", "ConcurrentDictionary`2")), 2, 0x08, 0x18];
        byte[] ofPlaces = [0x15, 0x12, .. StubBody.Coded(CoreTypeRef("System.Runtime.CompilerServices", "ConditionalWeakTable`2")), 2, .. ofType, .. ofKnown];
        var (kept, known, places) = (TypeSpec(ofPlaces), TypeSpec(ofKnown), field(ofPlaces));
        var code = new Il();
        code.Token(0x7E, places); // ldsfld
        code.Jump(0x3A, "made"); // brtrue
        code.Token(0x73, MemberRef(kept, ".ctor", [0x20, 0, 0x01])); // newobj
        code.Token(0x80, places); // stsfld
        code.Label("made");
        code.Argument(0);
        Call(CoreTypeRef("System", "Object"), "GetType", [0x20, 0, .. ofType]);
        code.Store(0);
        code.Token(0x7E, places);
        code.Load(0);
        Call(kept, "GetOrCreateValue", 0x20, 1, 0x13, 1, 0x13, 0);
        code.Store(1);
        code.Load(1);
        code.Argument(2);
        code.Op(0x12, 2); // ldloca.s
        Call(known, "TryGetValue", 0x20, 2, 0x02, 0x13, 0, 0x10, 0x13, 1);
        code.Jump(0x3A, "found");
        code.Token(0xD0, self); // ldtoken
        code.Token(0x28, TypeOfHandle());
        Call(type, "get_Module", [0x20, 0, .. ofModule]);
        code.Store(3);
        code.Load(3);
        code.Argument(1);
        Call(module, "ResolveMethod", [0x20, 1, .. ofMethod, 0x08]);
        Call(CoreTypeRef("System.Reflection", "MemberInfo"), "get_DeclaringType", [0x20, 0, .. ofType]);
        code.Store(4);
        code.Label("again");
        code.Load(0);
        Call(type, "get_IsConstructedGenericType", 0x20, 0, 0x02);
        code.Jump(0x39, "base"); // brfalse
        code.Load(0);
        Call(type, "GetGenericTypeDefinition", [0x20, 0, .. ofType]);
        code.Load(4);
        code.Jump(0x3B, "same"); // beq
        code.Label("base");
        code.Load(0);
        Call(type, "get_BaseType", [0x20, 0, .. ofType]);
        code.Store(0);
        code.Jump(0x38, "again"); // br
        code.Label("same");
        code.Load(3);
        code.Argument(2);
        Call(module, "ResolveMethod", [0x20, 1, .. ofMethod, 0x08]);
        code.Token(0x74, info); // castclass
        code.Load(0);
        Call(type, "GetGenericArguments", [0x20, 0, 0x1D, .. ofType]);
        Call(info, "MakeGenericMethod", [0x20, 1, .. ofInfo, 0x1D, .. ofType]);
        Call(method, "get_MethodHandle", [0x20, 0, .. ofHandle]);
        code.Store(5);
        code.Op(0x12, 5);
        code.Token(0x28, MemberRef(handle, "GetFunctionPointer", [0x20, 0, 0x18]));
        code.Store(2);
        code.Load(1);
        code.Argument(2);
        code.Load(2);
        Call(known, "set_Item", 0x20, 2, 0x01, 0x13, 0, 0x13, 1);
        code.Label("found");
        code.Load(2);
        code.Op(0x2A);
        return AddHelper("Find", [0x00, 3, 0x18, 0x1C, 0x08, 0x08], code, 0, ofType, ofKnown, [0x18], ofModule, ofType, ofHandle);

        void Call(int parent, string name, params byte[] signature) => code.Token(0x6F, MemberRef(parent, name, signature)); // callvirt
    }

    /// <summary>
    /// 원래 본문 앞에 갈림을 붙인다. 스위치의 값(<see cref="ResultFormat.SwitchMode"/>)이 0이면 stub, 1이면 원래 본문, 2면 메서드마다 엔진에 묻는다. 원래 본문이 아니면 <see cref="Change"/>가 할 일이고,
    /// 그것은 <paramref name="outside"/>가 있으면 밖의 메서드에 둔다. JIT는 메서드마다 프레임을 하나만 잡으므로, 여기에 두는 것은 원래 본문만 돌 때도 자리를 차지하고 깊은 재귀가 원래보다 일찍 스택을 넘긴다(#316).
    /// 그래서 부름만 둔다. 원래 메서드가 받은 인자 말고는 넘기는 것도 없다. <paramref name="depth"/>는 stub이 보통보다 더 쌓을 수 있는 칸 수다.
    /// JIT는 이 메서드를 부르는 쪽에 넣을 수 있다. 그러면 물을 때의 스택에 이 메서드가 없으므로, 누가 불렀는지 스택에서 보는 엔진은 물어 온 메서드와 견주어야 한다.
    /// </summary>
    public void Prepend(MethodDefinitionHandle method, MethodBodyBlock body, byte[] stub, int depth, List<byte[]> locals, byte[] localsBefore, int countBefore, Answer answer, Outside? outside)
    {
        var fields = toggle ??= AddSwitch();
        var row = MetadataTokens.GetRowNumber(method);
        var change = new Il();
        List<byte[]> inside = outside is null ? locals : [];
        List<(int From, int Length, int Handler, int HandlerLength)> own = [];
        if (outside is null)
        {
            own.Add(Change(change, row, stub, locals, countBefore, answer));
        }
        else
        {
            if (outside.Place != 0)
            {
                change.Op(0xFE);
                change.Token(0x06, outside.Place); // ldftn
                change.Token(0x28, fields.LendPlace); // call
            }

            var called = AddOutside(row, stub, depth, locals, answer, outside);
            if (outside.Found != 0)
            {
                inside.Add([0x18]);
                change.Argument(0);
                change.Token(0x20, 6 << 24 | row); // ldc.i4
                change.Token(0x20, called);
                change.Token(0x28, fields.Find);
                change.Store(countBefore);
            }

            for (var i = 0; i < answer.Arguments; i++) change.Argument(i);
            if (outside.Found != 0)
            {
                change.Load(countBefore);
                change.Token(0x29, outside.Found); // calli
            }
            else
            {
                change.Token(0x28, outside.Given.Length == 0 ? called : MethodSpec(called, outside.Given));
            }

            if (outside.Await != 0) change.Token(0x28, outside.Await);
            change.Op(0x2A); // ret
        }

        var changed = change.Done();
        var code = new Il();
        if (fields.Mode != 0)
        {
            code.Op(0xFE, 0x13); // volatile.
            code.Token(0x7E, fields.Mode); // ldsfld
            code.Number(ResultFormat.ModeOriginal);
            code.Jump(0x3B, "original"); // beq
        }

        code.Number(row);
        code.Token(0x28, answer.Silent ? fields.OriginalSilent : fields.Original);
        // 짧은 형태면 JIT가 이 메서드를 부르는 쪽에 넣을지 볼 때 덜 크게 보인다.
        if (changed.Length <= sbyte.MaxValue) code.Op(0x2D, (byte)changed.Length); // brtrue.s
        else code.Jump(0x3A, "original"); // brtrue
        var by = code.Count;
        code.Op(changed);
        code.Label("original");
        code.Op(body.GetILBytes());
        var types = inside.Count > 0 ? Row(17, [Blob([0x07, .. StubBody.Compressed(countBefore + inside.Count), .. localsBefore, .. inside.SelectMany(static l => l)])])
            : body.LocalSignature.IsNil ? 0 : MetadataTokens.GetToken(body.LocalSignature);
        bodies.Add((row, code.Done(), types, Math.Max(8 + answer.Arguments + depth, body.MaxStack), Regions([.. own.Select(r => (r.From + by, r.Length, r.Handler + by, r.HandlerLength))], body, by + changed.Length)));
    }

    /// <summary>런타임이 한 형식에서 받는 정적 메서드의 수. .NET 11에서 잰 값이고, 하나라도 넘으면 그 형식을 불러오지 못한다.</summary>
    const int MostMethods = 65_521;

    /// <summary>스위치 형식에 메서드를 더 둘 수 있는가. 그 형식을 불러오지 못하면 제품의 어느 메서드도 돌지 않는다.</summary>
    public bool HasRoom => rows[6].Count - methods < MostMethods;

    /// <summary>답을 바꾸는 일만 하는 메서드를 더하고 그 토큰을 돌려준다. JIT가 원래 메서드 안으로 다시 넣지 못하게 한다.</summary>
    int AddOutside(int method, byte[] stub, int depth, List<byte[]> locals, Answer answer, Outside outside)
    {
        var code = new Il();
        var own = Change(code, method, stub, locals, 0, answer);
        // 한 형식에 이름과 서명이 같은 메서드가 둘 있을 수 없다. 여러 형식의 것이 여기 모이므로 원래 메서드의 행을 붙인다.
        rows[6].Add([0, (uint)MethodImplAttributes.NoInlining, 0x93, String("<" + outside.Name + ">" + method.ToString(System.Globalization.CultureInfo.InvariantCulture)), Blob(outside.Signature), (uint)rows[8].Count + 1]);
        var added = 6 << 24 | rows[6].Count;
        bodies.Add((rows[6].Count, code.Done(), Row(17, [Blob([0x07, .. StubBody.Compressed(locals.Count), .. locals.SelectMany(l => l)])]), 8 + answer.Arguments + depth, Regions([own], null, 0)));
        foreach (var (index, (row, constraints)) in outside.Generics.Index())
        {
            // 메서드의 형식 인자에는 공변과 반공변이 없다.
            rows[42].Add([(uint)index, rows[42][row - 1][1] & ~3u, Code("TM", added), rows[42][row - 1][3]]);
            foreach (var constraint in constraints) rows[44].Add([(uint)rows[42].Count, Code("TD", constraint)]);
        }

        return added;
    }

    /// <summary>메서드의 서명의 토큰. 자리로 부를 때(calli) 쓴다.</summary>
    public int Signature(ReadOnlySpan<byte> signature) => Row(17, [Blob(signature)]);

    /// <summary>다른 형식 안에 든 형식을 이 어셈블리의 어디서나 쓸 수 있게 한다. 밖에 둔 메서드도 private한 형식의 답을 만들고 옮겨야 한다. 이름과 서명은 그대로이고, 더 좁아지는 형식은 없다.</summary>
    public void Widen(MetadataReader reader, TypeDefinitionHandle type)
    {
        const uint Visibility = 7, Private = 3, Family = 4, Assembly = 5, FamilyAndAssembly = 6, FamilyOrAssembly = 7;
        for (var at = type; !at.IsNil; at = reader.GetTypeDefinition(at).GetDeclaringType())
        {
            var row = rows[2][MetadataTokens.GetRowNumber(at) - 1];
            row[0] = (row[0] & ~Visibility) | (row[0] & Visibility) switch { Private or FamilyAndAssembly => Assembly, Family => FamilyOrAssembly, var same => same };
        }
    }

    /// <summary>
    /// 할 일대로 답을 바꾼다. 통째로 비우기면 stub이다. 아니면 자신을 한 번 더 불러 원래 본문을 끝까지 돌리고, 돌아온 값을 그대로 주거나 stub의 값으로 바꾼다. 그 안에서 다시 부른 제품 메서드에는 엔진이 원래 본문을
    /// 준다. 할 일과, 이름으로 부를 수 없는 자신의 자리는 맡겨 둔 것에서 찾는다. 더하는 지역 변수는 <paramref name="first"/>부터의 번호다. 예외를 잡는 영역을 돌려준다.
    /// </summary>
    (int From, int Length, int Handler, int HandlerLength) Change(Il code, int method, byte[] stub, List<byte[]> locals, int first, Answer answer)
    {
        var fields = toggle!;
        int Local(byte[] type)
        {
            locals.Add(type);
            return first + locals.Count - 1;
        }

        var isClosed = answer.Self >> 24 == 17;
        var (way, place) = (Local([0x08]), isClosed ? Local([0x18]) : 0);
        code.Number(method);
        code.Token(0x28, fields.Take); // call
        code.Store(way);
        if (isClosed)
        {
            code.Token(0x28, fields.TakePlace);
            code.Store(place);
        }

        code.Load(way);
        code.Number(ResultFormat.WayBlank);
        code.Jump(0x3B, "stub"); // beq
        var (error, other) = (Local([0x1C]), answer.Later ? Local([0x1C]) : 0);
        var isVoid = answer.Returned is [0x01];
        var result = isVoid ? 0 : Local(answer.Returned);
        List<(int Argument, int Token, int Local)> saves = [];
        foreach (var (argument, token, type) in answer.Saves)
        {
            saves.Add((argument, token, Local(type)));
            code.Argument(argument);
            code.Token(0x71, token); // ldobj
            code.Store(saves[^1].Local);
        }

        var from = code.Count;
        for (var i = 0; i < answer.Arguments; i++) code.Argument(i);
        if (isClosed)
        {
            code.Load(place);
            code.Token(0x29, answer.Self); // calli
        }
        else
        {
            code.Token(0x28, answer.Self); // call
        }

        if (answer.Await != 0) code.Token(0x28, answer.Await);
        if (!isVoid) code.Store(result);
        code.Jump(0xDD, "out"); // leave
        var handler = code.Count;
        code.Store(error);
        code.Jump(0xDD, "out");
        code.Label("out");
        var ended = code.Count;
        code.Token(0x7E, fields.Leave);
        code.Load(way);
        code.Token(0x6F, fields.Left);
        code.Load(way);
        code.Number(ResultFormat.WaySwapped);
        code.Jump(0x3B, "swapped");
        code.Token(0x7E, fields.After);
        if (answer.Later)
        {
            code.Load(result);
            code.Token(0x8C, answer.ReturnedToken); // box
        }
        else code.Op(0x14); // ldnull
        code.Op(0x14);
        code.Number(ResultFormat.WayKept);
        code.Load(error);
        code.Token(0x6F, fields.Given);
        if (answer.Later) code.Token(0xA5, answer.ReturnedToken); // unbox.any
        else
        {
            code.Op(0x26); // pop
            if (!isVoid) code.Load(result);
        }

        code.Op(0x2A); // ret
        code.Label("swapped");
        foreach (var (argument, token, local) in saves)
        {
            code.Argument(argument);
            code.Load(local);
            code.Token(0x81, token); // stobj
        }

        if (answer.Later)
        {
            code.Op(stub.AsSpan()[..^1]);
            code.Token(0x8C, answer.ReturnedToken);
            code.Store(other);
            code.Token(0x7E, fields.After);
            code.Load(result);
            code.Token(0x8C, answer.ReturnedToken);
            code.Load(other);
            code.Number(ResultFormat.WaySwapped);
            code.Load(error);
            code.Token(0x6F, fields.Given);
            code.Token(0xA5, answer.ReturnedToken);
            code.Op(0x2A);
        }

        code.Label("stub");
        code.Op(stub);
        return (from, handler - from, handler, ended - handler);
    }

    /// <summary>
    /// 스위치의 정적 생성자. 제품의 코드가 처음 도는 순간에(모듈 초기화 메서드라도) 엔진이 이 어셈블리의 스위치를 정하게 한다. 엔진이 밖에서 필드에 값을 넣으면, 그 일이 모듈 초기화를 돌려
    /// 스위치가 정해지기 전의 본문이 돈다.
    /// </summary>
    void AddSwitchInitializer(int own, byte[] action)
    {
        var code = new Il();
        var spec = TypeSpec(action);
        code.Token(0x72, UserString(ResultFormat.SwitchKey)); // ldstr
        code.Token(0x28, MemberRef(CoreTypeRef("System", "AppContext"), "GetData", [0x00, 1, 0x1C, 0x0E]));
        code.Op(0x25); // dup
        code.Jump(0x39, "none"); // 엔진이 없으면 그대로 둔다
        code.Token(0x74, spec); // castclass
        code.Token(0xD0, own); // ldtoken
        code.Token(0x28, TypeOfHandle());
        code.Token(0x6F, MemberRef(spec, "Invoke", [0x20, 1, 0x01, 0x13, 0]));
        code.Op(0x2A);
        code.Label("none");
        code.Op(0x26, 0x2A);
        rows[6].Add([0, 0, 0x1891, String(".cctor"), Blob([0x00, 0x00, 0x01]), (uint)rows[8].Count + 1]);
        bodies.Add((rows[6].Count, code.Done(), 0, 3, []));
    }

    /// <summary>Type.GetTypeFromHandle</summary>
    int TypeOfHandle() => MemberRef(CoreTypeRef("System", "Type"), "GetTypeFromHandle",
        [0x00, 1, 0x12, .. StubBody.Coded(CoreTypeRef("System", "Type")), 0x11, .. StubBody.Coded(CoreTypeRef("System", "RuntimeTypeHandle"))]);

    /// <summary>
    /// 정적 생성자가 시작과 끝을 엔진에 알리게 한다. 엔진이 바깥 부름이라고 하면 자신을 한 번 더 불러 원래 본문을 돌리고(ECMA-335 II.10.5.3.1은 코드가 직접 부르는 것을 허용한다),
    /// 예외도 엔진에 넘긴다. 런타임이 예외를 보면 그 형식은 프로세스가 끝날 때까지 쓸 수 없다. 엔진이 예외를 돌려주면 그래야 하는 것이므로 던진다. <paramref name="self"/>는 이 정적 생성자의 토큰, <paramref name="type"/>은 그 형식의 토큰이다.
    /// </summary>
    public void WatchInitializer(MethodDefinitionHandle method, MethodBodyBlock body, byte[] localsBefore, int countBefore, int type, int self)
    {
        var code = new Il();
        byte[] function = [0x15, 0x12, .. StubBody.Coded(CoreTypeRef("System", "Func`3")), 3, 0x1C, 0x1C, 0x1C], thrown = [0x12, .. StubBody.Coded(CoreTypeRef("System", "Exception"))];
        var spec = TypeSpec(function);
        var invoked = MemberRef(spec, "Invoke", [0x20, 2, 0x13, 2, 0x13, 0, 0x13, 1]);
        var (told, error) = (countBefore, countBefore + 1);
        void Type()
        {
            code.Load(told);
            code.Token(0xD0, type); // ldtoken
            code.Token(0x28, TypeOfHandle());
        }

        code.Token(0x72, UserString(ResultFormat.StaticKey)); // ldstr
        code.Token(0x28, MemberRef(CoreTypeRef("System", "AppContext"), "GetData", [0x00, 1, 0x1C, 0x0E]));
        code.Token(0x74, spec); // castclass
        code.Store(told);
        code.Load(told);
        code.Jump(0x39, "own"); // brfalse
        Type();
        code.Op(0x14); // ldnull
        code.Token(0x6F, invoked); // callvirt
        code.Jump(0x39, "own");
        var from = code.Count;
        code.Token(0x28, self); // call
        code.Jump(0xDD, "ended"); // leave
        var handler = code.Count;
        code.Store(error);
        code.Jump(0xDD, "ended");
        code.Label("ended");
        var ended = code.Count;
        Type();
        code.Load(error);
        code.Op(0x25); // dup
        code.Jump(0x3A, "failed"); // brtrue
        code.Op(0x26); // pop
        code.Token(0x72, UserString(""));
        code.Label("failed");
        code.Token(0x6F, invoked);
        code.Store(error);
        code.Load(error);
        code.Jump(0x39, "done");
        // 던진 자리를 지킨다: throw로 다시 던지면 사용자가 보는 스택에서 그 정적 생성자의 안쪽이 사라진다.
        code.Load(error);
        code.Token(0x74, CoreTypeRef("System", "Exception"));
        code.Token(0x28, MemberRef(CoreTypeRef("System.Runtime.ExceptionServices", "ExceptionDispatchInfo"), "Throw", [0x00, 1, 0x01, .. thrown]));
        code.Label("done");
        code.Op(0x2A); // ret
        code.Label("own");
        var by = code.Count;
        code.Op(body.GetILBytes());
        byte[] signature = [0x07, .. StubBody.Compressed(countBefore + 2), .. localsBefore, .. function, 0x1C];
        bodies.Add((MetadataTokens.GetRowNumber(method), code.Done(), Row(17, [Blob(signature)]), Math.Max(8, body.MaxStack), Regions([(from, handler - from, handler, ended - handler)], body, by)));
    }

    /// <summary>IL 한 토막. 뛰어갈 곳은 이름으로 적고, 다 쓴 뒤에 거리로 바꾼다.</summary>
    sealed class Il
    {
        readonly List<byte> bytes = [];
        readonly List<(int At, string To)> jumps = [];
        readonly Dictionary<string, int> labels = [with(StringComparer.Ordinal)];

        public int Count => bytes.Count;

        public void Op(params ReadOnlySpan<byte> operation) => bytes.AddRange(operation);

        public void Token(byte operation, int token)
        {
            bytes.Add(operation);
            Span<byte> written = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(written, token);
            bytes.AddRange(written);
        }

        /// <summary>긴 형태의 갈림.</summary>
        public void Jump(byte operation, string to)
        {
            jumps.Add((bytes.Count + 1, to));
            Token(operation, 0);
        }

        public void Label(string name) => labels.Add(name, bytes.Count);

        /// <summary>ldc.i4의 가장 짧은 형태.</summary>
        public void Number(int value)
        {
            if (value is >= 0 and <= 8) bytes.Add((byte)(0x16 + value));
            else if (value is >= sbyte.MinValue and <= sbyte.MaxValue) Op(0x1F, (byte)value);
            else Token(0x20, value);
        }

        public void Argument(int at) => Variable(at, 0x02, 0x0E, 0x09);

        public void Load(int local) => Variable(local, 0x06, 0x11, 0x0C);

        public void Store(int local) => Variable(local, 0x0A, 0x13, 0x0E);

        /// <summary>ldarg, ldloc, stloc: 앞의 넷은 1바이트, 255까지는 2바이트, 그 뒤는 4바이트다.</summary>
        void Variable(int at, byte first, byte near, byte far)
        {
            if (at < 4) bytes.Add((byte)(first + at));
            else if (at <= byte.MaxValue) Op(near, (byte)at);
            else Op(0xFE, far, (byte)at, (byte)(at >> 8));
        }

        public byte[] Done()
        {
            byte[] done = [.. bytes];
            foreach (var (at, to) in jumps) BinaryPrimitives.WriteInt32LittleEndian(done.AsSpan(at), labels[to] - at - 4);
            return done;
        }
    }

    /// <summary>예외 영역의 표(II.25.4.6). 앞에 붙인 <paramref name="own"/>과, <paramref name="by"/>만큼 밀린 원래 것이다. 새 메서드에는 원래 것이 없다.</summary>
    byte[] Regions(List<(int From, int Length, int Handler, int HandlerLength)> own, MethodBodyBlock? body, int by)
    {
        ImmutableArray<ExceptionRegion> before = body?.ExceptionRegions ?? [];
        if (before.Length + own.Count == 0) return [];
        var regions = new BlobBuilder();
        regions.WriteInt32(((before.Length + own.Count) * 24 + 4) << 8 | 0x41);
        foreach (var (from, length, handler, handlerLength) in own)
            foreach (var value in (int[])[0, from, length, handler, handlerLength, CoreTypeRef("System", "Object")]) regions.WriteInt32(value);
        foreach (var r in before)
        {
            regions.WriteInt32((int)r.Kind);
            regions.WriteInt32(r.TryOffset + by);
            regions.WriteInt32(r.TryLength);
            regions.WriteInt32(r.HandlerOffset + by);
            regions.WriteInt32(r.HandlerLength);
            regions.WriteInt32(r.Kind == ExceptionRegionKind.Filter ? r.FilterOffset + by : r.Kind == ExceptionRegionKind.Catch ? MetadataTokens.GetToken(r.CatchType) : 0);
        }

        return regions.ToArray();
    }

    public int TypeSpec(ReadOnlySpan<byte> signature) => Row(27, [Blob(signature)]);

    /// <summary>형식 참조 <paramref name="like"/>와 같은 곳(어셈블리)에 있는 다른 형식의 참조.</summary>
    public int TypeRefNear(TypeReferenceHandle like, string space, string name) =>
        Row(1, [rows[1][MetadataTokens.GetRowNumber(like) - 1][0], String(name), String(space)]);

    /// <summary>
    /// 런타임의 핵심 어셈블리(System.Private.CoreLib)에 있는 형식의 참조. 요청한 버전보다 높은 런타임은 늘 받아들이므로 버전은 .NET Core의 처음 것이다.
    /// </summary>
    public int CoreTypeRef(string space, string name) => FrameworkTypeRef("System.Private.CoreLib", space, name);

    public int FrameworkTypeRef(string library, string space, string name)
    {
        var row = Row(35, [4, 0, 0, 0, 0, library == "System.Private.CoreLib" ? Blob([0x7C, 0xEC, 0x85, 0xD7, 0xBE, 0xA7, 0x79, 0x8E]) : 0, String(library), 0, 0]);
        return Row(1, [Code("RS", row), String(name), String(space)]);
    }

    /// <summary>멤버 참조. <paramref name="parent"/>는 TypeRef나 TypeSpec의 토큰이다.</summary>
    public int MemberRef(int parent, string name, ReadOnlySpan<byte> signature) => Row(10, [Code("MP", parent), String(name), Blob(signature)]);

    public int MethodSpec(int memberRef, ReadOnlySpan<byte> instantiation) => Row(43, [Code("MD", memberRef), Blob(instantiation)]);

    /// <summary>정적 메서드를 더하고 그 토큰을 돌려준다. 더한 메서드는 모두 새 형식 하나에 있다.</summary>
    /// <param name="filter">예외를 걸러 보는(filter) 영역 하나. 없으면 null이다.</param>
    public int AddMethod(string name, ReadOnlySpan<byte> signature, byte[] code, int stack, byte[]? locals = null, (int From, int Length, int Filter, int Handler, int HandlerLength)? filter = null)
    {
        // 형식의 메서드는 제 시작부터 다음 형식의 시작까지이므로, 마지막에 더한 형식이 마지막에 더한 메서드를 모두 갖는다.
        if (holder == 0) holder = Row(2, [0x180, String("<ProofmarkDisk>"), 0, Code("TD", CoreTypeRef("System", "Object")), (uint)rows[4].Count + 1, (uint)rows[6].Count + 1]);
        rows[6].Add([0, 0, 0x93, String(name), Blob(signature), (uint)rows[8].Count + 1]);
        var regions = new BlobBuilder();
        if (filter is var (from, length, at, handler, handlerLength))
            foreach (var value in (int[])[(24 + 4) << 8 | 0x41, (int)ExceptionRegionKind.Filter, from, length, handler, handlerLength, at]) regions.WriteInt32(value);
        bodies.Add((rows[6].Count, code, locals is { Length: > 0 } ? Row(17, [Blob(locals)]) : 0, stack, regions.ToArray()));
        return 6 << 24 | rows[6].Count;
    }

    /// <summary>ldstr에 쓸 문자열의 토큰.</summary>
    public int UserString(string text)
    {
        if (userStrings.TryGetValue(text, out var token)) return token;
        if (streams.All(s => s.Name != "#US")) streams.Add(("#US", [0, 0, 0, 0]));
        token = 0x70 << 24 | (HeapSize("#US") + newUserStrings.Count);
        var bytes = Encoding.Unicode.GetBytes(text);
        var length = new BlobBuilder();
        length.WriteCompressedInteger(bytes.Length + 1);
        newUserStrings.AddRange([.. length.ToArray(), .. bytes, 0]);
        return userStrings[text] = token;
    }

    /// <summary>본문의 한 자리(RVA)에서 명령의 바이트와 토큰을 같은 길이로 바꾼다.</summary>
    public void Patch(int rva, byte[] operation, int token) => patches.Add((OffsetOf(rva), operation, token));

    /// <summary>RVA가 가리키는 원래 이미지의 파일 오프셋.</summary>
    public int OffsetOf(int rva)
    {
        var section = headers.SectionHeaders[headers.GetContainingSectionIndex(rva)];
        return rva - section.VirtualAddress + section.PointerToRawData;
    }

    /// <summary>행 하나를 테이블 끝에 더하고 그 토큰을 돌려준다. 같은 행을 이미 더했으면 그것을 쓴다.</summary>
    int Row(int table, uint[] values)
    {
        var key = table + ":" + string.Join(',', values);
        if (added.TryGetValue(key, out var token)) return token;
        rows[table].Add(values);
        return added[key] = (table << 24) | rows[table].Count;
    }

    /// <summary>토큰을 부호화한 토큰으로.</summary>
    public static uint Code(string kind, int token)
    {
        var (bits, tables) = Coded[kind];
        return ((uint)token & 0xFFFFFF) << bits | (uint)Array.IndexOf(tables, token >>> 24);
    }

    uint String(string text)
    {
        if (strings.TryGetValue(text, out var offset)) return offset;
        offset = (uint)(HeapSize("#Strings") + newStrings.Count);
        newStrings.AddRange(Encoding.UTF8.GetBytes(text));
        newStrings.Add(0);
        return strings[text] = offset;
    }

    uint Blob(ReadOnlySpan<byte> bytes)
    {
        var key = Convert.ToHexString(bytes);
        if (blobs.TryGetValue(key, out var offset)) return offset;
        offset = (uint)(HeapSize("#Blob") + newBlobs.Count);
        var length = new BlobBuilder();
        length.WriteCompressedInteger(bytes.Length);
        newBlobs.AddRange(length.ToArray());
        newBlobs.AddRange(bytes);
        return blobs[key] = offset;
    }

    // ---- 테이블 ----

    /// <summary>열 하나의 폭(바이트). <paramref name="count"/>는 테이블마다 행의 수다.</summary>
    static int Width(string column, Func<int, int> count, int heaps) => column switch
    {
        "2" => 2,
        "4" => 4,
        "s" => (heaps & StringHeapFlag) != 0 ? 4 : 2,
        "g" => (heaps & GuidHeapFlag) != 0 ? 4 : 2,
        "b" => (heaps & BlobHeapFlag) != 0 ? 4 : 2,
        _ when Coded.TryGetValue(column, out var coded) => coded.Tables.Max(t => t < 0 ? 0 : count(t)) < 1 << (16 - coded.Bits) ? 2 : 4,
        _ => count(int.Parse(column.AsSpan(1), System.Globalization.CultureInfo.InvariantCulture)) < 1 << 16 ? 2 : 4,
    };

    void ReadRows(byte[] tables, MetadataReader reader)
    {
        int heaps = tables[6];
        var present = BinaryPrimitives.ReadUInt64LittleEndian(tables.AsSpan(8));
        var counts = new int[TableCount];
        var at = 24;
        for (var table = 0; table < 64; table++)
        {
            if ((present >> table & 1) == 0) continue;
            if (table >= TableCount) throw new BadImageFormatException("The assembly has an unknown metadata table.");
            counts[table] = BinaryPrimitives.ReadInt32LittleEndian(tables.AsSpan(at));
            at += 4;
        }

        if ((heaps & ExtraDataFlag) != 0) at += 4;
        for (var table = 0; table < TableCount; table++)
        {
            int[] widths = [.. Columns[table].Select(column => Width(column, t => counts[t], heaps))];
            if (counts[table] > 0 && widths.Sum() != reader.GetTableRowSize((TableIndex)table))
                throw new BadImageFormatException($"Metadata table {table} has an unexpected row size.");
            rows[table] = [with(counts[table])];
            for (var row = 0; row < counts[table]; row++)
            {
                var values = new uint[widths.Length];
                for (var i = 0; i < widths.Length; i++)
                {
                    values[i] = widths[i] == 2 ? BinaryPrimitives.ReadUInt16LittleEndian(tables.AsSpan(at)) : BinaryPrimitives.ReadUInt32LittleEndian(tables.AsSpan(at));
                    at += widths[i];
                }

                rows[table].Add(values);
            }
        }
    }

    /// <summary>
    /// 형식 인자의 표는 임자의 차례여야 한다(II.22.20). 더한 메서드의 것은 대개 맨 뒤지만, 메서드보다 형식이 많은 어셈블리에서는 뒤쪽 제네릭 형식의 것보다 앞이다. 그러면 다시 세우고, 형식 인자를 가리키는 표(제약과
    /// 특성)도 고쳐 세운다. 본문이 형식 인자를 토큰으로 가리키는 일은 없다.
    /// </summary>
    void SortGenerics()
    {
        const int Attributes = 12, Parameters = 42, Constraints = 44;
        if (rows[Parameters].Zip(rows[Parameters].Skip(1)).All(static pair => pair.First[2] <= pair.Second[2])) return;
        var parameters = Sort(Parameters, owner: 2);
        foreach (var constraint in rows[Constraints]) constraint[0] = parameters[constraint[0]];
        var constraints = Sort(Constraints, owner: 0);
        foreach (var attribute in rows[Attributes])
            attribute[0] = (attribute[0] & 31) switch { 19 => parameters[attribute[0] >> 5] << 5 | 19, 20 => constraints[attribute[0] >> 5] << 5 | 20, _ => attribute[0] };
        Sort(Attributes, owner: 0);
    }

    /// <summary>테이블을 <paramref name="owner"/> 열의 차례로 둔다. 임자가 같은 것끼리는 앞의 차례를 지킨다. 행 번호마다 새 행 번호를 준다.</summary>
    uint[] Sort(int table, int owner)
    {
        var sorted = rows[table].Index().OrderBy(row => row.Item[owner]).ToArray();
        var moved = new uint[sorted.Length + 1];
        foreach (var (now, (was, _)) in sorted.Index()) moved[was + 1] = (uint)now + 1;
        rows[table] = [.. sorted.Select(static row => row.Item)];
        return moved;
    }

    byte[] WriteRows(int strings, int guids, int blobs)
    {
        SortGenerics();
        var heaps = (strings >= 1 << 16 ? StringHeapFlag : 0) | (guids / 16 >= 1 << 16 ? GuidHeapFlag : 0) | (blobs >= 1 << 16 ? BlobHeapFlag : 0);
        var present = 0UL;
        for (var table = 0; table < TableCount; table++) if (rows[table].Count > 0) present |= 1UL << table;
        var written = new BlobBuilder();
        written.WriteBytes(tablesHeader, 0, 6);
        written.WriteByte((byte)heaps);
        written.WriteByte(tablesHeader[7]);
        written.WriteUInt64(present);
        written.WriteBytes(tablesHeader, 16, 8);
        foreach (var table in rows) if (table.Count > 0) written.WriteInt32(table.Count);
        for (var table = 0; table < TableCount; table++)
        {
            int[] widths = [.. Columns[table].Select(column => Width(column, t => rows[t].Count, heaps))];
            foreach (var row in rows[table])
            {
                for (var i = 0; i < widths.Length; i++)
                {
                    if (widths[i] == 2) written.WriteUInt16(checked((ushort)row[i]));
                    else written.WriteUInt32(row[i]);
                }
            }
        }

        written.Align(4);
        return written.ToArray();
    }

    // ---- 쓰기 ----

    /// <summary>이 컴퓨터의 기계 종류. stub 호스트는 이 CLI와 같은 컴퓨터에서 돈다.</summary>
    static Machine Here => RuntimeInformation.ProcessArchitecture switch
    {
        Architecture.Arm64 => Machine.Arm64,
        Architecture.LoongArch64 => Machine.LoongArch64,
        Architecture.RiscV64 => Machine.RiscV64,
        Architecture.X86 => Machine.I386,
        Architecture.Arm => Machine.ArmThumb2,
        _ => Machine.Amd64,
    };

    public byte[] Build()
    {
        var pe = headers.PEHeader!;
        var sectionRva = Align(headers.SectionHeaders.Max(s => s.VirtualAddress + Math.Max(s.VirtualSize, s.SizeOfRawData)), pe.SectionAlignment);

        // 새 절: 본문(fat 형식, II.25.4.3)이 앞이고 메타데이터가 뒤다.
        var section = new BlobBuilder();
        foreach (var (method, code, locals, stack, regions) in bodies)
        {
            section.Align(4);
            rows[6][method - 1][0] = (uint)(sectionRva + section.Count);
            section.WriteUInt16((ushort)(regions.Length > 0 ? 0x301B : 0x3013)); // 머리의 크기 3(4바이트 단위), InitLocals, fat
            section.WriteUInt16((ushort)stack);
            section.WriteInt32(code.Length);
            section.WriteInt32(locals);
            section.WriteBytes(code);
            if (regions.Length == 0) continue;
            section.Align(4);
            section.WriteBytes(regions);
        }

        section.Align(4);
        var metadataRva = sectionRva + section.Count;
        var metadata = Metadata();
        section.WriteBytes(metadata);

        // 절의 머리를 더할 자리가 없으면 머리 영역을 늘리고 뒤의 바이트를 그만큼 민다. RVA는 그대로다.
        var sectionTable = headers.PEHeaderStartOffset + headers.CoffHeader.SizeOfOptionalHeader;
        var headerEnd = sectionTable + (headers.SectionHeaders.Length + 1) * SectionHeaderSize;
        var headerSize = Align(Math.Max(headerEnd, pe.SizeOfHeaders), pe.FileAlignment);
        if (headerSize > headers.SectionHeaders.Min(s => s.VirtualAddress)) throw new BadImageFormatException("The assembly has no room for one more section.");
        var shift = headerSize - pe.SizeOfHeaders;
        var rawStart = Align(original.Length + shift, pe.FileAlignment);
        var rawSize = Align(section.Count, pe.FileAlignment);
        var image = new byte[rawStart + rawSize];
        original.AsSpan(0, pe.SizeOfHeaders).CopyTo(image);
        original.AsSpan(pe.SizeOfHeaders).CopyTo(image.AsSpan(headerSize));
        section.ToArray().CopyTo(image, rawStart);
        foreach (var (offset, operation, token) in patches)
        {
            operation.CopyTo(image, offset + shift);
            BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(offset + shift + operation.Length), token);
        }

        void Put(int offset, int value) => BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(offset), value);
        void Move(int offset)
        {
            if (BinaryPrimitives.ReadInt32LittleEndian(image.AsSpan(offset)) is > 0 and var pointer) Put(offset, pointer + shift);
        }

        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(headers.CoffHeaderStartOffset + 2), (ushort)(headers.SectionHeaders.Length + 1));
        Put(headers.PEHeaderStartOffset + 56, Align(sectionRva + section.Count, pe.SectionAlignment)); // SizeOfImage
        Put(headers.PEHeaderStartOffset + 60, headerSize); // SizeOfHeaders
        Put(headers.PEHeaderStartOffset + 64, 0); // CheckSum
        var directories = headers.PEHeaderStartOffset + (pe.Magic == PEMagic.PE32Plus ? 112 : 96);
        image.AsSpan(directories + 4 * 8, 8).Clear(); // Authenticode 서명은 바뀐 파일의 것이 아니다
        for (var i = 0; i < headers.SectionHeaders.Length; i++) Move(sectionTable + i * SectionHeaderSize + 20);

        var added = image.AsSpan(sectionTable + headers.SectionHeaders.Length * SectionHeaderSize, SectionHeaderSize);
        added.Clear();
        ".pmstub"u8.CopyTo(added);
        BinaryPrimitives.WriteInt32LittleEndian(added[8..], section.Count);
        BinaryPrimitives.WriteInt32LittleEndian(added[12..], sectionRva);
        BinaryPrimitives.WriteInt32LittleEndian(added[16..], rawSize);
        BinaryPrimitives.WriteInt32LittleEndian(added[20..], rawStart);
        BinaryPrimitives.WriteUInt32LittleEndian(added[36..], (uint)(SectionCharacteristics.ContainsInitializedData | SectionCharacteristics.MemRead));

        // 디버그 디렉터리의 항목(28바이트)은 파일 오프셋도 담는다.
        if (pe.DebugTableDirectory.Size > 0 && headers.TryGetDirectoryOffset(pe.DebugTableDirectory, out var debug))
            for (var entry = 0; entry < pe.DebugTableDirectory.Size / 28; entry++) Move(debug + shift + entry * 28 + 24);

        var header = headers.CorHeaderStartOffset + shift;
        Put(header + 8, metadataRva);
        Put(header + 12, metadata.Length);
        if (headers.CorHeader!.ManagedNativeHeaderDirectory.Size == 0) return image;

        // 미리 컴파일한 네이티브 코드(ReadyToRun)가 남으면 런타임이 새 IL 대신 그것을 돌린다. 지우고 나면 IL만 남으므로 그렇게 적는다. Windows 말고는 그 코드의 기계 종류에 OS도 섞여 있고
        // 예외와 재배치의 표는 IL에 없는 것이라, 남겨 두면 Linux와 macOS의 런타임이 이 어셈블리를 읽지 않는다.
        image.AsSpan(header + 64, 8).Clear();
        if (!Enum.IsDefined(headers.CoffHeader.Machine)) BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(headers.CoffHeaderStartOffset), (ushort)Here);
        Put(header + 16, (int)((headers.CorHeader.Flags & ~CorFlags.ILLibrary) | CorFlags.ILOnly));
        Put(headers.PEHeaderStartOffset + 16, 0); // AddressOfEntryPoint
        for (var i = 0; i < pe.NumberOfRvaAndSizes; i++)
            if (i is not (2 or 6 or 14)) image.AsSpan(directories + i * 8, 8).Clear(); // 자원, 디버그, CLI의 머리만 남긴다
        return image;
    }

    byte[] Metadata()
    {
        while (newStrings.Count % 4 != 0) newStrings.Add(0);
        while (newBlobs.Count % 4 != 0) newBlobs.Add(0);
        while (newUserStrings.Count % 4 != 0) newUserStrings.Add(0);
        List<(string Name, byte[] Bytes)> written = [.. streams.Select(s => s.Name switch
        {
            "#Strings" => (s.Name, [.. s.Bytes, .. newStrings]),
            "#Blob" => (s.Name, [.. s.Bytes, .. newBlobs]),
            "#US" => (s.Name, [.. s.Bytes, .. newUserStrings]),
            _ => s,
        })];
        int Size(string name) => written.FirstOrDefault(s => s.Name == name).Bytes?.Length ?? 0;
        var tables = written.FindIndex(s => s.Name == "#~");
        written[tables] = ("#~", WriteRows(Size("#Strings"), Size("#GUID"), Size("#Blob")));

        var metadata = new BlobBuilder();
        // 문자열이 하나도 없던 어셈블리에는 #US를 더했을 수 있다.
        metadata.WriteBytes(root, 0, root.Length - 2);
        metadata.WriteUInt16((ushort)written.Count);
        var offset = root.Length + written.Sum(s => 8 + Align(s.Name.Length + 1, 4));
        foreach (var (name, bytes) in written)
        {
            metadata.WriteInt32(offset);
            metadata.WriteInt32(bytes.Length);
            metadata.WriteBytes(Encoding.ASCII.GetBytes(name.PadRight(Align(name.Length + 1, 4), '\0')));
            offset += Align(bytes.Length, 4);
        }

        foreach (var (_, bytes) in written)
        {
            metadata.WriteBytes(bytes);
            metadata.Align(4);
        }

        return metadata.ToArray();
    }

    static int Align(int value, int alignment) => (value + alignment - 1) / alignment * alignment;
}
