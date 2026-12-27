using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>
/// stub 실행의 프로세스 하나가 이어 적은 결과(<see cref="ResultFormat.StubResultsSuffix"/>)를 읽는다. 다시 부르면 늘어난 부분만 읽는다. 파일이 줄바꿈으로 끝나지
/// 않으면 적는 도중에 죽은 것이다. 잘린 줄이 어느 property의 것인지 모르므로 앞의 온전한 줄도 세지 않는다. 줄바꿈까지 있는 줄을 읽지 못하면 파일을 믿지 않는다.
/// </summary>
internal sealed class StubLogReader(string path)
{
    readonly Dictionary<(Guid Build, Guid Run, string Id), PropertyOutcome> last = [];
    long read;
    bool cut;

    /// <summary>property마다 마지막 줄. 줄바꿈으로 끝나지 않은 파일이면 비어 있다.</summary>
    public IReadOnlyCollection<PropertyOutcome> Outcomes => cut ? [] : last.Values;

    /// <summary>늘어난 부분을 읽는다. 읽지 못하면 파일 이름을 대는 까닭을 돌려준다.</summary>
    public string? Read()
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length < read) throw new InvalidDataException("the file became shorter while the command ran");
            file.Position = read;
            var bytes = new byte[file.Length - read];
            var rest = bytes.AsMemory(0, file.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false));
            while (rest.Span.IndexOf((byte)'\n') is >= 0 and var end)
            {
                using var line = JsonDocument.Parse(rest[..end]);
                var outcome = Report.ReadOutcome(line.RootElement);
                if (outcome.Stub is null) throw new InvalidDataException("a line does not name its stub");
                last[(outcome.Build, outcome.Run, outcome.Id)] = outcome;
                rest = rest[(end + 1)..];
                read += end + 1;
            }

            cut = rest.Length > 0;
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            return $"cannot read {Path.GetFileName(path)}: {error.Message}";
        }
    }
}

/// <summary>
/// 한 명령이 stub을 돌리는 동안 이미 읽은 결과. 구현 실행은 끝났고 CLI는 있는 파일을 고치지 않으므로 다시 읽지 않는다. 그래도 바뀌었으면 마지막 판정이
/// 새로 읽어 안다.
/// </summary>
internal sealed class ReadResults(string folder)
{
    readonly Dictionary<string, PropertyOutcome> outcomes = [with(StringComparer.Ordinal)];
    readonly Dictionary<string, StubLogReader> logs = [with(StringComparer.Ordinal)];

    /// <summary>마지막으로 읽을 때 읽지 못한 파일과 그 까닭. 다른 호스트가 막 만드는 중이면 곧 읽힌다.</summary>
    public Dictionary<string, string> Unread { get; } = [with(StringComparer.Ordinal)];

    /// <summary>지운 파일. 같은 이름으로 다시 생기면 처음부터 읽는다.</summary>
    public void Forget(string name)
    {
        outcomes.Remove(name);
        logs.Remove(name);
    }

    public PropertyOutcome? Known(string name) => outcomes.GetValueOrDefault(name);

    public void Keep(string name, PropertyOutcome outcome) => outcomes[name] = outcome;

    public StubLogReader LogOf(string name) => logs.TryGetValue(name, out var log) ? log : logs[name] = new(Path.Combine(folder, name));
}
