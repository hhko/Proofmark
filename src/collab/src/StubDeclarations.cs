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
    public static void Write(string results, string session, Guid build, IReadOnlyList<string> stubs)
    {
        var folder = Path.GetFullPath(results);
        Directory.CreateDirectory(folder);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("format", ResultFormat.Format);
            writer.WriteString("build", build.ToString("D"));
            writer.WriteString("session", session);
            writer.WriteStartArray("stubs");
            foreach (var stub in stubs.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)) writer.WriteStringValue(stub);
            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        var number = 1;
        string Name() => Path.Combine(folder, ResultFormat.FileName(build.ToString("D"), session, number, ResultFormat.StubsSuffix));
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
