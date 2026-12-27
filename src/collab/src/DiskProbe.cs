using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Proofmark.Cli;

/// <summary>
/// 어셈블리 하나에서 프레임워크의 파일 API를 부르는 자리를 감싼다(#226). 감싼 메서드는 다룰 경로를 엔진(DiskTrace)에 알린 뒤 원래 것을 부른다. 인자는 엔진이 다른 곳으로 보낸 경로(StubShadow)만 다르다. 그래서 테스트가
/// 앞 실행이 남긴 파일을 실제로 보았는지를 경로의 출처(상수, 환경 변수, 계산, 패키지)와 상관없이 안다.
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
    static readonly string[] Readers = ["System.IO", "System.Xml", "System.Text.Json", "System.Reflection", "System.Diagnostics", "System.Security.Cryptography", "System.Runtime.Loader", "System.Resources", "System.Net", "Microsoft.Win32", "System.Data", "System.Linq.Expressions", "System.Threading", "System.Runtime.InteropServices", "System.Formats.Tar", "Microsoft.CSharp.RuntimeBinder", "Microsoft.VisualBasic", "SQLitePCL", "Microsoft.Extensions.Logging", "Microsoft.Extensions.DependencyInjection", "Microsoft.AspNetCore.DataProtection"]; // glossary-ignore: .NET의 네임스페이스

    const byte Text = 0x0E, Boolean = 0x02, This = 0x20;
    const string Io = "System.IO";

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
        if (!reader.IsAssembly) return image;
        // 네이티브 코드가 섞인 어셈블리(C++/CLI)는 IL을 바꿔도 막을 수 없다.
        if ((pe.PEHeaders.CorHeader!.Flags & CorFlags.ILOnly) == 0 && pe.PEHeaders.CorHeader.ManagedNativeHeaderDirectory.Size == 0) throw new InvalidOperationException("it holds native code.");
        if (!reader.TypeReferences.Any(t => Readers.Any(space => In(reader, reader.GetTypeReference(t), space)) || IsEnvironment(reader, reader.GetTypeReference(t)) || (web && IsWeb(reader, reader.GetTypeReference(t))))
            && !reader.MemberReferences.Any(m => IsOpen(reader, reader.GetMemberReference(m).Name)) && !reader.MethodDefinitions.Any(m => IsNative(reader.GetMethodDefinition(m)) || IsOpen(reader, reader.GetMethodDefinition(m).Name)))
            return image;

        var changed = new StubImage(image, pe);
        Dictionary<(ILOpCode, int, Inside), int?> wrappers = [];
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
            foreach (var (at, operation, token) in Calls(code))
            {
                if (!wrappers.TryGetValue((operation, token, place), out var wrapper)) wrappers[(operation, token, place)] = wrapper = Wrapper(reader, changed, operation, token, part, web, place, seen, definitions);
                if (wrapper is not { } target) continue;
                // ldftn은 두 바이트이고 감싼 정적 메서드를 그대로 가리킨다. 인스턴스 메서드였으면 대리자가 첫 인자를 묶는다(확장 메서드의 대리자와 같다).
                // C#은 ldvirtftn 앞에 늘 dup을 둔다. 둘을 같은 길이의 ldftn과 nop으로 바꾼다. 나머지(call, callvirt, newobj)는 한 바이트이고 모두 감싼 메서드의 call이 된다.
                if (operation == ILOpCode.Ldftn) changed.Patch(start + at + 2, [], target);
                else if (operation == ILOpCode.Ldvirtftn)
                {
                    if (at == 0 || code[at - 1] != 0x25) throw new InvalidOperationException("it makes a delegate in a way that cannot be watched.");
                    changed.Patch(start + at - 1, [0x00, 0xFE, 0x06], target);
                }
                else changed.Patch(start + at, [0x28], target);
                found = true;
            }
        }

        // 하나라도 없으면 모르는 판이다. 보통 패키지로 감싸면 소켓을 잇는 자리에서 막힌다.
        if (part == DriverPart.Postgres && !((string[])[ResultFormat.PostgresOpen, ResultFormat.PostgresSocket, ResultFormat.PostgresName, ResultFormat.PostgresText]).All(seen.Contains)) return Wrap(image, DriverPart.None, web, definitions);
        return found ? changed.Build() : image;
    }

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

    /// <summary>본문에서 메서드 토큰을 받는 명령들: 명령의 자리, 명령, 토큰. 앞에 접두사(constrained 등)가 붙은 호출은 뺀다.</summary>
    static IEnumerable<(int At, ILOpCode Operation, int Token)> Calls(byte[] code)
    {
        var prefixed = false;
        for (var at = 0; at < code.Length;)
        {
            var start = at;
            var operation = code[at++] is 0xFE ? 0xFE00 | code[at++] : code[start];
            if (operation is 0x28 or 0x6F or 0x73 or 0xFE06 or 0xFE07 && !prefixed)
                yield return (start, (ILOpCode)operation, BitConverter.ToInt32(code, at));
            prefixed = operation is 0xFE12 or 0xFE13 or 0xFE14 or 0xFE16 or 0xFE1E;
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
    static int? Wrapper(MetadataReader reader, StubImage image, ILOpCode operation, int token, DriverPart part, bool web, Inside place, HashSet<string> seen, Definitions? definitions)
    {
        var (space, owner, name, signatureAt, parent) = ("", "", "", default(BlobHandle), 0);
        var (native, unseen) = (false, false);
        byte[]? closed = null;
        List<(int Index, string Kind)> own = [];
        switch (MetadataTokens.EntityHandle(token))
        {
            case { Kind: HandleKind.MemberReference } handle:
                var member = reader.GetMemberReference((MemberReferenceHandle)handle);
                if (member.Parent.Kind != HandleKind.TypeReference || member.GetKind() != MemberReferenceKind.Method) return null;
                var type = reader.GetTypeReference((TypeReferenceHandle)member.Parent);
                unseen = web && IsWeb(reader, type);
                if (!Readers.Any(s => In(reader, type, s)) && !IsEnvironment(reader, type) && !IsOpen(reader, member.Name) && !unseen) return null;
                (space, owner, name, signatureAt, parent) = (reader.GetString(type.Namespace), reader.GetString(type.Name), reader.GetString(member.Name), member.Signature, MetadataTokens.GetToken(member.Parent));
                break;
            case { Kind: HandleKind.MethodDefinition } handle:
                var method = reader.GetMethodDefinition((MethodDefinitionHandle)handle);
                native = IsNative(method) && part != DriverPart.SqliteNative;
                var holder = reader.GetTypeDefinition(method.GetDeclaringType());
                if (part == DriverPart.Postgres && !native) own = Postgres(reader.GetString(holder.Name), reader.GetString(method.Name), place);
                if (!native && own.Count == 0 && !IsOpen(reader, method.Name)) return null;
                if (!native && own.Count == 0 && (holder.GetGenericParameters().Count > 0 || operation is ILOpCode.Call)) return null;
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
        var at = 1;
        var count = StubBody.Number(signature, ref at);
        var returns = Next(signature, ref at);
        List<byte[]> arguments = [.. Enumerable.Range(0, count).Select(_ => Next(signature, ref at))];
        byte[] self = [0x12, .. Coded(parent)];
        var creates = operation == ILOpCode.Newobj;
        // C#은 new로 막 만든 객체와 base의 메서드, 기반 생성자를 call로 부른다. 감싼 메서드도 같은 명령으로 부른다. 구조체의 메서드도 call이라, 아는 클래스만 감싼다(아래).
        var direct = instance && operation == ILOpCode.Call;
        if (instance && !creates) arguments.Insert(0, self);
        string? NameOf(byte[] argument) => argument[0] is 0x11 or 0x12 && StubBody.Named(argument.AsSpan(1)) is { Kind: HandleKind.TypeReference } named
            ? reader.GetString(reader.GetTypeReference((TypeReferenceHandle)named).Name) : null;
        // Npgsql이 쓰는 소켓은 서버에 붙는 것만이다. 어느 서버인지는 접속을 열 때 보았다.
        if (part == DriverPart.Postgres && space == "System.Net.Sockets" && owner == "Socket" && name is "Connect" or "ConnectAsync" && arguments.Count > 1) own = [(1, ResultFormat.PostgresSocket)];
        foreach (var (_, kind) in own) seen.Add(kind);
        List<(int Index, string Kind)> probes = own.Count > 0 ? own : native ? [(None, ResultFormat.OutsideBlock + "call native code (" + name + ")")]
            : [.. Reaches(space, owner, creates ? ".ctor" : name, instance && !creates && name != ".ctor", returns is not [0x01], arguments, NameOf, part),
               .. direct && space != Io ? [] : Probes(space, owner, creates ? ".ctor" : name, instance && !creates && name != ".ctor", arguments, NameOf)];
        // 구조체일 수 있는 것의 메서드는 감쌀 수 없다.
        if (unseen && !direct)
            probes.AddRange(Enumerable.Range(0, arguments.Count).Where(i => (i > 0 || !instance || creates) && (arguments[i][0] == Text || NameOf(arguments[i]) is "FileInfo" or "DirectoryInfo" or "FileSystemInfo")).Select(i => (i, ResultFormat.DiskUnseen)));
        // 불러올 경로는 엔진이 정한다. 파일을 읽는 것으로 또 알리면 정한 것이 버려진다.
        foreach (var load in probes.FindAll(p => p is { Index: >= 0, Kind: ResultFormat.OutsideLoad })) probes.RemoveAll(p => p.Index == load.Index && p.Kind != ResultFormat.OutsideLoad);
        if (probes.Count == 0) return null;
        if (MetadataTokens.EntityHandle(token) is { Kind: HandleKind.MemberReference } used && definitions?.Of(reader, reader.GetMemberReference((MemberReferenceHandle)used)) is var (isStruct, isPublic))
        {
            // 상속한 형식에서만 부를 수 있는 것이다. 바깥에 닿는 것은 모두 공개 메서드로 들어가고, 그것은 감싼다.
            if (!isPublic || (isStruct && instance && !creates)) return null;
            if (isStruct && creates) self[0] = 0x11;
        }

        Note($"{space}.{owner}.{name} -> {string.Join(", ", probes.Select(p => p.Kind))}");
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
            if (IsGuarded(kind))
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

        // 엔진이 이 호스트만의 폴더로 보낸 경로면 그것으로 바꾼다(엔진의 StubShadow).
        void Redirect(int index)
        {
            var type = arguments[index][0] == Text ? image.CoreTypeRef("System", "String") : MetadataTokens.GetToken(StubBody.Named(arguments[index].AsSpan(1)));
            var function = image.TypeSpec([0x15, 0x12, .. StubBody.Coded(image.CoreTypeRef("System", "Func`2")), 2, 0x1C, 0x1C]);
            Emit(0x72, image.UserString("Proofmark.Path"));
            Emit(0x28, data);
            Emit(0x75, function);
            code.AddRange([0x25, 0x2D, 3, 0x26, 0x2B, 18]); // dup, brtrue.s 바꾸기로, pop, br.s 바꾸기 뒤로
            Argument(index);
            Emit(0x6F, image.MemberRef(function, "Invoke", [This, 1, 0x13, 1, 0x13, 0]));
            Emit(0x74, type); // castclass
            code.AddRange([0xFE, 0x0B, (byte)index, (byte)(index >> 8)]); // starg
        }

        foreach (var (index, kind) in probes) if (index is not (Result or After) and > Referred) Tell(index, kind);
        foreach (var index in probes.Where(p => p.Index >= 0 && IsPath(p.Kind)).Select(p => p.Index).Distinct())
            if (arguments[index][0] == Text || NameOf(arguments[index]) is "FileInfo" or "DirectoryInfo" or "FileSystemInfo") Redirect(index);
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

        for (var i = 0; i < arguments.Count; i++) Argument(i);
        Emit(creates ? (byte)0x73 : operation is ILOpCode.Callvirt or ILOpCode.Ldvirtftn || (operation == ILOpCode.Ldftn && instance) ? (byte)0x6F : (byte)0x28, token);
        var made = probes.Any(p => p.Index == Result);
        if (made)
        {
            code.Add(0x0A); // stloc.0
            // ldc.i4.1, newarr object, stloc.1, ldloc.1, ldc.i4.0, ldloc.0, stelem.ref
            if (binder) code.AddRange([0x17, 0x8D, .. BitConverter.GetBytes(image.CoreTypeRef("System", "Object")), 0x0B, 0x07, 0x16, 0x06, 0xA2]);
            foreach (var (index, kind) in probes) if (index == Result) Tell(index, kind);
            // ldloc.1, ldc.i4.0, ldelem.ref, castclass, stloc.0
            if (binder) code.AddRange([0x07, 0x16, 0x9A, 0x74, .. BitConverter.GetBytes(MetadataTokens.GetToken(StubBody.Named(returns.AsSpan(1)))), 0x0A]);
            code.Add(0x06);
        }

        foreach (var (index, kind) in probes) if (index is After or <= Referred) Tell(index, kind);
        code.Add(0x2A);
        return image.AddMethod($"{owner}.{name}", [0, .. StubBody.Compressed(arguments.Count), .. creates ? self : returns, .. arguments.SelectMany(a => a)], [.. code], arguments.Count + 4, binder ? [0x07, 2, .. returns, 0x1D, 0x1C] : made ? [0x07, 1, .. returns] : []);
    }

    /// <summary>알릴 것의 자리가 인자가 아니다: 값이 없거나, 부른 뒤의 결과거나, 값 없이 부른 뒤에 알린다.</summary>
    const int None = -1, Result = -2, After = -3;

    /// <summary>이 값에서 인자의 자리를 뺀 것은 그 out 인자가 부른 뒤에 가리키는 객체다.</summary>
    const int Referred = -1000;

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

    static bool IsEnvironment(MetadataReader reader, TypeReference type) =>
        type.ResolutionScope.Kind == HandleKind.AssemblyReference && reader.StringComparer.Equals(type.Namespace, "System") && (reader.StringComparer.Equals(type.Name, "Environment") || reader.StringComparer.Equals(type.Name, "Activator")
            || reader.StringComparer.Equals(type.Name, "Type") || reader.StringComparer.Equals(type.Name, "Delegate"));

    /// <summary>XML 문서 안에 적힌 다른 파일을 읽을 수 있는 어셈블리인가. .NET은 스스로는 그러지 않고, 이 형식을 넘겨야 한다.</summary>
    public static bool ResolvesXml(byte[] image)
    {
        using var pe = new PEReader(new MemoryStream(image, writable: false));
        if (!pe.HasMetadata) return false;
        var reader = pe.GetMetadataReader();
        return reader.TypeReferences.Any(t => reader.GetTypeReference(t) is var type && reader.StringComparer.Equals(type.Namespace, "System.Xml") && reader.StringComparer.StartsWith(type.Name, "XmlUrlResolver"));
    }

    static bool IsPath(string kind) => kind is ResultFormat.DiskOwn or ResultFormat.DiskOpen or ResultFormat.DiskSee or ResultFormat.DiskList or ResultFormat.DiskTree or ResultFormat.DiskAny
        or ResultFormat.DiskRemove or ResultFormat.DiskInto or ResultFormat.DiskMake
        or ResultFormat.DiskUnseen or ResultFormat.SqliteOpen or ResultFormat.PostgresText or ResultFormat.OutsideLoad;

    /// <summary>엔진이 막을 수 있어야 하는 일인가. 보기만 하는 것은 아니다.</summary>
    static bool IsGuarded(string kind) => kind.StartsWith(ResultFormat.OutsideWait, StringComparison.Ordinal) || kind is ResultFormat.DiskOwn or ResultFormat.DiskOpen or ResultFormat.DiskRemove or ResultFormat.DiskInto or ResultFormat.OutsideOpen or ResultFormat.OutsideTarget
        or ResultFormat.OutsideInvoke or ResultFormat.OutsideLoad or ResultFormat.OutsideBinder or ResultFormat.OutsideNamed or ResultFormat.SqliteOpen or ResultFormat.SqliteOpened or ResultFormat.SqliteExtensions || kind.StartsWith(ResultFormat.Postgres, StringComparison.Ordinal) || kind.StartsWith(ResultFormat.OutsideBlock, StringComparison.Ordinal);

    /// <summary>바깥 상태를 바꿀 수 있는 호출과, 부르기 전에 엔진이 막을지 볼 것. 파일을 쓰고 여는 것은 <see cref="Probes"/>의 own과 open이 함께 알린다.</summary>
    static List<(int Index, string Kind)> Reaches(string space, string type, string name, bool instance, bool returns, List<byte[]> arguments, Func<byte[], string?> nameOf, DriverPart part)
    {
        const string remove = ResultFormat.DiskRemove, own = ResultFormat.DiskOwn, into = ResultFormat.DiskInto;
        if (name.EndsWith("Async", StringComparison.Ordinal)) name = name[..^5];
        List<int> texts = [.. Enumerable.Range(0, arguments.Count).Where(i => arguments[i][0] == Text)];
        List<(int, string)> Block(string what) => [(None, ResultFormat.OutsideBlock + what)];
        List<(int, string)> Connect() =>
        [
            .. Enumerable.Range(0, arguments.Count).Where(i => arguments[i][0] == Text || nameOf(arguments[i]) is "EndPoint" or "IPEndPoint" or "DnsEndPoint" or "IPAddress").Take(1).Select(i => (i, ResultFormat.OutsideHost)),
            .. Enumerable.Range(0, arguments.Count).Where(i => arguments[i][0] == 0x08).Take(1).Select(i => (i, ResultFormat.OutsidePort)), .. Block("connect a socket"),
        ];
        List<(int, string)> At(int index, string kind) => index < arguments.Count ? [(index, kind)] : [];
        List<(int, string)> LastText(string kind) => texts.Count == 0 ? [] : [(texts[^1], kind)];
        List<(int, string)> Filled() => [(returns ? Result : After, ResultFormat.DiskFilled)];
        List<(int, string)> Methods() => [.. Enumerable.Range(0, arguments.Count).Where(i => nameOf(arguments[i]) is "MethodInfo" or "ConstructorInfo" or "MethodBase").Select(i => (i, ResultFormat.OutsideInvoke))];
        if (instance && name is "Open" or "OpenConnection" && arguments.Count <= 2 && space != Io) return [(0, ResultFormat.OutsideOpen)];
        if (space == "SQLitePCL")
        {
            if (!ResultFormat.OpensSqlite(name) || (part == DriverPart.SqliteNative)) return [];
            var number = Enumerable.Range(0, arguments.Count).Where(i => arguments[i][0] == 0x08).Take(1);
            var made = arguments.FindIndex(a => a[0] == 0x10);
            return part != DriverPart.Sqlite ? Block("open SQLite without Microsoft.Data.Sqlite")
                : name == "sqlite3_enable_load_extension" ? [.. number.Select(i => (i, ResultFormat.SqliteExtensions))]
                : name.StartsWith("sqlite3_open", StringComparison.Ordinal) && texts.Contains(0) && made > 0
                    ? [.. number.Select(i => (i, ResultFormat.SqliteFlags)), (0, ResultFormat.SqliteOpen), (Referred - made, ResultFormat.SqliteOpened)]
                    : Block("use " + name + " of SQLite");
        }

        var changes = name.StartsWith("Set", StringComparison.Ordinal) || name.StartsWith("set_", StringComparison.Ordinal);
        // 막지는 않지만 다른 프로세스와 서로 보이는 것. 구현이 도는 동안에는 기다려야 한다(엔진의 Turn).
        List<(int, string)> Wait(string what) => [(None, ResultFormat.OutsideWait + what)];
        return (space, type) switch
        {
            ("Microsoft.Win32", "Registry" or "RegistryKey" or "RegistryHive") when !(changes || name.StartsWith("Create", StringComparison.Ordinal) || name.StartsWith("Delete", StringComparison.Ordinal)) => Wait("registry"),
            ("System.Diagnostics", "Process") when name.StartsWith("GetProcess", StringComparison.Ordinal) => Wait("processes"),
            ("System.IO.MemoryMappedFiles", "MemoryMappedFile") when name is "CreateNew" or "CreateOrOpen" or "OpenExisting" && texts.Contains(0) => Wait("shared memory"),
            ("System.IO.Pipes", "NamedPipeServerStream") when name == ".ctor" => Wait("named pipe"),
            ("System.Net.NetworkInformation", "IPGlobalProperties" or "NetworkInterface" or "NetworkChange") => Wait("network"),
            ("System.Diagnostics", "EventLog") when name.StartsWith("Get", StringComparison.Ordinal) || name.StartsWith("get_", StringComparison.Ordinal) || name.EndsWith("Exists", StringComparison.Ordinal) => Wait("event log"),
            (Io, "FileSystemWatcher") => Wait("file system events"),
            (Io, "File") => name switch
            {
                "Delete" => At(0, remove),
                "Move" => At(0, remove),
                "Replace" => [.. At(0, remove), .. At(1, remove), .. texts.Contains(2) ? At(2, own) : []],
                "CreateSymbolicLink" or "CreateHardLink" or "Encrypt" or "Decrypt" => At(0, own),
                _ => changes ? At(0, own) : [],
            },
            (Io, "Directory") => name switch
            {
                "Delete" => At(0, remove),
                "Move" => [.. At(0, remove), .. At(1, own)],
                "CreateDirectory" => At(0, ResultFormat.DiskMake),
                "CreateSymbolicLink" => At(0, own),
                "CreateTempSubdirectory" => [(Result, ResultFormat.DiskMade)],
                "SetCurrentDirectory" => [],
                _ => changes ? At(0, own) : [],
            },
            (Io, "Path") when name == "GetTempFileName" => [(Result, ResultFormat.DiskMade)],
            (Io, "FileInfo" or "DirectoryInfo" or "FileSystemInfo") when instance => name switch
            {
                "Delete" or "MoveTo" => [(0, remove), .. type == "DirectoryInfo" ? At(1, own) : []],
                "Replace" => [(0, remove), .. At(1, remove)],
                "Create" when type != "FileInfo" => [(0, ResultFormat.DiskMake)],
                "CreateSubdirectory" => [(Result, ResultFormat.DiskMadeInside)],
                "CreateAsSymbolicLink" or "Encrypt" or "Decrypt" => [(0, own)],
                _ => changes ? [(0, own)] : [],
            },
            (Io, "FileSystemAclExtensions") => At(0, own),
            ("System.IO.MemoryMappedFiles", "MemoryMappedFile") when name == "CreateFromFile" && texts.Contains(0) => At(0, own),
            ("System.IO.Compression", "ZipFile") => name switch { "CreateFromDirectory" => LastText(own), "ExtractToDirectory" => [.. LastText(into), .. Filled()], "Open" => At(0, own), _ => [] },
            ("System.IO.Compression", "ZipFileExtensions") => name switch { "ExtractToFile" => LastText(own), "ExtractToDirectory" => [.. LastText(into), .. Filled()], _ => [] },
            ("System.Formats.Tar", "TarFile") => name switch { "CreateFromDirectory" => LastText(own), "ExtractToDirectory" => [.. LastText(into), .. Filled()], _ => [] },
            ("System.Formats.Tar", "TarEntry") when name == "ExtractToFile" => LastText(own),
            ("System.IO.IsolatedStorage", "IsolatedStorageFile") when !instance => Block("open isolated storage"),
            ("System.IO.Pipes", "NamedPipeClientStream") when name == "Connect" => Block("connect to a named pipe"),
            ("System.IO.Pipes", "NamedPipeServerStream") when name is "WaitForConnection" or "BeginWaitForConnection" => Block("listen on a named pipe"),
            ("System.Xml.Linq", "XDocument" or "XElement" or "XStreamingElement") when name == "Save" && texts.Count > 0 => At(texts[0], own),
            ("System.Xml", "XmlDocument") when name == "Save" && texts.Count > 0 => At(texts[0], own),
            ("System.Xml", "XmlWriter" or "XmlTextWriter") when name is "Create" or ".ctor" && texts.Contains(0) => At(0, own),
            ("System", "Environment") when name is "Exit" or "FailFast" => [(None, ResultFormat.OutsideEnd)],
            ("System.Diagnostics", "Process") when name is "Start" or "Kill" => Block(name == "Start" ? "start another process" : "stop another process"),
            ("System.Threading", "Mutex" or "Semaphore" or "EventWaitHandle" or "MutexAcl" or "SemaphoreAcl" or "EventWaitHandleAcl") when texts.Count > 0 && (name is ".ctor" or "Create" || name.EndsWith("OpenExisting", StringComparison.Ordinal)) => At(texts[0], ResultFormat.OutsideNamed),
            ("System.Diagnostics", "EventLog") when name.StartsWith("Write", StringComparison.Ordinal) || name.StartsWith("Delete", StringComparison.Ordinal) || name is "CreateEventSource" or "Clear" or "ModifyOverflowPolicy" or "RegisterDisplayName" || changes && name == "set_MaximumKilobytes"
                => Block("change the Windows event log"),
            ("System.Diagnostics", "EventLogTraceListener") when !instance => Block("change the Windows event log"),
            ("System.Diagnostics", "TextWriterTraceListener" or "DefaultTraceListener" or "XmlWriterTraceListener") when texts.Contains(0) && !instance => At(0, own),
            ("System.Net.Sockets", "Socket") when name is "Connect" or "BeginConnect" => Connect(),
            ("System.Net.Sockets", "Socket") when name is "Bind" or "Listen" => [(0, ResultFormat.OutsideServer), (name == "Bind" ? 1 : 0, ResultFormat.OutsideHost), .. Block("listen on a socket")],
            ("System.Net.Sockets", "Socket") when name is "SendTo" or "BeginSendTo" => Block("send on a socket"),
            ("System.Net.Sockets", "TcpClient") when name is "Connect" or "BeginConnect" || (name == ".ctor" && arguments.Any(a => a[0] is Text or 0x12 or 0x08)) => Connect(),
            ("System.Net.Sockets", "UdpClient") when name is "Connect" or "BeginConnect" or "Send" or "BeginSend" || (name == ".ctor" && arguments.Any(a => a[0] is Text or 0x12 or 0x08)) => Block("send on a socket"),
            ("System.Net.Sockets", "TcpListener") when name == "Start" => [(0, ResultFormat.OutsideServer), (0, ResultFormat.OutsideHost), .. Block("listen on a socket"), (After, ResultFormat.OutsideListens)],
            ("System.Net", "HttpListener") when name == "Start" => Block("listen on a socket"),
            ("System.Net", "WebClient" or "WebRequest" or "HttpWebRequest" or "FtpWebRequest") when instance && !name.StartsWith("get_", StringComparison.Ordinal) && !changes => Block("send a web request"),
            ("System.Net.Mail", "SmtpClient") when name.StartsWith("Send", StringComparison.Ordinal) => Block("send mail"),
            ("System.Net.NetworkInformation", "Ping") when name.StartsWith("Send", StringComparison.Ordinal) => Block("send a ping"),
            ("System.Net.WebSockets", "ClientWebSocket") when name == "Connect" => Block("connect a web socket"),
            ("System.Net.Quic", _) when name is "Connect" or "Listen" => Block("connect or listen with QUIC"),
            ("Microsoft.Win32", "Registry" or "RegistryKey") when changes || name.StartsWith("Create", StringComparison.Ordinal) || name.StartsWith("Delete", StringComparison.Ordinal) => Block("change the registry"),
            ("System", "Environment") when name == "SetEnvironmentVariable" && arguments.Count == 3 => [(2, ResultFormat.OutsideTarget)],
            ("System", "Type") when name.StartsWith("GetTypeFromProgID", StringComparison.Ordinal) || name.StartsWith("GetTypeFromCLSID", StringComparison.Ordinal) => Block("use a COM component"),
            ("System", "Type") when name == "InvokeMember" => [(0, ResultFormat.OutsideInvoke)],
            ("System", "Activator") when name == "CreateInstance" && arguments.Count > 0 && nameOf(arguments[0]) == "Type" => [(0, ResultFormat.OutsideInvoke)],
            ("System", "Delegate") when name == "CreateDelegate" => [.. Enumerable.Range(0, arguments.Count).Where(i => nameOf(arguments[i]) == "MethodInfo").Take(1).Select(i => (i, ResultFormat.OutsideInvoke))],
            ("System.Reflection", "MethodBase" or "MethodInfo" or "ConstructorInfo") when instance && name is "Invoke" or "CreateDelegate" =>
                [(0, ResultFormat.OutsideInvoke), .. Enumerable.Range(1, arguments.Count - 1).Where(i => arguments[i][0] == 0x1D).Select(i => (i, ResultFormat.DiskAny))],
            ("System.Linq.Expressions", "Expression") when name is "Call" or "New" or "Invoke" or "Unary" or "Binary" => Methods(),
            ("System.Reflection.Emit", "ILGenerator") when name is "Emit" or "EmitCall" => Methods(),
            ("System.Reflection.Emit", "PersistedAssemblyBuilder") when name == "Save" => LastText(own),
            ("Microsoft.CSharp.RuntimeBinder", "Binder") when !instance => [(Result, ResultFormat.OutsideBinder)],
            // C#에서도 부를 수 있는 .NET의 것이다. 늦은 바인딩(NewLateBinding)은 dynamic과 같은 일을 리플렉션으로 한다.
            ("Microsoft.VisualBasic", "FileSystem") when name is not ("FreeFile" or "SPC" or "TAB") => Block("use files through Microsoft.VisualBasic"),
            ("Microsoft.VisualBasic", "Interaction") when name is "Shell" or "CreateObject" or "GetObject" or "SaveSetting" or "DeleteSetting" or "AppActivate" or "CallByName" => Block("use " + name + " of Microsoft.VisualBasic"),
            ("Microsoft.VisualBasic.FileIO", "FileSystem") when name is not ("CombinePath" or "GetName" or "GetParentPath") => Block("use files through Microsoft.VisualBasic"),
            ("Microsoft.VisualBasic.CompilerServices", "NewLateBinding" or "LateBinding" or "Versioned") when name.Contains("Late", StringComparison.Ordinal) || name == "CallByName" => Block("call a member that is known only at run time"),
            ("System.Xml.Xsl", "XslCompiledTransform") when name == "Transform" && texts.Count > 1 => LastText(own),
            ("System.Data.Common", "DataAdapter" or "DbDataAdapter") when name is "Fill" or "FillSchema" or "Update" => Block("use a database through a data adapter"),
            ("System.Reflection", "MethodInvoker" or "ConstructorInvoker") when name == "Create" => [(0, ResultFormat.OutsideInvoke)],
            ("System.Reflection", "Assembly") when name is "LoadFrom" or "LoadFile" or "UnsafeLoadFrom" => At(0, ResultFormat.OutsideLoad),
            ("System.Reflection", "Assembly") when name == "Load" && arguments[0][0] == 0x1D => [(None, ResultFormat.OutsideLoad)],
            ("System.Runtime.Loader", "AssemblyLoadContext") when name is "LoadFromAssemblyPath" or "LoadFromNativeImagePath" => At(1, ResultFormat.OutsideLoad),
            ("System.Runtime.Loader", "AssemblyLoadContext") when name == "LoadFromStream" => [(None, ResultFormat.OutsideLoad)],
            ("System.Runtime.InteropServices", "NativeLibrary") when name is not ("SetDllImportResolver" or "Free") => Block("load native code"),
            ("System.Runtime.InteropServices", "Marshal") when name == "GetDelegateForFunctionPointer" => Block("call native code"),
            ("System.Security.Cryptography", "CngKey") when !instance || name == "Delete" => Block("change the key store"),
            ("System.Security.Cryptography.X509Certificates", "X509Store") when name.StartsWith("Add", StringComparison.Ordinal) || name.StartsWith("Remove", StringComparison.Ordinal) => Block("change the certificate store"),
            // 데이터 보호의 키는 사용자 폴더에 있고, 로거는 만들어진 뒤에는 프레임워크 안에서 쓴다.
            (_, "IDeletableKeyManager" or "XmlKeyManager") when name == "DeleteKeys" => Block("delete the data protection keys"),
            ("Microsoft.Extensions.DependencyInjection", _) when name == "AddW3CLogging" => Block("write W3C log files"),
            _ => [],
        };
    }

    [ThreadStatic]
    internal static SortedDictionary<string, int>? Noted;

    static void Note(string what)
    {
        if (Noted is not { } noted) return;
        noted[what] = noted.GetValueOrDefault(what) + 1;
    }

    // 조사용(시제품): 이름이 같은 멤버를 부르는 메서드와 그것을 부르는 메서드들.
    public static void Where(string file, string wanted, TextWriter output)
    {
        using var pe = new PEReader(File.OpenRead(file));
        var reader = pe.GetMetadataReader();
        Dictionary<int, HashSet<int>> callers = [];
        HashSet<int> found = [];
        string Name(int row) => reader.GetMethodDefinition(MetadataTokens.MethodDefinitionHandle(row)) is var m ? Outer(reader, m.GetDeclaringType()) + "::" + reader.GetString(reader.GetTypeDefinition(m.GetDeclaringType()).Name) + "." + reader.GetString(m.Name) : "";
        foreach (var handle in reader.MethodDefinitions)
        {
            var method = reader.GetMethodDefinition(handle);
            if (method.RelativeVirtualAddress == 0) continue;
            var row = MetadataTokens.GetRowNumber(handle);
            foreach (var (_, _, token) in Calls(pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!))
            {
                var called = MetadataTokens.EntityHandle(token);
                if (called.Kind == HandleKind.MethodSpecification) called = reader.GetMethodSpecification((MethodSpecificationHandle)called).Method;
                if (called.Kind == HandleKind.MemberReference && reader.GetMemberReference((MemberReferenceHandle)called) is var member && reader.StringComparer.Equals(member.Name, wanted)) found.Add(row);
                if (called.Kind != HandleKind.MethodDefinition) continue;
                if (!callers.TryGetValue(MetadataTokens.GetRowNumber(called), out var set)) callers[MetadataTokens.GetRowNumber(called)] = set = [];
                set.Add(row);
            }
        }

        foreach (var start in found)
        {
            output.WriteLine(Name(start));
            HashSet<int> seen = [start];
            for (Queue<(int, int)> left = new([(start, 1)]); left.TryDequeue(out var next);)
                foreach (var caller in callers.GetValueOrDefault(next.Item1) ?? [])
                    if (seen.Add(caller))
                    {
                        output.WriteLine(new string(' ', next.Item2 * 2) + "<- " + Name(caller));
                        left.Enqueue((caller, next.Item2 + 1));
                    }
        }
    }

    // 조사용(시제품): 감쌀 규칙이 고르지만 감쌀 수 없는 멤버.
    public static void Unwrappable(string folder, TextWriter output)
    {
        foreach (var file in Directory.EnumerateFiles(folder, "*.dll").Order(StringComparer.Ordinal))
        {
            using var pe = new PEReader(File.OpenRead(file));
            if (!pe.HasMetadata) continue;
            var reader = pe.GetMetadataReader();
            foreach (var type in reader.TypeDefinitions.Select(reader.GetTypeDefinition))
            {
                if ((type.Attributes & TypeAttributes.VisibilityMask) != TypeAttributes.Public) continue;
                var (space, name) = (reader.GetString(type.Namespace), reader.GetString(type.Name));
                var web = !space.StartsWith("Microsoft.Extensions.Logging", StringComparison.Ordinal) && (space.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal) || space.StartsWith("Microsoft.Extensions", StringComparison.Ordinal));
                if (!web && !Readers.Any(r => space == r || space.StartsWith(r + ".", StringComparison.Ordinal)) && !(space == "System" && name is "Environment" or "Activator" or "Type" or "Delegate")) continue;
                var based = type.BaseType.IsNil ? "" : type.BaseType.Kind switch { HandleKind.TypeReference => reader.GetString(reader.GetTypeReference((TypeReferenceHandle)type.BaseType).Name), HandleKind.TypeDefinition => reader.GetString(reader.GetTypeDefinition((TypeDefinitionHandle)type.BaseType).Name), _ => "" };
                var value = based == "ValueType";
                if (type.GetGenericParameters().Count > 0) continue;
                foreach (var method in type.GetMethods().Select(reader.GetMethodDefinition))
                {
                    var access = method.Attributes & MethodAttributes.MemberAccessMask;
                    var hidden = access is MethodAttributes.Family or MethodAttributes.FamORAssem;
                    if (access != MethodAttributes.Public && !hidden) continue;
                    if (!hidden && !value) continue;
                    var signature = reader.GetBlobBytes(method.Signature);
                    if (signature[0] is not (0 or This)) continue;
                    var instance = signature[0] == This;
                    var at = 1;
                    var count = StubBody.Number(signature, ref at);
                    var returns = Next(signature, ref at);
                    List<byte[]> arguments = [.. Enumerable.Range(0, count).Select(_ => Next(signature, ref at))];
                    var called = reader.GetString(method.Name);
                    if (called == ".cctor") continue;
                    var self = MetadataTokens.GetToken(type.GetMethods().Count > 0 ? method.GetDeclaringType() : default);
                    string? NameOf(byte[] a) => a[0] is 0x11 or 0x12 ? StubBody.Named(a.AsSpan(1)) switch { { Kind: HandleKind.TypeReference } r => reader.GetString(reader.GetTypeReference((TypeReferenceHandle)r).Name), { Kind: HandleKind.TypeDefinition } d => reader.GetString(reader.GetTypeDefinition((TypeDefinitionHandle)d).Name), _ => null } : null;
                    foreach (var (creates, virtually) in called == ".ctor" ? ((bool, bool)[])[(value, false), (false, false)] : instance && !value ? [(false, false), (false, true)] : [(false, false)])
                    {
                        List<byte[]> given = [.. arguments];
                        if (instance && !creates) given.Insert(0, [0x12, .. Coded(self)]);
                        var direct = instance && !creates && !virtually;
                        List<(int Index, string Kind)> probes;
                        try
                        {
                            probes = [.. Reaches(space, name, called, instance && !creates && called != ".ctor", returns is not [0x01], given, NameOf, DriverPart.None),
                                .. direct && space != Io ? [] : Probes(space, name, called, instance && !creates && called != ".ctor", given, NameOf)];
                            if (web && !direct) probes.AddRange(Enumerable.Range(0, given.Count).Where(i => given[i][0] == Text || NameOf(given[i]) is "FileInfo" or "DirectoryInfo" or "FileSystemInfo").Select(i => (i, ResultFormat.DiskUnseen)));
                        }
                        catch (ArgumentOutOfRangeException)
                        {
                            probes = [(None, "?")];
                        }

                        if (probes.Count > 0) output.WriteLine($"{(value ? "struct" : "class")} {(creates ? "new" : direct ? "base/call" : virtually ? "callvirt" : "static")} {access} {space}.{name}.{called}({string.Join(", ", given.Select(g => NameOf(g) ?? "0x" + g[0].ToString("X2", System.Globalization.CultureInfo.InvariantCulture)))}) -> {string.Join(", ", probes)}");
                    }
                }
            }
        }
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

    /// <summary>
    /// 부르기 전에 알릴 인자와 그 뜻(<see cref="ResultFormat.DiskSee"/> 등). 순서대로 알린다. 적기만 하는 호출은 앞 실행의 것을 드러내지 않으므로 알리지 않거나 own이다.
    /// 뜻을 모르는 멤버는 본 것으로 친다.
    /// </summary>
    static List<(int Index, string Kind)> Probes(string space, string type, string name, bool instance, List<byte[]> arguments, Func<byte[], string?> nameOf)
    {
        // 파일 이름을 받아 읽는 것이 없는 네임스페이스다. 막을 것만 본다.
        if (space == "SQLitePCL" || space.StartsWith("Microsoft.Extensions.", StringComparison.Ordinal) || space.StartsWith("Microsoft.AspNetCore.", StringComparison.Ordinal)) return [];
        const string own = ResultFormat.DiskOwn, open = ResultFormat.DiskOpen, see = ResultFormat.DiskSee, mode = ResultFormat.DiskMode;
        if (name.EndsWith("Async", StringComparison.Ordinal)) name = name[..^5];
        List<int> texts = [.. Enumerable.Range(0, arguments.Count).Where(i => arguments[i][0] == Text)];
        // 여는 방법과 하려는 일(FileAccess)을 먼저 알린다.
        IEnumerable<(int, string)> How() => Enumerable.Range(0, arguments.Count).Where(i => nameOf(arguments[i]) is "FileMode" or "FileAccess" or "FileStreamOptions").Select(i => (i, mode));
        List<(int, string)> First(string kind) => texts.Count == 0 ? [] : [(texts[0], kind)];
        var deep = arguments.Any(a => nameOf(a) is "SearchOption" or "EnumerationOptions") ? ResultFormat.DiskTree : ResultFormat.DiskList;

        if (space == Io && !instance)
        {
            switch (type)
            {
                case "Path":
                    return name == "Exists" ? First(see) : [];
                case "File":
                    return name switch
                    {
                        "WriteAllText" or "WriteAllBytes" or "WriteAllLines" or "Create" or "CreateText" => First(own),
                        "AppendAllText" or "AppendAllBytes" or "AppendAllLines" or "AppendText" or "OpenWrite" => First(open),
                        "Open" or "OpenHandle" => [.. How(), .. First(open)],
                        "Copy" or "Move" => [(0, see), (1, own)],
                        "Delete" or "Encrypt" or "Decrypt" or "CreateSymbolicLink" => [],
                        _ when name.StartsWith("Set", StringComparison.Ordinal) => [],
                        "Replace" => [.. texts.Select(i => (i, see))],
                        _ => First(see),
                    };
                case "Directory":
                    return name switch
                    {
                        "Exists" or "GetCreationTime" or "GetCreationTimeUtc" or "ResolveLinkTarget" => First(see),
                        "GetFiles" or "GetDirectories" or "GetFileSystemEntries" or "EnumerateFiles" or "EnumerateDirectories" or "EnumerateFileSystemEntries" => First(deep),
                        "GetLastWriteTime" or "GetLastWriteTimeUtc" => First(ResultFormat.DiskList),
                        _ => [],
                    };
                case "FileStream":
                    return [.. How(), .. First(open)];
                case "StreamWriter":
                    return [.. Enumerable.Range(0, arguments.Count).Where(i => arguments[i][0] == Boolean && texts.Count > 0).Take(1).Select(i => (i, mode)), .. texts.Count > 0 && How().Any() ? [.. How(), .. First(open)] : First(own)];
                case "FileInfo" or "DirectoryInfo" or "DriveInfo" or "FileSystemWatcher" or "StringReader" or "StringWriter" or "MemoryStream" or "BinaryWriter":
                    return [];
                case "StreamReader" when texts.Contains(0):
                    return First(see);
            }
        }

        if (space == Io && type is "FileInfo" or "DirectoryInfo" or "FileSystemInfo")
        {
            return name switch
            {
                "get_Name" or "get_FullName" or "get_Extension" or "get_DirectoryName" or "get_Directory" or "get_Parent" or "get_Root" or "ToString" or "Delete" or "CreateSubdirectory" => [],
                _ when name.StartsWith("set_", StringComparison.Ordinal) => [],
                "Create" => type == "FileInfo" ? [(0, own)] : [],
                "CreateText" => [(0, own)],
                "AppendText" or "OpenWrite" => [(0, open)],
                "Open" => [.. How(), (0, open)],
                "CopyTo" or "MoveTo" => [(0, see), (1, own)],
                _ when name.StartsWith("Enumerate", StringComparison.Ordinal) || name is "GetFiles" or "GetDirectories" or "GetFileSystemInfos" => [(0, deep)],
                _ => [(0, see)],
            };
        }

        // 열어 둔 파일을 읽는 호출. 여는 때에는 적으려는 것인지 읽으려는 것인지 모른다.
        if (space == Io && instance && type is "Stream" or "FileStream")
            return name.StartsWith("Read", StringComparison.Ordinal) || name.StartsWith("CopyTo", StringComparison.Ordinal) || name is "get_Length" or "BeginRead" ? [(0, see)] : [];
        if (instance && space == Io) return [];
        // 진단 이름은 파일이 아니다. EF Core는 SQL 하나에 이것을 수십 번 묻는다.
        if (space == "System.Diagnostics" && type is "DiagnosticSource" or "DiagnosticListener" && name == "IsEnabled") return [];

        return [.. Enumerable.Range(instance ? 1 : 0, arguments.Count - (instance ? 1 : 0))
            .Where(i => arguments[i][0] == Text || nameOf(arguments[i]) is "Stream" or "FileStream" or "FileInfo" or "DirectoryInfo" or "FileSystemInfo").Select(i => (i, ResultFormat.DiskAny))];
    }

    static bool In(MetadataReader reader, TypeReference type, string space)
    {
        if (type.ResolutionScope.Kind != HandleKind.AssemblyReference) return false;
        var name = reader.GetString(type.Namespace);
        return name.StartsWith(space, StringComparison.Ordinal) && (name.Length == space.Length || name[space.Length] == '.');
    }
}
