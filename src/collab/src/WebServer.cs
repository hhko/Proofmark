using System.Text;
using System.Text.Json.Nodes;

namespace Proofmark.Cli;

/// <summary>
/// ASP.NET Core의 공유 프레임워크 가운데 스스로 바깥을 바꾸는 것: 포트를 여는 서버, 사용자 폴더에 두는 데이터 보호의 키, Windows 이벤트 로그. 공유 프레임워크는 감싸지 않으므로 거기서 하는 일은 보이지 않는다. 그래서 그 어셈블리만 감싸 사본에 두고, .NET이 공유 프레임워크의 것보다
/// 먼저 고르게 deps.json에 더 높은 판으로 적는다. 나머지는 그대로 둔다: 감싼 어셈블리는 미리 컴파일된 코드를 잃어 느리게 시작한다.
/// </summary>
internal static class WebServer
{
    static readonly string[] Names = ["Microsoft.AspNetCore.Server.Kestrel.Transport.Sockets", "Microsoft.AspNetCore.Server.Kestrel.Transport.NamedPipes", "Microsoft.AspNetCore.Server.Kestrel.Transport.Quic", "Microsoft.AspNetCore.Server.HttpSys", "Microsoft.AspNetCore.DataProtection", EventLog];

    /// <summary>Windows 이벤트 로그에 적는 기록기.</summary>
    const string EventLog = "Microsoft.Extensions.Logging.EventLog";

    public static bool IsEventLog(string file) => Path.GetFileNameWithoutExtension(file).Equals(EventLog, StringComparison.OrdinalIgnoreCase);

    /// <summary>이 CLI가 도는 .NET과 같은 판의 ASP.NET Core. 없으면 null이다.</summary>
    public static string? Folder { get; } = Path.TrimEndingDirectorySeparator(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory()) is { } here && Path.Combine(here, "..", "..", "Microsoft.AspNetCore.App", Path.GetFileName(here)) is var folder && Directory.Exists(folder) ? Path.GetFullPath(folder) : null;

    public static bool IsKnown => Folder is not null;

    public static List<(string Name, string From, byte[] Image)> Of(TestHost host)
    {
        List<(string Name, string From, byte[] Image)> files = [];
        if (Folder is null) return files;
        var deps = Path.Combine(host.Folder, host.App + ".deps.json");
        var root = JsonNode.Parse(File.ReadAllBytes(deps))!;
        JsonObject assets = [];
        foreach (var name in Names)
        {
            var from = Path.Combine(Folder, name + ".dll");
            if (!File.Exists(from)) continue;
            var wrapped = DiskProbe.Wrap(File.ReadAllBytes(from), definitions: new([.. Definitions.Shared]));
            files.Add((name + ".dll", from, name == EventLog ? DiskProbe.Quiet(wrapped) : wrapped));
            assets[name + ".dll"] = new JsonObject { ["assemblyVersion"] = System.Reflection.AssemblyName.GetAssemblyName(from).Version!.ToString(), ["fileVersion"] = "65535.0.0.0" };
        }

        foreach (var (_, target) in root["targets"]!.AsObject()) target!["proofmark.web/1.0.0"] = new JsonObject { ["runtime"] = assets.DeepClone() }; // glossary-ignore: deps.json의 키
        root["libraries"]!["proofmark.web/1.0.0"] = new JsonObject { ["type"] = "reference", ["serviceable"] = false, ["sha512"] = "" };
        files.Add((Path.GetFileName(deps), deps, Encoding.UTF8.GetBytes(root.ToJsonString())));
        return files;
    }
}
