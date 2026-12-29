using System.Text.Json;

// CLI는 이 파일을 링크해 제 네임스페이스로 컴파일한다(ResultFormat.cs와 같다). 쓰는 쪽은 엔진, 읽는 쪽은 CLI다.
#if PROOFMARK_CLI
namespace Proofmark.Cli;
#else
namespace Proofmark;
#endif

/// <summary>
/// stub 실행에서 막은 일 하나. 엔진이 한 줄씩 적고(<see cref="ResultFormat.StubPathsVariable"/>의 첫째 파일) CLI가 읽는다. 호스트가 결과를 남기지 못하고 끝나도 까닭을 안다. Id는 그때 돌던
/// property이고, 픽스처나 초기화처럼 어느 property의 것도 아니면 null이다. Place는 허락하려면 적을 속성("이름=값")이다.
/// What이 비면 막은 것이 아니라 PostgreSQL의 복제본에 일어난 일이다: Place가 무엇인지(<see cref="ResultFormat.CloneMade"/> 등), Database가 어느 것인지다.
/// IsStopped가 거짓이면 막은 것이 아니라, 읽으려던 것이 이 실행에 없었다(<see cref="ResultFormat.Withheld"/>).
/// </summary>
internal sealed record StubBlock(string? Id, string What, string? Place, string? Database = null, bool IsStopped = true)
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
            writer.WriteStringValue(block.Database);
            writer.WriteBooleanValue(block.IsStopped);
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
            return json.RootElement.EnumerateArray().ToArray() is [var id, var what, var place, var database, var isStopped] ? new(id.GetString(), what.GetString()!, place.GetString(), database.GetString(), isStopped.GetBoolean()) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
