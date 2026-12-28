using System.Text.Json;

namespace Proofmark;

/// <summary>
/// stub 실행에서 막은 일 하나. 엔진이 한 줄씩 적고(<see cref="ResultFormat.StubPathsVariable"/>의 셋째 파일) CLI가 읽는다. Id는 그때 돌던 property이고, 픽스처나 초기화처럼
/// 어느 property의 것도 아니면 null이다. Place는 허락하려면 적을 속성("이름=값"), Allowed는 테스트 프로젝트가 이미 적은 곳이다.
/// Shadow는 이 명령의 구현 실행이 쓴 것이라 호스트마다의 폴더로 보내면 풀리는 경로다(<see cref="StubShadow"/>). What이 비면 막은 것이 아니다: Place가
/// <see cref="ResultFormat.ShadowUsed"/>면 보낸 것에 닿았다는 뜻이고, 아니면 앞 실행의 흔적을 본 경로(링크를 풀지 않은 것)다.
/// </summary>
internal sealed record StubBlock(string? Id, string What, string? Place, bool Allowed, string? Shadow = null)
{
    public static string Line(StubBlock block)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            writer.WriteStringValue(block.Id);
            writer.WriteStringValue(block.What);
            writer.WriteStringValue(block.Place);
            writer.WriteBooleanValue(block.Allowed);
            writer.WriteStringValue(block.Shadow);
            writer.WriteEndArray();
        }

        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>줄 하나를 읽는다. 호스트가 죽어 쓰다 만 줄이면 null.</summary>
    public static StubBlock? Read(string line)
    {
        try
        {
            using var json = JsonDocument.Parse(line);
            return json.RootElement.EnumerateArray().ToArray() is [var id, var what, var place, var allowed, var shadow] ? new(id.GetString(), what.GetString()!, place.GetString(), allowed.GetBoolean(), shadow.GetString()) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
