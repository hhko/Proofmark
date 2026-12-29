using System.Buffers;
using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>테스트 빌드 하나가 이번 세션에 거부해야 할 stub 묶음(#226). 파일의 모양은 <see cref="ResultFormat.StubsSuffix"/>에 있다.</summary>
internal sealed record StubDeclaration(Guid Build, IReadOnlyList<string> Stubs);

/// <summary>
/// stub 묶음을 결과 폴더에 적는다. stub을 돌리기 전에 적으므로, stub 실행이 결과 없이 죽어도 묶음이 작아지지 않는다. 같은 빌드를 다시 적으면 파일이 하나 더 생기고
/// 읽는 쪽이 이름을 합친다. 그래서 있는 파일을 고치지 않는다.
/// </summary>
internal static class StubDeclarations
{
    public static void Write(string results, string session, Guid build, IReadOnlyList<string> stubs) => Save(results, session, build.ToString("D"), ResultFormat.StubsSuffix, writer =>
    {
        writer.WriteString("build", build.ToString("D"));
        writer.WriteString("session", session);
        writer.WriteStartArray("stubs");
        foreach (var stub in stubs.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)) writer.WriteStringValue(stub);
        writer.WriteEndArray();
    });

    /// <summary>호스트를 죽인 property의 실패가 거부가 아닌 까닭. 엔진이 적는 값(<see cref="ResultFormat.Misfit"/>)과 겹치지 않는다.</summary>
    public const string Crashed = "crashed";

    /// <summary>준비 코드가 막혀 시작하지 못한 property의 결과. 엔진은 시작하지 않은 것을 적지 못한다.</summary>
    public static void WriteBlocked(string results, string session, Guid build, string id, string stub, StubBlock block) => WriteFailed(results, session, build, id, stub, writer =>
    {
        writer.WriteString("blocked", "(in setup code that runs before the property) " + block.What);
        if (block.Place is not null) writer.WriteString("allow", block.Place);
    });

    /// <summary>도는 동안 실행에 쓰이는 파일(<paramref name="file"/>)이 바뀐 실행의 결과. 그 호스트가 적은 것은 쓰지 않는다.</summary>
    public static void WriteChanged(string results, string session, Guid build, string id, string stub, string file) =>
        WriteFailed(results, session, build, id, stub, writer => writer.WriteString("changed", file));

    /// <summary>호스트를 죽여서 빼고 돌린 property의 결과. 죽은 호스트는 적지 못한다.</summary>
    /// <param name="why"><see cref="Crashed"/>나, 끝나지 않아 끊다가 죽었으면 <see cref="ResultFormat.Endless"/>.</param>
    public static void WriteKiller(string results, string session, Guid build, string id, string stub, string why) =>
        WriteFailed(results, session, build, id, stub, writer => writer.WriteString(ResultFormat.Misfit, why));

    static void WriteFailed(string results, string session, Guid build, string id, string stub, Action<Utf8JsonWriter> why) => Save(results, session, id, ResultFormat.ResultSuffix, writer =>
    {
        writer.WriteString("build", build.ToString("D"));
        writer.WriteString("run", Guid.NewGuid().ToString("D"));
        writer.WriteString("session", session);
        writer.WriteString("stub", stub);
        writer.WriteString("id", id);
        writer.WriteString("outcome", "failed");
        why(writer);
    });

    /// <summary>빈 이름을 찾아 옮기는 동안. 두 앱(대상 프레임워크마다 하나)이 같은 ID를 함께 적으면 같은 이름을 고른다. 이 이름의 파일은 stub을 돌리는 동안 이 프로세스만 쓴다.</summary>
    static readonly Lock Naming = new();

    static void Save(string results, string session, string key, string suffix, Action<Utf8JsonWriter> write)
    {
        var folder = Path.GetFullPath(results);
        Directory.CreateDirectory(folder);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("format", ResultFormat.Format);
            write(writer);
            writer.WriteEndObject();
        }

        lock (Naming)
        {
            var number = 1;
            string Name() => Path.Combine(folder, ResultFormat.FileName(key, session, number, suffix));
            while (File.Exists(Name())) number++;
            var temporary = ResultFormat.Temporary(Name());
            try
            {
                File.WriteAllBytes(temporary, [.. buffer.WrittenSpan, (byte)'\n']);
                File.Move(temporary, Name(), overwrite: false);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }
}
