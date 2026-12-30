using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;

namespace Proofmark.Cli;

/// <summary>
/// 어셈블리 하나에서 프레임워크의 파일 API를 부르는 자리를 감싼다(#226). 감싼 메서드는 다룰 경로를 엔진(DiskTrace)에 알린 뒤 원래 것을 부른다. 인자는 엔진이 다른 곳으로 보낸 경로(StubShadow)만 다르고, 돌려받은 것과
/// 던진 예외에서는 그 경로를 다시 사용자가 적은 것으로 되돌린다. 그래서 테스트가 앞 실행이 남긴 파일을 실제로 보았는지를 경로의 출처(상수, 환경 변수, 계산, 패키지)와 상관없이 알고, 테스트는 보낸 자리를 모른다.
/// <list type="bullet">
/// <item>stub 실행의 사본에만 쓴다. MVID와 있던 토큰은 그대로이고, 호출 명령의 토큰만 같은 자리에서 바꾼다.</item>
/// <item>사용자의 어셈블리와 패키지를 감싼다. 테스트 프레임워크와 Proofmark는 감싸지 않는다(<see cref="TestTools"/>): 그것들이 읽고 쓰는 것은 property의 답이 아니다.</item>
/// <item>리플렉션과 dynamic으로 부르는 것은 이 자리에서 대상을 알 수 없어, 엔진이 부르기 직전에 대상을 보고 막는다.</item>
/// <item>보지 못하는 호출: 제네릭 메서드(JsonSerializer.Deserialize&lt;T&gt;(stream) 등. 파일을 여는 곳은 본다), 감싸지 못한 어셈블리.</item>
/// </list>
/// </summary>
internal static class DiskProbe
{
    /// <summary>
    /// System.IO 밖에서 파일 이름이나 스트림을 받아 읽는 API가 있는 네임스페이스. 문자열이 실제로 있는 경로일 때만 본 것으로 친다.
    /// </summary>
    const byte Text = 0x0E, Boolean = 0x02, This = 0x20;
    const string Io = "System.IO";
    const int None = OutsideCalls.None, Result = OutsideCalls.Result, After = OutsideCalls.After, Referred = OutsideCalls.Referred;

    /// <summary>
    /// 정적 필드의 읽기 전용 표시(initonly)를 지운 이미지. JIT는 초기화가 끝난 읽기 전용 정적 필드의 값을 상수로 굳히므로, 엔진이 정적 생성자를 다시 돌려도 코드는 stub이 준 옛 값을 쓴다.
    /// </summary>
    public static byte[] Thaw(byte[] image)
    {
        using var pe = new PEReader(new MemoryStream(image, writable: false));
        if (!pe.HasMetadata) return image;
        var reader = pe.GetMetadataReader();
        var (start, size) = (pe.PEHeaders.MetadataStartOffset + reader.GetTableMetadataOffset(TableIndex.Field), reader.GetTableRowSize(TableIndex.Field));
        byte[]? changed = null;
        foreach (var handle in reader.FieldDefinitions)
        {
            var flags = reader.GetFieldDefinition(handle).Attributes;
            if ((flags & (FieldAttributes.Static | FieldAttributes.InitOnly | FieldAttributes.HasFieldRVA)) != (FieldAttributes.Static | FieldAttributes.InitOnly)) continue;
            changed ??= [.. image];
            // Field 표의 첫 칸이 표시 두 바이트다(II.22.15).
            BinaryPrimitives.WriteUInt16LittleEndian(changed.AsSpan(start + size * (MetadataTokens.GetRowNumber(handle) - 1)), (ushort)(flags & ~FieldAttributes.InitOnly));
        }

        return changed ?? image;
    }

    /// <summary>
    /// Windows 이벤트 로그에 적는 기록기를 늘 꺼진 것으로 바꾼 이미지. 일반 호스트와 ASP.NET Core가 Windows에서 이것을 기본으로 켠다. 막으면 그런 앱은 하나도 증명되지 않고, 두면 틀린 코드가 낸 오류가 사용자의
    /// 로그에 쌓인다. 모르는 판이면 그대로 둔다: 적으려 할 때 막힌다.
    /// </summary>
    public static byte[] Quiet(byte[] image)
    {
        using var pe = new PEReader(new MemoryStream(image, writable: false));
        var reader = pe.GetMetadataReader();
        var changed = new StubImage(image, pe);
        var found = false;
        foreach (var type in reader.TypeDefinitions.Select(reader.GetTypeDefinition).Where(t => reader.StringComparer.Equals(t.Name, "EventLogLogger")))
            foreach (var method in type.GetMethods().Where(m => reader.StringComparer.Equals(reader.GetMethodDefinition(m).Name, "IsEnabled")))
            {
                changed.Replace(method, [0x16, 0x2A], []); // ldc.i4.0, ret
                found = true;
            }

        return found ? changed.Build() : image;
    }

    /// <summary>감싼 이미지. 감쌀 호출이 없으면 받은 그대로다. 바꿀 수 없는 이미지면 던진다. <paramref name="part"/>는 이 어셈블리가 맡은 드라이버의 일이다(<see cref="TestTools.Drivers"/>).
    /// <paramref name="web"/>이면 감싸지 않은 ASP.NET Core의 공유 프레임워크에서 돈다.</summary>
    public static byte[] Wrap(byte[] image, DriverPart part = DriverPart.None, bool web = false, Definitions? definitions = null)
    {
        using var pe = new PEReader(new MemoryStream(image, writable: false));
        if (!pe.HasMetadata) return image;
        var reader = pe.GetMetadataReader();
        if (!reader.IsAssembly || (part == DriverPart.Tool && !reader.MemberReferences.Any(m => Ends(reader, m)))) return image;
        // 네이티브 코드가 섞인 어셈블리(C++/CLI)는 IL을 바꿔도 막을 수 없다.
        if ((pe.PEHeaders.CorHeader!.Flags & CorFlags.ILOnly) == 0 && pe.PEHeaders.CorHeader.ManagedNativeHeaderDirectory.Size == 0) throw new InvalidOperationException("it holds native code.");
        if (!reader.TypeReferences.Any(t => IsWatched(reader, reader.GetTypeReference(t)) || (web && IsWeb(reader, reader.GetTypeReference(t))))
            && !reader.MemberReferences.Any(m => IsOpen(reader, reader.GetMemberReference(m).Name)) && !reader.MethodDefinitions.Any(m => IsNative(reader.GetMethodDefinition(m)) || IsOpen(reader, reader.GetMethodDefinition(m).Name)))
            return image;

        var changed = new StubImage(image, pe);
        Dictionary<(ILOpCode, int, Inside, bool), int?> wrappers = [];
        HashSet<string> seen = [];
        var found = false;
        foreach (var handle in reader.MethodDefinitions)
        {
            var method = reader.GetMethodDefinition(handle);
            if (method.RelativeVirtualAddress == 0 || (method.ImplAttributes & MethodImplAttributes.CodeTypeMask) != MethodImplAttributes.IL) continue;
            var body = pe.GetMethodBody(method.RelativeVirtualAddress);
            var code = body.GetILBytes()!;
            // 본문의 머리(II.25.4): tiny는 1바이트, fat은 12바이트.
            // 서버에 DB의 이름을 알리는 메서드에서만 이름을 바꾸고, 형식의 목록을 읽는 Npgsql 자신의 SQL은 보지 않는다.
            var place = part != DriverPart.Postgres ? Inside.Any : reader.StringComparer.Equals(method.Name, "WriteStartupMessage") ? Inside.Startup : Outer(reader, method.GetDeclaringType()) == "PostgresDatabaseInfo" ? Inside.Types : Inside.Any;
            var start = method.RelativeVirtualAddress + ((image[changed.OffsetOf(method.RelativeVirtualAddress)] & 3) == 2 ? 1 : 12);
            foreach (var (at, operation, token, constrained) in Calls(code))
            {
                var key = (operation, token, place, constrained >= 0);
                if (!wrappers.TryGetValue(key, out var wrapper)) wrappers[key] = wrapper = Wrapper(reader, changed, operation, token, part, web, place, seen, definitions, constrained >= 0);
                if (wrapper is not { } target) continue;
                // ldftn은 두 바이트이고 감싼 정적 메서드를 그대로 가리킨다. 인스턴스 메서드였으면 대리자가 첫 인자를 묶는다(확장 메서드의 대리자와 같다).
                // C#은 ldvirtftn 앞에 늘 dup을 둔다. 둘을 같은 길이의 ldftn과 nop으로 바꾼다. 나머지(call, callvirt, newobj)는 한 바이트이고 모두 감싼 메서드의 call이 된다.
                if (operation == ILOpCode.Ldftn) changed.Patch(start + at + 2, [], target);
                else if (operation == ILOpCode.Ldvirtftn)
                {
                    if (at == 0 || code[at - 1] != 0x25) throw new InvalidOperationException("it makes a delegate in a way that cannot be watched.");
                    changed.Patch(start + at - 1, [0x00, 0xFE, 0x06], target);
                }
                else if (constrained >= 0) changed.Patch(start + constrained, [.. new byte[at - constrained], 0x28], target); // 접두사는 nop이 된다
                else changed.Patch(start + at, [0x28], target);
                found = true;
            }
        }

        // 하나라도 없으면 모르는 판이다. 보통 패키지로 감싸면 소켓을 잇는 자리에서 막힌다.
        if (part == DriverPart.Postgres && !((string[])[ResultFormat.PostgresOpen, ResultFormat.PostgresSocket, ResultFormat.PostgresName, ResultFormat.PostgresText]).All(seen.Contains)) return Wrap(image, DriverPart.None, web, definitions);
        return found ? changed.Build() : image;
    }

    /// <summary>프로세스를 끝내는 메서드인가.</summary>
    static bool Ends(MetadataReader reader, MemberReferenceHandle handle) =>
        reader.GetMemberReference(handle) is { Parent.Kind: HandleKind.TypeReference } member && (reader.StringComparer.Equals(member.Name, "Exit") || reader.StringComparer.Equals(member.Name, "FailFast"))
            && reader.GetTypeReference((TypeReferenceHandle)member.Parent) is var type && reader.StringComparer.Equals(type.Namespace, "System") && reader.StringComparer.Equals(type.Name, "Environment");

    /// <summary>호출이 있는 자리. <see cref="DriverPart.Postgres"/>에서만 가른다.</summary>
    enum Inside
    {
        Any,
        Startup,
        Types,
    }

    /// <summary>가장 바깥 형식의 이름. async 메서드의 본문은 안쪽 형식에 있다.</summary>
    static string Outer(MetadataReader reader, TypeDefinitionHandle type)
    {
        while (reader.GetTypeDefinition(type).GetDeclaringType() is { IsNil: false } outer) type = outer;
        return reader.GetString(reader.GetTypeDefinition(type).Name);
    }

    /// <summary>Npgsql의 제 메서드를 부르는 자리에서 알릴 것.</summary>
    static List<(int Index, string Kind)> Postgres(string type, string name, Inside place) => (type, name) switch
    {
        ("NpgsqlConnection", "Open") => [(0, ResultFormat.PostgresOpen)],
        ("NpgsqlConnectionStringBuilder", "get_Database") when place == Inside.Startup => [(0, ResultFormat.PostgresName)],
        ("NpgsqlConnector", "WriteQuery" or "WriteParse") when place != Inside.Types => [(0, ResultFormat.PostgresConnector), (1, ResultFormat.PostgresText)],
        _ => [],
    };

    /// <summary>다른 코드를 부르는가. 대리자를 부르는 것도 callvirt다.</summary>
    internal static bool HasCall(byte[] code)
    {
        for (var at = 0; at < code.Length;)
        {
            var operation = code[at++] is var first && first == 0xFE ? 0xFE00 | code[at++] : first;
            if (operation is 0x28 or 0x29 or 0x6F or 0x73) return true;
            at += operation == 0x45 ? 4 + 4 * BitConverter.ToInt32(code, at) : OperandSize(operation);
        }

        return false;
    }

    /// <summary>
    /// 본문에서 메서드 토큰을 받는 명령들: 명령의 자리, 명령, 토큰, 앞에 붙은 constrained의 자리(없으면 -1). tail.은 부르는 방법만 바꾸므로 붙은 채로 두어도 된다. F#의 Release 빌드가 낸다.
    /// </summary>
    static IEnumerable<(int At, ILOpCode Operation, int Token, int Constrained)> Calls(byte[] code)
    {
        var constrained = -1;
        for (var at = 0; at < code.Length;)
        {
            var start = at;
            var operation = code[at++] is 0xFE ? 0xFE00 | code[at++] : code[start];
            if (operation is 0x28 or 0x6F or 0x73 or 0xFE06 or 0xFE07)
                yield return (start, (ILOpCode)operation, BitConverter.ToInt32(code, at), constrained);
            constrained = operation switch { 0xFE16 => start, 0xFE14 => constrained, _ => -1 };
            at += operation == 0x45 ? 4 + 4 * BitConverter.ToInt32(code, at) : OperandSize(operation);
        }
    }

    /// <summary>명령 뒤에 오는 인자의 바이트 수(III.1.2). switch(0x45)는 따로 센다.</summary>
    internal static int OperandSize(int operation) => operation switch
    {
        >= 0x0E and <= 0x13 or 0x1F or >= 0x2B and <= 0x37 or 0xDE or 0xFE12 or 0xFE19 => 1,
        >= 0xFE09 and <= 0xFE0E => 2,
        0x20 or 0x22 or >= 0x27 and <= 0x29 or >= 0x38 and <= 0x44 or >= 0x6F and <= 0x75 or 0x79 or >= 0x7B and <= 0x81 or 0x8C or 0x8D or 0x8F or >= 0xA3 and <= 0xA5
            or 0xC2 or 0xC6 or 0xD0 or 0xDD or 0xFE06 or 0xFE07 or 0xFE15 or 0xFE16 or 0xFE1C => 4,
        0x21 or 0x23 => 8,
        _ => 0,
    };

    /// <summary>그 호출을 감싼 메서드의 토큰. 감쌀 것이 아니면 null.</summary>
    /// <param name="constrained">
    /// 형식 인자로 받은 것의 메서드를 부른다(<c>where T : FileSystemInfo</c>). 부르는 쪽은 객체가 아니라 그것이 있는 자리를 넘긴다. 형식 인자가 클래스에 묶였을 때만 감싼다: 인터페이스면 구조체일 수 있다.
    /// </param>
    static int? Wrapper(MetadataReader reader, StubImage image, ILOpCode operation, int token, DriverPart part, bool web, Inside place, HashSet<string> seen, Definitions? definitions, bool constrained)
    {
        var (space, owner, name, signatureAt, parent) = ("", "", "", default(BlobHandle), 0);
        if (part == DriverPart.Tool && (MetadataTokens.EntityHandle(token) is not { Kind: HandleKind.MemberReference } call || !Ends(reader, (MemberReferenceHandle)call))) return null;
        var (native, unseen, imported) = (false, false, false);
        byte[]? closed = null, listing = null, item = null;
        List<(int Index, string Kind)> own = [];
        switch (MetadataTokens.EntityHandle(token))
        {
            case { Kind: HandleKind.MemberReference } handle:
                var member = reader.GetMemberReference((MemberReferenceHandle)handle);
                (listing, item) = Listing(reader, member);
                if ((member.Parent.Kind != HandleKind.TypeReference && listing is null) || member.GetKind() != MemberReferenceKind.Method) return null;
                var type = reader.GetTypeReference((TypeReferenceHandle)(listing is null ? member.Parent : StubBody.Named(listing.AsSpan(2))));
                unseen = web && IsWeb(reader, type);
                imported = operation == ILOpCode.Newobj && definitions?.IsImported(reader, type) == true;
                if (!IsWatched(reader, type) && !IsOpen(reader, member.Name) && !unseen && !imported) return null;
                (space, owner, name, signatureAt, parent) = (reader.GetString(type.Namespace), reader.GetString(type.Name), reader.GetString(member.Name), member.Signature, MetadataTokens.GetToken(member.Parent));
                if (constrained && (operation != ILOpCode.Callvirt || owner is ['I', >= 'A' and <= 'Z', ..] || !In(reader, type, "System"))) return null;
                break;
            case { Kind: HandleKind.MethodDefinition } handle:
                var method = reader.GetMethodDefinition((MethodDefinitionHandle)handle);
                native = IsNative(method) && part != DriverPart.SqliteNative;
                var holder = reader.GetTypeDefinition(method.GetDeclaringType());
                if (part == DriverPart.Postgres && !native) own = Postgres(reader.GetString(holder.Name), reader.GetString(method.Name), place);
                imported = operation == ILOpCode.Newobj && (holder.Attributes & TypeAttributes.Import) != 0;
                if (!native && own.Count == 0 && !IsOpen(reader, method.Name) && !imported) return null;
                if (!native && !imported && own.Count == 0 && (holder.GetGenericParameters().Count > 0 || operation is ILOpCode.Call || constrained || !IsReachable(reader, method))) return null;
                (space, owner, name, signatureAt, parent) = (reader.GetString(holder.Namespace), reader.GetString(holder.Name), reader.GetString(method.Name), method.Signature, MetadataTokens.GetToken(method.GetDeclaringType()));
                if (native)
                {
                    var module = reader.GetString(reader.GetModuleReference(method.GetImport().Module).Name);
                    if (IsQuestion(module, reader.GetString(method.GetImport().Name))) return null;
                    name = module + "!" + reader.GetString(method.GetImport().Name);
                }

                break;
            case { Kind: HandleKind.MethodSpecification } handle:
                // 대리자를 만드는 MethodInfo.CreateDelegate<T>()만 본다. 형식 인자를 그 자리에 넣은 서명으로 감싼다.
                var instantiated = reader.GetMethodSpecification((MethodSpecificationHandle)handle);
                if (instantiated.Method.Kind != HandleKind.MemberReference) return null;
                var generic = reader.GetMemberReference((MemberReferenceHandle)instantiated.Method);
                if (!reader.StringComparer.Equals(generic.Name, "CreateDelegate") || generic.Parent.Kind != HandleKind.TypeReference) return null;
                var argument = reader.GetBlobBytes(instantiated.Signature)[2..];
                if (argument.Contains((byte)0x13) || argument.Contains((byte)0x1E)) throw new InvalidOperationException("it makes a delegate of a generic type through reflection.");
                var declaring = reader.GetTypeReference((TypeReferenceHandle)generic.Parent);
                (space, owner, name, parent) = (reader.GetString(declaring.Namespace), reader.GetString(declaring.Name), "CreateDelegate", MetadataTokens.GetToken(generic.Parent));
                // 0x30 HASTHIS|GENERIC, 형식 인자의 수, 인자의 수, 반환 !!0, 인자들
                var open = reader.GetBlobBytes(generic.Signature);
                if (open is not [0x30, 1, _, 0x1E, 0, ..]) return null;
                closed = [This, open[2], .. argument, .. open[5..]];
                break;
            default:
                return null;
        }

        var signature = closed ?? reader.GetBlobBytes(signatureAt);
        var instance = signature[0] == This;
        if (signature[0] is not (0 or This)) return null;
        // ref struct의 메서드에는 그것이 있는 자리를 넘긴다.
        var isEntry = OutsideCalls.IsEntry(space, owner);
        byte[] self = isEntry ? [0x10, 0x11, .. Coded(parent)] : [0x12, .. Coded(parent)];
        var called = token;
        if (listing is not null)
        {
            // 감싼 메서드도 제네릭이고, 그 형식의 인자(!0)가 감싼 메서드의 인자(!!0)가 된다.
            self = [.. listing, 0x1E, 0];
            called = image.MemberRef(image.TypeSpec(self), name, signature);
            signature = Lifted(signature);
        }

        var at = 1;
        var count = StubBody.Number(signature, ref at);
        // init 속성의 반환은 수식자가 붙은 void다. 감싼 메서드는 토큰으로 부르므로 수식자를 떼어도 된다.
        var returns = Bare(Next(signature, ref at));
        List<byte[]> arguments = [.. Enumerable.Range(0, count).Select(_ => Next(signature, ref at))];
        var creates = operation == ILOpCode.Newobj;
        // C#은 new로 막 만든 객체와 base의 메서드, 기반 생성자를 call로 부른다. 감싼 메서드도 같은 명령으로 부른다. 구조체의 메서드도 call이라, 아는 클래스만 감싼다(아래).
        var direct = instance && operation == ILOpCode.Call;
        if (instance && !creates) arguments.Insert(0, self);
        string? NameOf(byte[] argument) => argument[0] is 0x11 or 0x12 && StubBody.Named(argument.AsSpan(1)) is { Kind: HandleKind.TypeReference } named
            ? reader.GetString(reader.GetTypeReference((TypeReferenceHandle)named).Name) : null;
        // Npgsql이 쓰는 소켓은 서버에 붙는 것만이다. 어느 서버인지는 접속을 열 때 보았다.
        if (part == DriverPart.Postgres && space == "System.Net.Sockets" && owner == "Socket" && name is "Connect" or "ConnectAsync" && arguments.Count > 1) own = [(1, ResultFormat.PostgresSocket)];
        if (imported) own = [(None, ResultFormat.OutsideBlock + "use a COM component")];
        foreach (var (_, kind) in own) seen.Add(kind);
        List<OutsideArgument> given = [.. arguments.Select(a => new OutsideArgument(a[0], NameOf(a)))];
        List<(int Index, string Kind)> probes = own.Count > 0 ? own : native ? [(None, ResultFormat.OutsideBlock + "call native code (" + name + ")")]
            : [.. OutsideCalls.Reaches(space, owner, creates ? ".ctor" : name, instance && !creates && name != ".ctor", returns is not [0x01], given, part),
               // 물려받은 형식이 base.GetEntity로 여는 파일은 여기서만 보인다.
               .. direct && space != Io && listing is null && owner != "XmlUrlResolver" ? [] : OutsideCalls.Probes(space, owner, creates ? ".ctor" : name, instance && !creates && name != ".ctor", given)];
        // 구조체일 수 있는 것의 메서드는 감쌀 수 없다.
        if (unseen && !direct)
            probes.AddRange(Enumerable.Range(0, arguments.Count).Where(i => (i > 0 || !instance || creates) && (arguments[i][0] == Text || NameOf(arguments[i]) is "FileInfo" or "DirectoryInfo" or "FileSystemInfo")).Select(i => (i, ResultFormat.DiskUnseen)));
        // 앱을 빨리 띄우려고 사용자의 폴더에 적는 것이다. 부르지 않아도 답은 같다.
        if (space.StartsWith("System.Runtime", StringComparison.Ordinal) && OutsideCalls.IsProfile(name))
            return image.AddMethod($"{owner}.{name}", [0, .. StubBody.Compressed(arguments.Count), .. returns, .. arguments.SelectMany(a => a)], [0x2A], 1);
        MemberReference? used = MetadataTokens.EntityHandle(token) is { Kind: HandleKind.MemberReference } reference ? reader.GetMemberReference((MemberReferenceHandle)reference) : null;
        if (used is { } known && definitions?.NamesOf(reader, known) is { } names)
        {
            var first = instance && !creates ? 1 : 0;
            probes.RemoveAll(p => p.Kind == ResultFormat.DiskAny && p.Index >= first && (arguments[p.Index][0] == Text || NameOf(arguments[p.Index]) == "Uri") && !OutsideCalls.IsFile(space, owner, name, names[p.Index - first]));
        }

        // XML의 주소를 푸는 객체에 파일을 열라고 묻는 것이면 주소 대신 그 객체를 바꿔 넘긴다. 사용자가 재정의한 것인지 .NET이 여는 것인지는 부를 때 알고, 여는 파일은 거기서 적는다(엔진의 StubXml).
        var asks = operation is ILOpCode.Callvirt or ILOpCode.Ldvirtftn && space == "System.Xml" && owner is "XmlResolver" or "XmlUrlResolver" && name is "GetEntity" or "GetEntityAsync";
        if (asks) probes.Clear();
        // 불러올 경로는 엔진이 정한다. 파일을 읽는 것으로 또 알리면 정한 것이 버려진다.
        foreach (var load in probes.FindAll(p => p is { Index: >= 0, Kind: ResultFormat.OutsideLoad })) probes.RemoveAll(p => p.Index == load.Index && p.Kind != ResultFormat.OutsideLoad);
        // 엔진이 다른 곳으로 보낼 수 있는 경로들과, 돌려받은 것에서 그 자리를 되돌릴 엔진의 함수.
        List<int> sends = [.. probes.Where(p => p.Index >= 0 && OutsideCalls.IsPath(p.Kind)).Select(p => p.Index).Distinct().Where(i => arguments[i][0] is Text or 0x1C || NameOf(arguments[i]) is "FileInfo" or "DirectoryInfo" or "FileSystemInfo" or "Uri")];
        List<int> resolvers = [.. asks ? [0] : (int[])[], .. Enumerable.Range(0, arguments.Count).Where(i => (i > 0 || !instance || creates) && NameOf(arguments[i]) == "XmlResolver")];
        var shows = !creates && name == ".ctor" ? null : OutsideCalls.Shows(space, owner, creates ? ".ctor" : name) ?? (sends.Count == 0 ? null : returns switch
        {
            // 읽은 내용은 경로가 아니다.
            [Text] or [0x1D, Text] => name.StartsWith("Read", StringComparison.Ordinal) ? null : OutsideCalls.Back,
            [0x1C] => OutsideCalls.Back,
            [0x12, ..] => NameOf(returns) switch { "FileInfo" or "DirectoryInfo" or "FileSystemInfo" => OutsideCalls.Back, "Task" => OutsideCalls.Later, _ => null },
            [0x1D, 0x12, ..] => NameOf(returns[1..]) is "FileInfo" or "DirectoryInfo" or "FileSystemInfo" ? OutsideCalls.Back : null,
            [0x15, 0x12, ..] => NameOf(returns[1..]) switch { "IEnumerable`1" => OutsideCalls.Back, "Task`1" when returns is [.., 1, Text] or [.., 1, 0x1D, Text] or [.., 1, 0x1D, 0x05] => OutsideCalls.Later, _ => null },
            _ => null,
        });
        if (probes.Count == 0 && resolvers.Count == 0 && shows is null) return null;
        if (used is { } defined && definitions?.Of(reader, defined) is var (isStruct, isPublic))
        {
            // 상속한 형식에서만 부를 수 있는 것이다. 바깥에 닿는 것은 모두 공개 메서드로 들어가고, 그것은 감싼다.
            if (!isPublic || (isStruct && instance && !creates && !isEntry)) return null;
            if (isStruct && creates) self[0] = 0x11;
        }

        var action = image.TypeSpec([0x15, 0x12, .. StubBody.Coded(image.CoreTypeRef("System", "Action`2")), 2, Text, 0x1C]);
        var invoke = image.MemberRef(action, "Invoke", [This, 2, 0x01, 0x13, 0, 0x13, 1]);
        var data = image.MemberRef(image.CoreTypeRef("System", "AppContext"), "GetData", [0, 1, 0x1C, Text]);
        List<byte> code = [];
        // 바인더는 배열에 담아 넘기고, 엔진이 바꿔 넣은 것을 돌려준다.
        var binder = probes.Any(p => p.Kind == ResultFormat.OutsideBinder);
        void Emit(byte operand, int operandToken) => code.AddRange([operand, .. BitConverter.GetBytes(operandToken)]);
        void Argument(int index) => code.AddRange([0xFE, 0x09, (byte)index, (byte)(index >> 8)]);
        void Tell(int index, string kind)
        {
            Emit(0x72, image.UserString("Proofmark.Disk"));
            Emit(0x28, data);
            Emit(0x75, action); // isinst: 엔진이 아직 지켜보지 않으면 null이다
            var boxed = index >= 0 && arguments[index][0] is Boolean or 0x11 or 0x08;
            List<byte> missing = [0x26]; // pop
            if (OutsideCalls.IsGuarded(kind))
            {
                // 막을 수 없으면 하지 않는다. 적어 두고 던진다.
                missing.AddRange([0x72, .. BitConverter.GetBytes(image.UserString(ResultFormat.MissedKey)), 0x72, .. BitConverter.GetBytes(image.UserString($"{owner}.{name} before Proofmark was ready"))]);
                missing.AddRange([0x28, .. BitConverter.GetBytes(image.MemberRef(image.CoreTypeRef("System", "AppContext"), "SetData", [0, 2, 1, Text, 0x1C]))]);
                missing.AddRange([0x72, .. BitConverter.GetBytes(image.UserString("Proofmark stopped a call that a stub run must not make, before it could be checked."))]);
                missing.AddRange([0x73, .. BitConverter.GetBytes(image.MemberRef(image.CoreTypeRef("System", "InvalidOperationException"), ".ctor", [This, 1, 1, Text])), 0x7A]); // newobj, throw
            }

            missing.AddRange([0x2B, (byte)(5 + (index <= Referred ? 5 : index < 0 ? 1 : 4) + (boxed ? 5 : 0) + 5)]); // br.s 알리기 뒤로
            code.AddRange([0x25, 0x2D, (byte)missing.Count, .. missing]); // dup, brtrue.s
            Emit(0x72, image.UserString(kind));
            if (binder && index == Result) code.Add(0x07); // ldloc.1
            else if (index == Result) code.Add(0x06); // ldloc.0
            else if (index <= Referred)
            {
                Argument(Referred - index);
                code.Add(0x50); // ldind.ref
            }
            else if (index < 0) code.Add(0x14); // ldnull
            else Argument(index);
            if (boxed) Emit(0x8C, arguments[index][0] == Boolean ? image.CoreTypeRef("System", "Boolean") : arguments[index][0] == 0x08 ? image.CoreTypeRef("System", "Int32") : MetadataTokens.GetToken(StubBody.Named(arguments[index].AsSpan(1))));
            Emit(0x6F, invoke);
        }

        // 엔진의 함수(Func<object, object>)에 값을 하나 보이고, 그 답을 받은 뒤 더 할 일을 한다. 엔진이 지켜보지 않으면 아무 일도 없다.
        void Ask(string key, byte[] load, byte[] then)
        {
            var function = image.TypeSpec([0x15, 0x12, .. StubBody.Coded(image.CoreTypeRef("System", "Func`2")), 2, 0x1C, 0x1C]);
            Emit(0x72, image.UserString(key));
            Emit(0x28, data);
            Emit(0x75, function);
            code.AddRange([0x25, 0x2D, 3, 0x26, 0x2B, (byte)(load.Length + 5 + then.Length), .. load]); // dup, brtrue.s 묻기로, pop, br.s 묻기 뒤로
            Emit(0x6F, image.MemberRef(function, "Invoke", [This, 1, 0x13, 1, 0x13, 0]));
            code.AddRange(then);
        }

        // 엔진이 이 호스트만의 폴더로 보낸 경로면 그것으로 바꾼다(엔진의 StubShadow).
        void Redirect(int index, string key)
        {
            var type = arguments[index][0] is Text or 0x1C ? image.CoreTypeRef("System", arguments[index][0] == Text ? "String" : "Object") : MetadataTokens.GetToken(StubBody.Named(arguments[index].AsSpan(1)));
            Ask(key, [0xFE, 0x09, (byte)index, (byte)(index >> 8)], [0x74, .. BitConverter.GetBytes(type), 0xFE, 0x0B, (byte)index, (byte)(index >> 8)]); // castclass, starg
        }

        // 첫 지역 변수에 담은 결과에서 보낸 자리를 되돌린다.
        var answer = creates ? self : returns;
        void Show(string key)
        {
            if (answer is [0x15, 0x11, ..])
            {
                // ReadOnlySpan<char>는 글자로 바꿔 보이고, 받은 글자를 그것으로 되돌린다.
                var text = image.CoreTypeRef("System", "String");
                Ask(key, [0x12, 0, 0x28, .. BitConverter.GetBytes(image.MemberRef(image.TypeSpec(answer), "ToString", [This, 0, Text]))],
                    [0x74, .. BitConverter.GetBytes(text), 0x28, .. BitConverter.GetBytes(image.MemberRef(text, "op_Implicit", [0, 1, .. answer, Text])), 0x0A]); // ldloca.s, call, castclass, call, stloc.0
                return;
            }

            var type = answer switch { [Text] => image.CoreTypeRef("System", "String"), [0x12, ..] => MetadataTokens.GetToken(StubBody.Named(answer.AsSpan(1))), _ => image.TypeSpec(answer) };
            Ask(key, [0x06], answer is [0x1C] ? [0x0A] : [0x74, .. BitConverter.GetBytes(type), 0x0A]); // ldloc.0, castclass, stloc.0
        }

        foreach (var (index, kind) in probes) if (index is not (Result or After) and > Referred) Tell(index, kind);
        foreach (var index in sends) Redirect(index, "Proofmark.Path");
        foreach (var index in resolvers) Redirect(index, OutsideCalls.Resolver);
        if (probes is [(0, ResultFormat.PostgresName)])
        {
            // 부르지 않고, 방금 엔진이 정한 이름을 돌려준다.
            Emit(0x72, image.UserString("Proofmark.Path"));
            Emit(0x28, data);
            var function = image.TypeSpec([0x15, 0x12, .. StubBody.Coded(image.CoreTypeRef("System", "Func`2")), 2, 0x1C, 0x1C]);
            Emit(0x74, function);
            Argument(0);
            Emit(0x6F, image.MemberRef(function, "Invoke", [This, 1, 0x13, 1, 0x13, 0]));
            Emit(0x74, image.CoreTypeRef("System", "String"));
            code.Add(0x2A);
            return image.AddMethod($"{owner}.{name}", [0, 1, .. returns, .. arguments[0]], [.. code], 4, []);
        }

        if (imported)
        {
            // 엔진이 늘 막는다. 비공개 형식일 수 있어 이름을 적지 않는다.
            Tell(None, own[0].Kind);
            code.AddRange([0x14, 0x2A]); // ldnull, ret
            return image.AddMethod(owner, [0, 0, 0x1C], [.. code], 3);
        }

        if (probes is [(Result, ResultFormat.DiskMake)])
        {
            // DirectoryInfo.CreateSubdirectory(path). 만든 뒤에 알리면 원본에 이미 생겼으므로, 이어 붙인 경로를 먼저 알린다. 엔진이 다른 곳으로 보내면 거기에 만든다.
            List<int> leaves = [];
            void Leave(byte jump)
            {
                code.Add(jump);
                leaves.Add(code.Count);
                code.AddRange([0, 0, 0, 0]);
            }

            var paths = image.CoreTypeRef(Io, "Path");
            // 이어 붙일 수 없는 것은 .NET이 스스로 거절한다.
            Argument(1);
            Leave(0x39); // brfalse
            Argument(1);
            Emit(0x28, image.MemberRef(paths, "IsPathRooted", [0, 1, Boolean, Text]));
            Leave(0x3A); // brtrue
            Argument(0);
            Emit(0x6F, image.MemberRef(image.CoreTypeRef(Io, "FileSystemInfo"), "get_FullName", [This, 0, Text]));
            Argument(1);
            Emit(0x28, image.MemberRef(paths, "Combine", [0, 2, Text, Text, Text]));
            code.Add(0x0A); // stloc.0
            Tell(Result, ResultFormat.DiskMake);
            code.AddRange([0x06, 0x0B]); // ldloc.0, stloc.1
            Ask("Proofmark.Path", [0x06], [0x74, .. BitConverter.GetBytes(image.CoreTypeRef("System", "String")), 0x0B]); // ldloc.0, castclass, stloc.1
            code.AddRange([0x07, 0x06]); // ldloc.1, ldloc.0
            Leave(0x3B); // beq
            code.Add(0x07);
            Emit(0x28, image.MemberRef(image.CoreTypeRef(Io, "Directory"), "CreateDirectory", [0, 1, 0x12, .. StubBody.Coded(image.CoreTypeRef(Io, "DirectoryInfo")), Text]));
            code.Add(0x0C); // stloc.2
            Ask(OutsideCalls.Full, [0x08], [0x74, .. BitConverter.GetBytes(image.CoreTypeRef(Io, "DirectoryInfo")), 0x0C]); // ldloc.2, castclass, stloc.2
            code.AddRange([0x08, 0x2A]);
            foreach (var from in leaves) BinaryPrimitives.WriteInt32LittleEndian(CollectionsMarshal.AsSpan(code)[from..], code.Count - from - 4);
            Argument(0);
            Argument(1);
            Emit(operation == ILOpCode.Callvirt ? (byte)0x6F : (byte)0x28, token);
            code.Add(0x2A);
            return image.AddMethod($"{owner}.{name}", [0, 2, .. returns, .. self, Text], [.. code], 6, [0x07, 3, Text, Text, 0x12, .. StubBody.Coded(image.CoreTypeRef(Io, "DirectoryInfo"))]);
        }

        var made = probes.Any(p => p.Index == Result);
        var holds = answer is not [0x01] && (made || shows is not null || sends.Count > 0);
        var start = code.Count;
        for (var i = 0; i < arguments.Count; i++) Argument(i);
        // base의 메서드로 만든 대리자는 ldftn이다. callvirt로 부르면 재정의한 것이 불려 끝없이 돈다.
        Emit(creates ? (byte)0x73 : operation is ILOpCode.Callvirt or ILOpCode.Ldvirtftn ? (byte)0x6F : (byte)0x28, called);
        if (holds) code.Add(0x0A); // stloc.0
        // 던진 예외의 글자에도 보낸 자리가 든다. 잡지 않고 거르는 자리에서 보기만 하므로 예외가 지나온 자리와 사용자의 catch는 그대로다.
        (int, int, int, int, int)? filter = null;
        if (sends.Count > 0)
        {
            var error = (byte)(holds ? 1 : 0);
            code.AddRange([0xDE, 0]); // leave.s
            var filters = code.Count;
            code.AddRange([0x13, error]); // stloc.s
            Ask(OutsideCalls.Full, [0x11, error], [0x26]); // ldloc.s, pop
            code.AddRange([0x16, 0xFE, 0x11]); // ldc.i4.0, endfilter
            var handler = code.Count;
            code.AddRange([0x26, 0xFE, 0x1A]); // pop, rethrow: 거르는 자리가 늘 거짓이라 오지 않는다
            code[filters - 1] = (byte)(code.Count - filters);
            filter = (start, filters - start, filters, handler, code.Count - handler);
        }

        // ldc.i4.1, newarr object, stloc.1, ldloc.1, ldc.i4.0, ldloc.0, stelem.ref
        if (binder) code.AddRange([0x17, 0x8D, .. BitConverter.GetBytes(image.CoreTypeRef("System", "Object")), 0x0B, 0x07, 0x16, 0x06, 0xA2]);
        foreach (var (index, kind) in probes) if (index is Result or After or <= Referred) Tell(index, kind);
        // ldloc.1, ldc.i4.0, ldelem.ref, castclass, stloc.0
        if (binder) code.AddRange([0x07, 0x16, 0x9A, 0x74, .. BitConverter.GetBytes(MetadataTokens.GetToken(StubBody.Named(returns.AsSpan(1)))), 0x0A]);
        if (shows is not null) Show(shows);
        if (holds) code.Add(0x06); // ldloc.0
        code.Add(0x2A);
        List<byte[]> locals = [.. holds ? [answer] : (byte[][])[], .. binder ? [[0x1D, 0x1C]] : (byte[][])[], .. filter is null ? (byte[][])[] : [[0x1C]]];
        var wrapped = image.AddMethod($"{owner}.{name}", [.. listing is null ? (byte[])[0] : [0x10, 1], .. StubBody.Compressed(arguments.Count), .. answer, .. arguments.SelectMany(a => a)], [.. code], arguments.Count + 4,
            locals.Count == 0 ? [] : [0x07, (byte)locals.Count, .. locals.SelectMany(l => l)], filter, isGeneric: listing is not null);
        // 부르는 자리는 형식의 인자를 그대로 준다. 제네릭 코드 안이면 그 코드의 인자다.
        if (item is not null) return image.MethodSpec(wrapped, [0x0A, 1, .. item]);
        if (!constrained) return wrapped;
        code.Clear();
        Argument(0);
        code.Add(0x50); // ldind.ref
        for (var i = 1; i < arguments.Count; i++) Argument(i);
        Emit(0x28, wrapped);
        code.Add(0x2A);
        return image.AddMethod($"{owner}.{name} at", [0, .. StubBody.Compressed(arguments.Count), .. returns, 0x10, .. arguments.SelectMany(a => a)], [.. code], arguments.Count);
    }

    /// <summary>
    /// 폴더의 목록을 직접 만드는 제네릭 형식(<see cref="OutsideCalls.IsListing"/>)의 생성자면, 그 형식의 서명에서 형식 인자의 앞부분(0x15, 0x12, 형식, 1)과 형식 인자.
    /// </summary>
    static (byte[]? Type, byte[]? Item) Listing(MetadataReader reader, MemberReference member)
    {
        if (member.Parent.Kind != HandleKind.TypeSpecification || !reader.StringComparer.Equals(member.Name, ".ctor")) return default;
        var signature = reader.GetBlobBytes(reader.GetTypeSpecification((TypeSpecificationHandle)member.Parent).Signature);
        if (signature is not [0x15, 0x12, ..] || StubBody.Named(signature.AsSpan(2)) is not { Kind: HandleKind.TypeReference } named) return default;
        var type = reader.GetTypeReference((TypeReferenceHandle)named);
        if (!IsWatched(reader, type) || !OutsideCalls.IsListing(reader.GetString(type.Namespace), reader.GetString(type.Name))) return default;
        var at = 2;
        StubBody.Number(signature, ref at);
        return (signature[..(at + 1)], signature[(at + 1)..]);
    }

    /// <summary>제네릭 형식의 메서드 서명에서 그 형식의 인자(!0)를 메서드의 인자(!!0)로 바꾼 것.</summary>
    static byte[] Lifted(byte[] signature)
    {
        byte[] lifted = [.. signature];
        var at = 1;
        for (var left = StubBody.Number(lifted, ref at) + 1; left > 0; left--) StubBody.Skip(lifted, ref at, lifts: true);
        return lifted;
    }

    /// <summary>감싼 메서드가 부를 수 있는 것인가. 감싼 메서드는 같은 어셈블리의 다른 형식에 있다. 부를 수 없는 것도 그 본문의 호출은 감싼다.</summary>
    static bool IsReachable(MetadataReader reader, MethodDefinition method)
    {
        if ((method.Attributes & MethodAttributes.MemberAccessMask) is not (MethodAttributes.Public or MethodAttributes.Assembly or MethodAttributes.FamORAssem)) return false;
        for (var at = method.GetDeclaringType(); !at.IsNil; at = reader.GetTypeDefinition(at).GetDeclaringType())
            if ((reader.GetTypeDefinition(at).Attributes & TypeAttributes.VisibilityMask) is TypeAttributes.NestedPrivate or TypeAttributes.NestedFamily or TypeAttributes.NestedFamANDAssem) return false;
        return true;
    }

    /// <summary>TypeDef나 TypeRef 토큰을 서명 안의 TypeDefOrRef로(II.23.2.8).</summary>
    static byte[] Coded(int token) => token >>> 24 == 1 ? StubBody.Coded(token) : StubBody.Compressed((token & 0xFFFFFF) << 2);

    /// <summary>
    /// 화면이 있는지 묻기만 하는 운영 체제의 함수. 콘솔 기록기들(Microsoft.Extensions.Logging.Console, Serilog)이 시작할 때 부르므로, 막으면 일반 호스트를 쓰는 앱이 하나도 증명되지 않는다. stub 실행의 출력은
    /// 화면이 아니므로 그 답도 늘 같다.
    /// </summary>
    static bool IsQuestion(string module, string name) => name is "GetStdHandle" or "GetConsoleMode" or "GetConsoleOutputCP" or "GetConsoleCP" ? Path.GetFileNameWithoutExtension(module).Equals("kernel32", StringComparison.OrdinalIgnoreCase)
        : name == "isatty" && module.StartsWith("libc", StringComparison.Ordinal);

    static bool IsNative(MethodDefinition method) => (method.Attributes & MethodAttributes.PinvokeImpl) != 0 && !method.GetImport().Module.IsNil;

    /// <summary>어느 형식의 것이든 데이터베이스 연결을 여는 것일 수 있는 이름. 정말 연결인지는 돌 때 엔진이 본다.</summary>
    static bool IsOpen(MetadataReader reader, StringHandle name) => reader.StringComparer.Equals(name, "Open") || reader.StringComparer.Equals(name, "OpenAsync")
        || reader.StringComparer.Equals(name, "OpenConnection") || reader.StringComparer.Equals(name, "OpenConnectionAsync");

    /// <summary>파일이 든 폴더를 받을 수 있는 ASP.NET Core와 그 바탕의 형식. 로그를 적는 호출은 잦고 폴더를 받지 않는다.</summary>
    static bool IsWeb(MetadataReader reader, TypeReference type) =>
        (In(reader, type, "Microsoft.AspNetCore") || In(reader, type, "Microsoft.Extensions")) && !In(reader, type, "Microsoft.Extensions.Logging");

    /// <summary>표(<see cref="OutsideCalls"/>)가 보는 형식인가.</summary>
    static bool IsWatched(MetadataReader reader, TypeReference type) =>
        type.ResolutionScope.Kind == HandleKind.AssemblyReference && OutsideCalls.Watches(reader.GetString(type.Namespace), reader.GetString(type.Name));

    /// <summary>XML 문서 안에 적힌 다른 파일을 읽을 수 있는 어셈블리인가. .NET은 스스로는 그러지 않고, 이 형식을 넘겨야 한다.</summary>
    public static bool ResolvesXml(byte[] image)
    {
        using var pe = new PEReader(new MemoryStream(image, writable: false));
        if (!pe.HasMetadata) return false;
        var reader = pe.GetMetadataReader();
        return reader.TypeReferences.Any(t => reader.GetTypeReference(t) is var type && reader.StringComparer.Equals(type.Namespace, "System.Xml") && reader.StringComparer.StartsWith(type.Name, "XmlUrlResolver"));
    }

    /// <summary>앞에 붙은 수식자(modreq, modopt)를 뗀 형식.</summary>
    static byte[] Bare(byte[] type)
    {
        var at = 0;
        while (type[at] is 0x1F or 0x20)
        {
            at++;
            StubBody.Number(type, ref at);
        }

        return type[at..];
    }

    /// <summary>서명의 다음 형식 하나를 수식자까지 그대로.</summary>
    static byte[] Next(byte[] signature, ref int at)
    {
        var start = at;
        while (signature[at] is 0x1F or 0x20)
        {
            at++;
            StubBody.Number(signature, ref at);
        }

        StubBody.Skip(signature, ref at);
        return signature[start..at];
    }

    static bool In(MetadataReader reader, TypeReference type, string space)
    {
        if (type.ResolutionScope.Kind != HandleKind.AssemblyReference) return false;
        var name = reader.GetString(type.Namespace);
        return name.StartsWith(space, StringComparison.Ordinal) && (name.Length == space.Length || name[space.Length] == '.');
    }
}
