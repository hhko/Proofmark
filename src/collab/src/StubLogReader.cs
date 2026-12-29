using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>stub 실행이 이어 적은 결과 한 줄(줄바꿈은 뺀다)과, 그것이 있던 파일의 이름.</summary>
internal sealed record StubRow(string File, byte[] Line, PropertyOutcome Outcome);

/// <summary>
/// stub 실행의 프로세스 하나가 이어 적은 결과(<see cref="ResultFormat.StubResultsSuffix"/>)를 읽는다. property마다 마지막 줄이 결과다. 파일이 줄바꿈으로 끝나지 않으면 적는 도중에 죽은 것이다. 잘린
/// 줄이 어느 property의 것인지 모르므로 앞의 온전한 줄도 세지 않는다.
/// </summary>
internal static class StubLogReader
{
    /// <summary>줄바꿈까지 있는 줄을 읽지 못하면 파일을 믿지 않고 던진다.</summary>
    public static IReadOnlyCollection<StubRow> Read(string path)
    {
        Dictionary<(Guid Build, Guid Run, string Id), StubRow> last = [];
        ReadOnlyMemory<byte> rest;
        using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            var bytes = new byte[file.Length];
            rest = bytes.AsMemory(0, file.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false));
        }

        while (rest.Span.IndexOf((byte)'\n') is >= 0 and var end)
        {
            using var line = JsonDocument.Parse(rest[..end]);
            var outcome = Report.ReadOutcome(line.RootElement);
            if (outcome.Stub is null) throw new InvalidDataException("a line does not name its stub");
            last[(outcome.Build, outcome.Run, outcome.Id)] = new(Path.GetFileName(path), rest[..end].ToArray(), outcome);
            rest = rest[(end + 1)..];
        }

        return rest.IsEmpty ? last.Values : [];
    }
}
