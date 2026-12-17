using System.Buffers;
using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>red 기록 하나를 읽은 결과. 없으면 Absent, 믿을 수 없으면 Problem에 까닭이 있다.</summary>
internal sealed record RedRecord(bool Absent, string? Problem, string? CodeHash, bool Retrofit)
{
    public static RedRecord None { get; } = new(true, null, null, false);

    public bool Valid => !Absent && Problem is null;
}

/// <summary>
/// 테스트 프로젝트의 red 기록(`ADR draft-evidence-record`, 형식은 <see cref="ResultFormat"/>). property마다 파일 하나이고, 열쇠는 property ID다.
/// 파일 이름은 ID에서 정하므로 다른 파일은 읽지 않는다. 기록은 format, 파일 이름의 ID와 같은 id, 비지 않은 codeHash와 replay가 있어야 믿는다.
/// 망가진 기록(잘림, 빔, 병합 충돌, 모르는 형식, 필드 빠짐, 다른 ID)은 아무것도 증명하지 않고, 읽는 쪽이 그 파일 이름을 알린다.
/// 쓰기는 임시 파일에 쓴 뒤 바꿔 넣으므로, 동시에 쓰는 report가 여럿이어도 읽을 수 있는 기록 하나가 남는다.
/// </summary>
internal sealed class RedRecords(string folder)
{
    /// <summary>다른 프로세스가 같은 파일을 바꿔 넣는 중이면 다시 해 보는 횟수와 간격(밀리초). 값은 가설이다(결과 파일과 같다).</summary>
    const int Attempts = 50;
    const int RetryDelay = 10;

    public string Folder { get; } = folder;

    public string FileOf(string id) => Path.Combine(Folder, ResultFormat.Stem(id) + ResultFormat.RedSuffix);

    public RedRecord Read(string id)
    {
        var file = FileOf(id);
        byte[] bytes;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                bytes = File.ReadAllBytes(file);
                break;
            }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
            {
                return RedRecord.None;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (attempt >= Attempts) return Damaged(error.Message);
                Thread.Sleep(RetryDelay);
            }
        }

        try
        {
            using var document = JsonDocument.Parse(bytes);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return Damaged("it is not a JSON object");
            if (!root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.Number || !format.TryGetInt32(out var version) || version != ResultFormat.RedFormat)
                return Damaged($"it has an unknown format; this Proofmark reads format {ResultFormat.RedFormat}");
            if (Text(root, "id") != id) return Damaged("it holds the ID of another property");
            if (Text(root, "codeHash") is not { Length: > 0 } codeHash) return Damaged("it holds no code hash");
            if (Text(root, "replay") is not { Length: > 0 }) return Damaged("it holds no replay token");
            var retrofit = false;
            if (root.TryGetProperty("retrofit", out var flag))
            {
                if (flag.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return Damaged("retrofit is not true or false");
                retrofit = flag.GetBoolean();
            }

            return new(false, null, codeHash, retrofit);
        }
        catch (JsonException error)
        {
            return Damaged(error.Message);
        }
    }

    /// <summary>property 하나의 red 기록을 쓴다. 폴더가 없으면 만든다.</summary>
    public void Write(string id, string codeHash, string replay, bool retrofit)
    {
        Directory.CreateDirectory(Folder);
        var path = FileOf(id);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, Bytes(id, codeHash, replay, retrofit));
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    File.Move(temporary, path, overwrite: true);
                    return;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException && attempt < Attempts)
                {
                    Thread.Sleep(RetryDelay);
                }
            }
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    /// <summary>기록의 바이트: 두 칸 들여쓰기, LF만, 줄바꿈 하나로 끝, BOM 없음. 필드 순서는 format, id, codeHash, replay, retrofit. 머신, 시각, 경로가 없다.</summary>
    static byte[] Bytes(string id, string codeHash, string replay, bool retrofit)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("format", ResultFormat.RedFormat);
            writer.WriteString("id", id);
            writer.WriteString("codeHash", codeHash);
            writer.WriteString("replay", replay);
            if (retrofit) writer.WriteBoolean("retrofit", true);
            writer.WriteEndObject();
        }

        return [.. buffer.WrittenSpan, (byte)'\n'];
    }

    static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    static RedRecord Damaged(string problem) => new(false, problem, null, false);
}
