using System.Buffers;
using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.IO.Pipes;
using System.Reflection;
using System.Text.Json;

namespace Proofmark;

/// <summary>
/// 구현 실행의 테스트 호스트가 자신을 proofmark test에 알린다(#226): 실행 파일, 인자, 작업 폴더, 출력 폴더, deps.json, 환경 변수, 이 프로세스가 불러온 property가
/// 있는 어셈블리의 빌드와 실행. CLI는 이것으로 같은 호스트를 stub 위에서 다시 띄운다. dotnet test를 다시 돌리지 않아 MSBuild의 평가와 빌드 확인을 되풀이하지 않고,
/// 사용자의 인자와 환경(launchSettings, -e)을 추측하지 않는다.
/// stub 실행에서는 첫 property를 돌리기 직전에 이어지기만 한다. CLI는 그 순간으로 호스트를 띄운 시간과 사례를 돌린 시간을 가른다.
/// 알리지 못해도 테스트는 그대로 돈다. 그러면 stub이 없어 증명되지 않을 뿐이다.
/// </summary>
internal static class HostNotice
{
    /// <summary>파이프가 받을 때까지 기다리는 한도(밀리초). 가설이다. CLI가 사라진 뒤의 고아 호스트가 오래 멈추지 않게 하려는 것이다.</summary>
    const int ConnectLimit = 10_000;

    /// <summary>한 프로세스의 어셈블리 여럿이 저마다 알리므로, 같은 호스트임을 알아보는 값.</summary>
    static readonly string Host = Guid.NewGuid().ToString("N");

    static int reached;

    /// <summary>
    /// 구현 실행이면 이 호스트를 알리고, CLI가 자료 파일을 베낄 때까지 기다린다. 사용자의 코드가 돌기 전이다. 테스트가 먼저 바꾸면, 같은 코드의 판정이 언제 베꼈는지에 따라 달라진다.
    /// 기다리는 한도는 CLI가 정한다. CLI가 사라지면 파이프가 끊겨 바로 이어 간다.
    /// </summary>
    public static void Send(PropertyOwner owner, Assembly assembly)
    {
        if (ResultFiles.Stub() is not null || Pipe() is not { } pipe) return;
        Connect(pipe, () => Bytes(owner, assembly), waits: true);
        if (Interlocked.Exchange(ref watching, 1) == 0) WatchLoads(pipe);
    }

    static int watching;

    /// <summary>
    /// 빌드 출력 밖에서 불러온 어셈블리(경로로 부르는 플러그인)를 알린다. CLI는 그것을 감싸 stub 실행의 사본에 둔다. .NET 자신의 것은 뺀다. 메모리에서 불러온 것은 경로가 없어 알리지 못한다.
    /// </summary>
    [UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = "An empty location is skipped.")]
    static void WatchLoads(string pipe)
    {
        string?[] own = [Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(typeof(object).Assembly.Location)))];
        AppDomain.CurrentDomain.AssemblyLoad += (_, e) => Tell([e.LoadedAssembly]);
        Tell(AppDomain.CurrentDomain.GetAssemblies());

        void Tell(IEnumerable<Assembly> loaded)
        {
            List<string> outside = [.. loaded.Where(a => !a.IsDynamic).Select(a => a.Location).Where(file => file.Length > 0 && !own.Any(folder => folder is { Length: > 0 } && OutsideGuard.IsIn(file, folder)))];
            if (outside.Count > 0) Connect(pipe, () => Loads(outside));
        }
    }

    static byte[] Loads(List<string> files)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("host", Host);
            writer.WriteStartArray("loaded");
            foreach (var file in files) writer.WriteStringValue(file);
            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>stub 실행이면 첫 property에 닿았다고 한 번 알린다.</summary>
    public static void ReachedProperty()
    {
        if (Pipe() is { } pipe && Interlocked.Exchange(ref reached, 1) == 0) Connect(pipe, static () => []);
    }

    static string? Pipe() => RunVariables.Get(ResultFormat.HostVariable) is { Length: > 0 } pipe ? pipe : null;

    static void Connect(string pipe, Func<byte[]> content, bool waits = false)
    {
        try
        {
            using var stream = new NamedPipeClientStream(".", pipe, waits ? PipeDirection.InOut : PipeDirection.Out, PipeOptions.CurrentUserOnly);
            OutsideGuard.Own(() => stream.Connect(ConnectLimit));
            stream.Write(content());
            if (!waits) return;
            // 알림은 한 줄이다. CLI는 할 일을 마치면 파이프를 닫는다.
            stream.WriteByte((byte)'\n');
            _ = stream.ReadByte();
        }
        catch (Exception error) when (error is IOException or TimeoutException or UnauthorizedAccessException or ArgumentException)
        {
        }
    }

    [UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = "An empty location only means that the CLI cannot start this host again.")]
    static byte[] Bytes(PropertyOwner owner, Assembly assembly)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("host", Host);
            writer.WriteNumber("stubRuns", ResultFormat.StubRunFormat);
            writer.WriteString("build", owner.Build.ToString("D"));
            writer.WriteString("run", owner.Run.ToString("D"));
            writer.WriteString("location", assembly.Location);
            writer.WriteString("process", Environment.ProcessPath ?? "");
            writer.WriteString("entry", Assembly.GetEntryAssembly()?.GetName().Name ?? "");
            // 이 뒤에 디스크에 생기거나 바뀐 것은 테스트를 돌리는 동안 바뀐 것이다(DiskTrace). 빌드는 이보다 먼저 끝났다.
            using (var self = System.Diagnostics.Process.GetCurrentProcess()) writer.WriteNumber("started", self.StartTime.ToUniversalTime().Ticks);
            writer.WriteString("directory", Environment.CurrentDirectory);
            writer.WriteString("base", AppContext.BaseDirectory);
            writer.WriteString("deps", AppContext.GetData("APP_CONTEXT_DEPS_FILES") as string ?? "");
            writer.WriteStartArray("arguments");
            foreach (var argument in Environment.GetCommandLineArgs().Skip(1)) writer.WriteStringValue(argument);
            writer.WriteEndArray();
            writer.WriteStartObject("environment");
            foreach (DictionaryEntry variable in Environment.GetEnvironmentVariables()) writer.WriteString((string)variable.Key, (string?)variable.Value ?? "");
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }
}
