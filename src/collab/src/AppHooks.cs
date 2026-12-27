using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Proofmark.Cli;

/// <summary>
/// 앱이 스스로 정한 시작 훅(DOTNET_STARTUP_HOOKS와 runtimeconfig의 STARTUP_HOOKS). .NET이 Main보다 먼저 부르는 앱의 코드이므로 다른 코드처럼 감싸고 지켜본다. 출력 폴더 밖의 것은
/// 감싸서 사본 안에 두고(<see cref="Files"/>) 목록의 경로를 바꾼다. 우리 훅이 늘 그 앞이다(<see cref="StartupHook"/>).
/// <list type="bullet">
/// <item>훅이 참조하고 같은 폴더에 있는 어셈블리도 함께 둔다. 훅은 대개 제 자리(Assembly.Location) 옆에서 그것을 찾는다. 다른 방법으로 찾는 것은 사본 밖에서 불러오므로 엔진이 끝낸다.</item>
/// <item>사본에서 돌지 못하거나 바깥에 닿으려는 훅이 앱 전체의 증명을 막지 않게, 밖의 훅은 빼고 돌릴 수 있다(<see cref="WithoutOutside"/>). 훅에 기대는 property는 견주는 실행에서 걸린다.</item>
/// </list>
/// </summary>
internal sealed class AppHooks
{
    /// <summary>훅을 둘, 사본 안의 폴더.</summary>
    const string Place = "proofmark-stub-hooks";

    const string Property = "STARTUP_HOOKS";

    static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    readonly TestHost host;

    /// <summary>.NET이 읽을 순서대로. Inside면 Value는 사본에서 본 상대 경로이고, 아니면 적힌 그대로다. Outside는 밖에서 가져온 것이다.</summary>
    readonly List<(string Value, bool Inside, bool Outside)> entries = [];

    AppHooks(TestHost host) => this.host = host;

    /// <summary>사본에 더할 어셈블리: 사본에서 본 경로와 원래 자리.</summary>
    public List<(string Name, string From)> Files { get; } = [];

    /// <summary>훅의 목록을 뺀 설정 파일들. 설정에 적힌 훅은 환경 변수의 것 뒤로 옮긴다. 훅이 적힌 것만 있다.</summary>
    public List<(string Name, byte[] Bytes)> Configs { get; } = [];

    /// <summary>출력 폴더 밖의 훅. 앱이 아니라 컴퓨터에 건 도구일 때가 많다.</summary>
    public List<string> Outside { get; } = [];

    /// <summary>앱이 시작 훅을 껐다. 사본에서는 우리 훅만 돈다.</summary>
    public bool Off { get; private set; }

    /// <summary>밖의 훅을 빼고 돌린다.</summary>
    public bool WithoutOutside { get; set; }

    /// <summary>설정 파일에 적힌 훅과, 훅을 껐는지. 읽지 못하면 null이다. .NET은 dev.json의 것을 먼저 읽고, 같은 이름이면 그것을 쓴다.</summary>
    public static (string? Hooks, bool Off)? Configured(TestHost host)
    {
        try
        {
            string? hooks = null, supported = null;
            foreach (var file in ConfigsOf(host))
            {
                using var config = JsonDocument.Parse(File.ReadAllBytes(file), Lenient);
                if (!config.RootElement.GetProperty("runtimeOptions").TryGetProperty("configProperties", out var properties)) continue;
                if (properties.TryGetProperty(Property, out var list)) hooks ??= list.ToString();
                if (properties.TryGetProperty("System.StartupHookProvider.IsSupported", out var value)) supported ??= value.ToString();
            }

            return (hooks, supported is not (null or "True" or "true"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    public static AppHooks Of(TestHost host)
    {
        AppHooks hooks = new(host);
        if (Configured(host) is not (var configured, var off)) return hooks;
        var given = host.Environment.GetValueOrDefault(StartupHook.HooksVariable);
        if (off || configured is not null) hooks.Configs.AddRange(ConfigsOf(host).Select(file => (Path.GetFileName(file), WithoutHooks(file))).Where(c => c.Item2 is not null).Select(c => (c.Item1, c.Item2!)));
        hooks.Off = off;
        if (off) return hooks;
        foreach (var entry in ((string?[])[given, configured]).OfType<string>().SelectMany(list => list.Split(Path.PathSeparator)).Where(entry => entry.Length > 0)) hooks.Add(entry);
        return hooks;
    }

    /// <summary>사본 <paramref name="folder"/>에서 돌 훅의 목록. 정한 훅이 없으면 null이다.</summary>
    public string? In(string folder) => entries.Count == 0 ? null : string.Join(Path.PathSeparator, entries.Where(e => !(WithoutOutside && e.Outside)).Select(e => e.Inside ? Path.Combine(folder, e.Value) : e.Value));

    void Add(string entry)
    {
        // 이름으로 적은 것은 앱의 목록에서 찾으므로 사본의 것이 불려 온다. 없는 파일이면 .NET이 제 말로 알린다.
        if (!Path.IsPathFullyQualified(entry) || !File.Exists(entry))
        {
            entries.Add((entry, false, false));
            return;
        }

        var file = Path.GetFullPath(entry);
        var relative = Path.GetRelativePath(host.Folder, file);
        if (!Path.IsPathRooted(relative) && relative.Split(Path.DirectorySeparatorChar)[0] != "..")
        {
            entries.Add((relative, true, false));
            return;
        }

        var place = Path.Combine(Place, entries.Count.ToString(CultureInfo.InvariantCulture));
        entries.Add((Path.Combine(place, Path.GetFileName(file)), true, true));
        Outside.Add(file);
        var from = Path.GetDirectoryName(file)!;
        HashSet<string> seen = [with(StringComparer.OrdinalIgnoreCase), file];
        for (Queue<string> left = new([file]); left.TryDequeue(out var next);)
        {
            Files.Add((Path.Combine(place, Path.GetFileName(next)), next));
            foreach (var name in References(next))
                if (Path.Combine(from, name + ".dll") is var beside && File.Exists(beside) && seen.Add(beside)) left.Enqueue(beside);
        }
    }

    static List<string> References(string file)
    {
        using var pe = new PEReader(File.OpenRead(file));
        if (!pe.HasMetadata) return [];
        var reader = pe.GetMetadataReader();
        return [.. reader.AssemblyReferences.Select(r => reader.GetString(reader.GetAssemblyReference(r).Name)).Where(name => name.IndexOfAny(['/', '\\', ':']) < 0)];
    }

    /// <summary>훅이 적혀 있지 않으면 null이다.</summary>
    static byte[]? WithoutHooks(string file)
    {
        var config = JsonNode.Parse(File.ReadAllBytes(file), documentOptions: Lenient)!;
        var properties = config["runtimeOptions"]?["configProperties"]?.AsObject();
        return properties?.Remove(Property) == true | properties?.Remove("System.StartupHookProvider.IsSupported") == true ? Encoding.UTF8.GetBytes(config.ToJsonString()) : null;
    }

    static List<string> ConfigsOf(TestHost host)
    {
        var (dev, config) = (Path.Combine(host.Folder, host.App + ".runtimeconfig.dev.json"), Path.Combine(host.Folder, host.App + ".runtimeconfig.json"));
        return File.Exists(dev) ? [dev, config] : [config];
    }
}
