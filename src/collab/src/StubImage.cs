using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Text;

namespace Proofmark.Cli;

/// <summary>본문에 적을 토큰을 주는 것. 같은 것을 다시 물으면 같은 토큰이다.</summary>
internal interface ITokens
{
    int TypeSpec(ReadOnlySpan<byte> signature);

    /// <summary>형식 참조 <paramref name="like"/>와 같은 곳(어셈블리)에 있는 다른 형식의 참조.</summary>
    int TypeRefNear(TypeReferenceHandle like, string space, string name);

    /// <summary>런타임의 핵심 어셈블리(System.Private.CoreLib)에 있는 형식의 참조.</summary>
    int CoreTypeRef(string space, string name);

    int FrameworkTypeRef(string library, string space, string name);

    /// <summary>이 CLI에 있는 공개 형식의 참조.</summary>
    int ToolTypeRef(Type type);

    /// <summary>멤버 참조. <paramref name="parent"/>는 TypeRef나 TypeSpec의 토큰이다.</summary>
    int MemberRef(int parent, string name, ReadOnlySpan<byte> signature);

    int MethodSpec(int memberRef, ReadOnlySpan<byte> instantiation);

    int UserString(string text);
}

/// <summary>
/// 어셈블리 이미지 하나에서 메서드 본문 일부만 바꾼 새 이미지를 만든다(#226, <see cref="EngineStubs"/>와 <see cref="DiskProbe"/>가 쓴다). 형식은 ECMA-335 II.22~II.25이고 읽기는 SDK의
/// System.Reflection.Metadata로 한다.
/// 원래의 바이트는 거의 그대로 둔다: 새 본문과 새 메타데이터를 담은 절 하나를 뒤에 붙이고, 헤더가 그것을 가리키게 한다. 메타데이터에는 행을 테이블 끝에만
/// 더하므로(차례가 있는 테이블은 하나이고, 거기에서도 새 행은 끝에 온다) 있던 토큰, 힙의 오프셋, 바꾸지 않은 본문, 리소스, 상수 데이터가 모두 제자리에 있다. MetadataBuilder로
/// 어셈블리를 처음부터 다시 쓰면 그것들을 하나씩 옮겨야 하고, 빠뜨린 것이 stub 실행의 예외가 되어 올바른 property가 증명되지 않는다.
/// 행과 힙이 늘면 인덱스의 폭(2바이트나 4바이트)이 바뀔 수 있어 테이블은 다시 부호화한다. 같은 입력과 같은 순서의 호출은 늘 같은 바이트다.
/// </summary>
internal sealed class StubImage : ITokens
{
    /// <summary>바꾼 본문이 돌 때마다 <see cref="WrongCode.HasRun"/>에 적는가.</summary>
    public bool TellsRun { get; init; }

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
    /// 답을 돌려주는 자리(ret)마다 그 앞에 <paramref name="code"/>를 끼운다. 스택에 있는 답을 받아 같은 형식의 답을 남기는 코드다. ret는 예외 영역 밖에만 있으므로(III.3.57) 끼운 것도 밖이다.
    /// 짧은 갈림은 거리가 늘어 넘칠 수 있어 모두 긴 것으로 바꾼다. 꼬리 부름(tail.) 바로 뒤의 ret에는 아무것도 끼울 수 없으므로(III.2.4) 그 부름 앞에 <paramref name="unseen"/>을 둔다.
    /// </summary>
    public void BeforeReturns(MethodDefinitionHandle method, MethodBodyBlock body, byte[] code, byte[] unseen)
    {
        var il = body.GetILBytes()!;
        var moved = new int[il.Length + 1];
        List<byte> written = [with(il.Length * 2)];
        List<(int At, int From, int To)> jumps = [];
        var bare = -1;
        for (var at = 0; at < il.Length;)
        {
            var start = at;
            moved[start] = written.Count;
            var operation = il[at++] is 0xFE ? 0xFE00 | il[at++] : il[at - 1];
            var end = at + (operation == 0x45 ? 4 + 4 * BitConverter.ToInt32(il, at) : DiskProbe.OperandSize(operation));
            if (operation == 0xFE14) // tail.
            {
                written.AddRange(unseen);
                bare = end + 5;
            }
            else if (operation == 0x2A && start != bare) written.AddRange(code);

            if (operation is (>= 0x2B and <= 0x37) or 0xDE)
            {
                written.Add((byte)(operation == 0xDE ? 0xDD : operation + 0x0D));
                jumps.Add((written.Count, written.Count + 4, end + (sbyte)il[at]));
                written.AddRange([0, 0, 0, 0]);
            }
            else
            {
                written.AddRange(il.AsSpan(start, end - start));
                if (operation is (>= 0x38 and <= 0x44) or 0xDD) jumps.Add((written.Count - 4, written.Count, end + BitConverter.ToInt32(il, at)));
                else if (operation == 0x45) // switch
                    for (var place = at + 4; place < end; place += 4) jumps.Add((written.Count - (end - place), written.Count, end + BitConverter.ToInt32(il, place)));
            }

            at = end;
        }

        moved[il.Length] = written.Count;
        byte[] done = [.. written];
        foreach (var (at, from, to) in jumps) BinaryPrimitives.WriteInt32LittleEndian(done.AsSpan(at), moved[to] - from);
        bodies.Add((MetadataTokens.GetRowNumber(method), done, body.LocalSignature.IsNil ? 0 : MetadataTokens.GetToken(body.LocalSignature), Math.Max(8, body.MaxStack + 2), Regions([], body, at => moved[at])));
    }

    /// <summary>
    /// 답만 바꿀 때 쓸 것(<see cref="ResultFormat.WaySwapped"/>). Self는 이 메서드 자신을 부를 토큰, Later는 답이 작업이라 끝난 뒤에 바꾸는가, Saves는 되돌릴 ref 인자(번호, 형식의 토큰, 서명), Await는 자신이
    /// 돌려준 작업을 기다릴 메서드의 토큰, Silent는 답이 없는가다.
    /// </summary>
    public sealed record Answer(int Self, int Arguments, byte[] Returned, int ReturnedToken, bool Later, List<(int Argument, int Token, byte[] Type)> Saves, int Await = 0, bool Silent = false);

    /// <summary>스위치 형식(<see cref="ResultFormat.SwitchType"/>)의 필드와 그 Invoke의 토큰.</summary>
    sealed record Switch(int Mode, int Enter, int EnterSilent, int Entered, int Leave, int Left, int After, int Given);

    Switch? toggle;

    Switch AddSwitch()
    {
        var self = Row(2, [0x181, String(ResultFormat.SwitchType), 0, Code("TD", CoreTypeRef("System", "Object")), (uint)rows[4].Count + 1, (uint)rows[6].Count + 1]);
        byte[] number = Generic("Func", 0x08, 0x08), act = Generic("Action", 0x08), last = Generic("Func", 0x1C, 0x1C, 0x08, 0x1C, 0x1C);
        var added = new Switch(Static(ResultFormat.SwitchMode, [0x08]), Static(ResultFormat.SwitchEnter, number), Static(ResultFormat.SwitchEnterSilent, number),
            MemberRef(TypeSpec(number), "Invoke", [0x20, 1, 0x13, 1, 0x13, 0]), Static(ResultFormat.SwitchLeave, act), MemberRef(TypeSpec(act), "Invoke", [0x20, 1, 0x01, 0x13, 0]),
            Static(ResultFormat.SwitchAfter, last), MemberRef(TypeSpec(last), "Invoke", [0x20, 4, 0x13, 4, 0x13, 0, 0x13, 1, 0x13, 2, 0x13, 3]));
        AddSwitchInitializer(self, Generic("Action", 0x1C));
        return added;

        byte[] Generic(string name, params byte[] arguments) => [0x15, 0x12, .. StubBody.Coded(CoreTypeRef("System", name + "`" + arguments.Length)), (byte)arguments.Length, .. arguments];

        int Static(string name, byte[] type)
        {
            rows[4].Add([0x16, String(name), Blob([0x06, .. type])]);
            return 4 << 24 | rows[4].Count;
        }
    }

    /// <summary>
    /// 원래 본문 앞에 갈림을 붙인다. 스위치의 값(<see cref="ResultFormat.SwitchMode"/>)이 0이면 stub, 1이면 원래 본문, 2면 메서드마다 엔진에 묻는다. 엔진이 답만 바꾸라고 하면 자신을 한 번 더 불러 원래
    /// 본문을 끝까지 돌리고, 돌아온 값만 stub의 값으로 바꾼다. 그 안에서 다시 부른 제품 메서드에는 엔진이 원래 본문을 준다. <paramref name="depth"/>는 stub이 보통보다 더 쌓을 수 있는 칸 수다.
    /// </summary>
    public void Prepend(MethodDefinitionHandle method, MethodBodyBlock body, byte[] stub, int depth, List<byte[]> locals, byte[] localsBefore, int countBefore, Answer answer)
    {
        var fields = toggle ??= AddSwitch();
        var code = new Il();
        void Mode(int value, string to)
        {
            code.Op(0xFE, 0x13); // volatile.
            code.Token(0x7E, fields.Mode); // ldsfld
            code.Number(value);
            code.Jump(0x3B, to); // beq
        }

        int Local(byte[] type)
        {
            locals.Add(type);
            return countBefore + locals.Count - 1;
        }

        Mode(ResultFormat.ModeStub, "stub");
        Mode(ResultFormat.ModeOriginal, "original");
        var (way, error, other) = (Local([0x08]), Local([0x1C]), answer.Later ? Local([0x1C]) : 0);
        var isVoid = answer.Returned is [0x01];
        var result = isVoid ? 0 : Local(answer.Returned);
        code.Token(0x7E, answer.Silent ? fields.EnterSilent : fields.Enter);
        code.Token(0x20, MetadataTokens.GetRowNumber(method)); // ldc.i4
        code.Token(0x6F, fields.Entered); // callvirt
        code.Store(way);
        code.Load(way);
        code.Jump(0x39, "original"); // brfalse
        code.Load(way);
        code.Number(ResultFormat.WayBlank);
        code.Jump(0x3B, "stub");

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
        code.Token(0x28, answer.Self); // call
        if (answer.Await != 0) code.Token(0x28, answer.Await);
        if (!isVoid) code.Store(result);
        code.Jump(0xDD, "out"); // leave
        var handler = code.Count;
        code.Store(error);
        code.Jump(0xDD, "out");
        code.Label("out");
        List<(int From, int Length, int Handler, int HandlerLength)> own = [(from, handler - from, handler, code.Count - handler)];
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
        if (TellsRun)
        {
            code.Op(0x17); // ldc.i4.1
            code.Token(0x80, MemberRef(ToolTypeRef(typeof(WrongCode)), nameof(WrongCode.HasRun), [0x06, 0x02])); // stsfld
        }

        code.Op(stub);
        code.Label("original");
        var by = code.Count;
        code.Op(body.GetILBytes());
        var count = countBefore + locals.Count;
        byte[] signature = [0x07, .. StubBody.Compressed(count), .. localsBefore, .. locals.SelectMany(l => l)];
        bodies.Add((MetadataTokens.GetRowNumber(method), code.Done(), Row(17, [Blob(signature)]), Math.Max(8 + answer.Arguments + depth, body.MaxStack), Regions(own, body, by)));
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

        /// <summary>ldc.i4.0부터 ldc.i4.8까지.</summary>
        public void Number(int value) => bytes.Add((byte)(0x16 + value));

        public void Argument(int at) => Op(0xFE, 0x09, (byte)at, (byte)(at >> 8));

        public void Load(int local) => Op(0xFE, 0x0C, (byte)local, (byte)(local >> 8));

        public void Store(int local) => Op(0xFE, 0x0E, (byte)local, (byte)(local >> 8));

        public byte[] Done()
        {
            byte[] done = [.. bytes];
            foreach (var (at, to) in jumps) BinaryPrimitives.WriteInt32LittleEndian(done.AsSpan(at), labels[to] - at - 4);
            return done;
        }
    }

    /// <summary>예외 영역의 표(II.25.4.6). 앞에 붙인 <paramref name="own"/>과, <paramref name="by"/>만큼 밀린 원래 것이다.</summary>
    byte[] Regions(List<(int From, int Length, int Handler, int HandlerLength)> own, MethodBodyBlock body, int by) => Regions(own, body, at => at + by);

    /// <summary><paramref name="moved"/>는 원래 자리가 옮겨 간 자리다.</summary>
    byte[] Regions(List<(int From, int Length, int Handler, int HandlerLength)> own, MethodBodyBlock body, Func<int, int> moved)
    {
        if (body.ExceptionRegions.Length + own.Count == 0) return [];
        var regions = new BlobBuilder();
        regions.WriteInt32(((body.ExceptionRegions.Length + own.Count) * 24 + 4) << 8 | 0x41);
        foreach (var (from, length, handler, handlerLength) in own)
            foreach (var value in (int[])[0, from, length, handler, handlerLength, CoreTypeRef("System", "Object")]) regions.WriteInt32(value);
        foreach (var r in body.ExceptionRegions)
        {
            regions.WriteInt32((int)r.Kind);
            regions.WriteInt32(moved(r.TryOffset));
            regions.WriteInt32(moved(r.TryOffset + r.TryLength) - moved(r.TryOffset));
            regions.WriteInt32(moved(r.HandlerOffset));
            regions.WriteInt32(moved(r.HandlerOffset + r.HandlerLength) - moved(r.HandlerOffset));
            regions.WriteInt32(r.Kind == ExceptionRegionKind.Filter ? moved(r.FilterOffset) : r.Kind == ExceptionRegionKind.Catch ? MetadataTokens.GetToken(r.CatchType) : 0);
        }

        return regions.ToArray();
    }

    public int TypeSpec(ReadOnlySpan<byte> signature) => Row(27, [Blob(signature)]);

    public int TypeRefNear(TypeReferenceHandle like, string space, string name) =>
        Row(1, [rows[1][MetadataTokens.GetRowNumber(like) - 1][0], String(name), String(space)]);

    /// <summary>
    /// 런타임의 핵심 어셈블리(System.Private.CoreLib)에 있는 형식의 참조. 요청한 버전보다 높은 런타임은 늘 받아들이므로 버전은 .NET Core의 처음 것이다.
    /// </summary>
    public int CoreTypeRef(string space, string name) => FrameworkTypeRef("System.Private.CoreLib", space, name);

    /// <summary>이 CLI에 있는 공개 형식의 참조. 고친 제품을 부르는 프로세스는 이 CLI가 진입점이라 늘 찾는다.</summary>
    public int ToolTypeRef(Type type) => Row(1, [Code("RS", Row(35, [0, 0, 0, 0, 0, 0, String(type.Assembly.GetName().Name!), 0, 0])), String(type.Name), String(type.Namespace!)]);

    public int FrameworkTypeRef(string library, string space, string name)
    {
        var row = Row(35, [4, 0, 0, 0, 0, library == "System.Private.CoreLib" ? Blob([0x7C, 0xEC, 0x85, 0xD7, 0xBE, 0xA7, 0x79, 0x8E]) : 0, String(library), 0, 0]);
        return Row(1, [Code("RS", row), String(name), String(space)]);
    }

    public int MemberRef(int parent, string name, ReadOnlySpan<byte> signature) => Row(10, [Code("MP", parent), String(name), Blob(signature)]);

    public int MethodSpec(int memberRef, ReadOnlySpan<byte> instantiation) => Row(43, [Code("MD", memberRef), Blob(instantiation)]);

    /// <summary>정적 메서드를 더하고 그 토큰을 돌려준다. 더한 메서드는 모두 새 형식 하나에 있다.</summary>
    /// <param name="filter">예외를 걸러 보는(filter) 영역 하나. 없으면 null이다.</param>
    /// <param name="isGeneric">형식 인자를 하나 받는가. 서명에도 그렇게 적혀 있어야 한다.</param>
    public int AddMethod(string name, ReadOnlySpan<byte> signature, byte[] code, int stack, byte[]? locals = null, (int From, int Length, int Filter, int Handler, int HandlerLength)? filter = null, bool isGeneric = false)
    {
        // 형식의 메서드는 제 시작부터 다음 형식의 시작까지이므로, 마지막에 더한 형식이 마지막에 더한 메서드를 모두 갖는다.
        if (holder == 0) holder = Row(2, [0x180, String("<ProofmarkDisk>"), 0, Code("TD", CoreTypeRef("System", "Object")), (uint)rows[4].Count + 1, (uint)rows[6].Count + 1]);
        if (isGeneric)
        {
            // 형식 인자의 테이블은 주인의 차례로 적는다. 새 메서드의 번호는 모든 메서드보다 크지만, 제네릭 형식의 번호가 더 클 수 있다. 그러면 빈 메서드로 번호를 채운다.
            while (rows[42] is [.., var last] && last[2] > Code("TM", 6 << 24 | (rows[6].Count + 1))) AddMethod("", [0, 0, 0x01], [0x2A], 0);
            if (rows[42].Count == 0) tablesHeader[16 + 42 / 8] |= 1 << 42 % 8;
            rows[42].Add([0, 0, Code("TM", 6 << 24 | (rows[6].Count + 1)), String("T")]);
        }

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

    byte[] WriteRows(int strings, int guids, int blobs)
    {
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
