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

    /// <summary>준비 코드가 막혀 시작하지 못한 property의 결과. 엔진은 시작하지 않은 것을 적지 못한다.</summary>
    public static void WriteBlocked(string results, string session, Guid build, string id, string stub, int round, StubBlock block) => Save(results, session, id, ResultFormat.ResultSuffix, writer =>
    {
        writer.WriteString("build", build.ToString("D"));
        writer.WriteString("run", Guid.NewGuid().ToString("D"));
        writer.WriteString("session", session);
        writer.WriteString("stub", stub);
        if (round != 0) writer.WriteNumber("round", round);
        writer.WriteString("id", id);
        writer.WriteString("outcome", "failed");
        writer.WriteString("blocked", "(in setup code that runs before the property) " + block.What);
        if (block.Place is not null) writer.WriteString("allow", block.Place);
        writer.WriteBoolean("looked", true);
    });

    /// <summary>
    /// 도는 동안 실행에 쓰이는 파일(<paramref name="file"/>)이 바뀐 실행을 버린다. 엔진이 적은 결과는 그대로 두고, 읽는 쪽이 이것을 앞에 둔다.
    /// </summary>
    public static void WriteChanged(string results, string session, Guid build, string id, string stub, int round, string file) => Save(results, session, id, ResultFormat.ResultSuffix, writer =>
    {
        writer.WriteString("build", build.ToString("D"));
        writer.WriteString("run", Guid.NewGuid().ToString("D"));
        writer.WriteString("session", session);
        writer.WriteString("stub", stub);
        if (round != 0) writer.WriteNumber("round", round);
        writer.WriteString("id", id);
        writer.WriteString("outcome", "failed");
        writer.WriteString("changed", file);
    });

    /// <summary>견주는 실행에서 시작하지도 못한 property. 끝나지 않은 것으로 읽힌다.</summary>
    public static void WriteMissing(string results, string session, Guid build, string id, string stub, int round) => Save(results, session, id, ResultFormat.ResultSuffix, writer =>
    {
        writer.WriteString("build", build.ToString("D"));
        writer.WriteString("run", Guid.NewGuid().ToString("D"));
        writer.WriteString("session", session);
        writer.WriteString("stub", stub);
        if (round != 0) writer.WriteNumber("round", round);
        writer.WriteString("id", id);
        writer.WriteString("outcome", "started");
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
