using System.Reflection.Metadata;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>
/// 어셈블리마다 정말 실리는 파일(#362). 패키지가 운영체제마다 다른 어셈블리를 실으면 출력 폴더에 바로 놓인 것은 아무 데서도 실리지 않는 자리 표시일 수 있고, 앱은 deps.json이 가리키는 것을 싣는다.
/// </summary>
internal sealed partial class ClosedCode
{
    /// <summary>.NET의 호스트가 패키지의 파일을 고를 때 차례로 맞춰 보는 운영체제의 이름(.NET 11.0.1의 deps_format.cpp). 앱은 이 CLI와 같은 .NET에서 돈다.</summary>
    static readonly string[] Systems = SystemsOf(RuntimeInformation.RuntimeIdentifier, RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant());

    /// <summary>deps.json마다, 거기 적힌 어셈블리의 이름과 이 컴퓨터에서 실리는 파일(<see cref="Placed"/>).</summary>
    readonly Dictionary<string, Dictionary<string, string?>?> placed = [with(StringComparer.Ordinal)];

    static string[] SystemsOf(string identifier, string at)
    {
        // 배포판이 스스로 빌드한 .NET은 linux 앞에 제 이름을 먼저 찾는다.
        string[] names = OperatingSystem.IsWindows() ? ["win"] : OperatingSystem.IsMacOS() ? ["osx", "unix"] : [identifier.EndsWith("-" + at, StringComparison.Ordinal) ? identifier[..^(at.Length + 1)] : identifier, "linux", "unix"];
        return [identifier, .. names.SelectMany(name => (string[])[name + "-" + at, name]), "any"];
    }

    /// <summary>이 이름의 어셈블리로 실리는 파일. 없거나 어느 것인지 모르면 null이다.</summary>
    string? FileOf(string name)
    {
        foreach (var folder in folders)
        {
            string? found = null;
            // 폴더에는 앱이 참조한 실행 파일(제품)의 deps.json도 함께 놓인다. 앱이 뜰 때 읽는 것이 아니다.
            foreach (var app in own.Where(app => !products.Contains(app)))
            {
                var deps = Path.Combine(folder, app + ".deps.json");
                if (!placed.TryGetValue(deps, out var files)) placed[deps] = files = Placed(folder, deps);
                if (files is null) return null;
                if (!files.TryGetValue(name, out var file)) continue;
                if (!File.Exists(file) || (found is not null && found != file)) return null;
                found = file;
            }

            if (found is not null) return found;
            if (Path.Combine(folder, name + ".dll") is var beside && File.Exists(beside)) return beside;
        }

        return null;
    }

    /// <summary>
    /// deps.json이 다른 파일을 가리키는데도 출력 폴더에 바로 놓인 같은 이름의 것. 테스트 도구로 돌리면 앞의 것이 실리고, 새 프로세스에서 property만 부르면 폴더의 것이 실린다. 내용이 같으면 null이다.
    /// </summary>
    byte[]? BesideOf(string name, string file, byte[] image) =>
        folders.Select(folder => Path.Combine(folder, name + ".dll")).FirstOrDefault(File.Exists) is { } beside && beside != file && File.ReadAllBytes(beside) is var other && !other.AsSpan().SequenceEqual(image) ? other : null;

    /// <summary>
    /// 어느 쪽이 실릴지 모르는 두 파일은 둘 다 닫혀야 한다. 형식이나 메서드 하나에 닿으면 바로 놓인 파일에서 이름이 같은 것에도 닿은 것으로 본다. 거기 없으면 부르는 순간 예외라 도는 코드가 없다.
    /// </summary>
    static void AddBeside(Node node, Code beside, List<Node> next)
    {
        var reader = node.Code.Reader;
        var method = node.Handle.Kind == HandleKind.MethodDefinition ? reader.GetMethodDefinition((MethodDefinitionHandle)node.Handle) : default(MethodDefinition?);
        if (!beside.Types.TryGetValue(NameOf(reader, method?.GetDeclaringType() ?? (TypeDefinitionHandle)node.Handle), out var type)) return;
        if (method is not { } one) next.Add(new(beside, type, node.IsBlank));
        else next.AddRange(beside.Reader.GetTypeDefinition(type).GetMethods().Where(other => beside.Reader.StringComparer.Equals(beside.Reader.GetMethodDefinition(other).Name, reader.GetString(one.Name))).Select(other => new Node(beside, other)));
    }

    /// <summary>
    /// 운영체제마다 다른 어셈블리가 있는 앱에서 이름마다 실리는 파일. 어느 것인지 모르면 파일이 null이고, 글을 읽지 못하면 모두 모르는 것이라 null을 돌려준다. 그런 앱이 아니면 비어 있고, 폴더에 바로 놓인 것이 실린다.
    /// </summary>
    static Dictionary<string, string?>? Placed(string folder, string deps)
    {
        Dictionary<string, string?> found = [with(StringComparer.OrdinalIgnoreCase)];
        if (!File.Exists(deps) || File.ReadAllBytes(deps) is var text && !IsApart(text)) return found;
        try
        {
            using var document = JsonDocument.Parse(text);
            var target = document.RootElement.GetProperty("runtimeTarget");
            foreach (var package in document.RootElement.GetProperty("targets").GetProperty((target.ValueKind == JsonValueKind.String ? target : target.GetProperty("name")).GetString()!).EnumerateObject()) Ship(package.Value);
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or ArgumentException)
        {
            return null;
        }

        return found;

        // 네이티브 파일만 운영체제마다 다른 앱은 흔하다(덮인 정도를 재는 패키지). 그런 앱의 글은 풀지 않는다.
        static bool IsApart(ReadOnlySpan<byte> text)
        {
            var key = "\"assetType\""u8;
            for (var at = text.IndexOf(key); at >= 0; at = text.IndexOf(key))
            {
                text = text[(at + key.Length)..].TrimStart(" \t\r\n:"u8);
                if (!text.StartsWith("\"native\""u8)) return true;
            }

            return false;
        }

        // 패키지 하나가 이 컴퓨터에서 싣는 어셈블리들. 이 운영체제의 것이 따로 있으면 그것이 보통 것을 모두 대신한다.
        void Ship(JsonElement package)
        {
            const string Code = "runtime"; // glossary-ignore: deps.json의 키
            Dictionary<string, List<string>> apart = [with(StringComparer.Ordinal)];
            if (package.TryGetProperty("runtimeTargets", out var all))
                foreach (var asset in all.EnumerateObject())
                    if (string.Equals(asset.Value.GetProperty("assetType").GetString(), Code, StringComparison.OrdinalIgnoreCase) && asset.Value.GetProperty("rid").GetString() is { } system)
                        (apart.TryGetValue(system, out var some) ? some : apart[system] = []).Add(PathOf(asset, asset.Name));
            if (Systems.FirstOrDefault(apart.ContainsKey) is { } nearest) apart[nearest].ForEach(Add);
            else if (package.TryGetProperty(Code, out var usual))
                foreach (var asset in usual.EnumerateObject()) Add(PathOf(asset, Path.GetFileName(asset.Name)));
        }

        // 글이 아니거나 빈 글이면 호스트도 없는 것으로 본다.
        static string PathOf(JsonProperty asset, string usual) => asset.Value.TryGetProperty("localPath", out var at) && at.ValueKind == JsonValueKind.String && at.GetString() is { Length: > 0 } path ? path : usual;

        void Add(string path)
        {
            if (!path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) return;
            var (name, file) = (Path.GetFileNameWithoutExtension(path), Path.GetFullPath(Path.Combine(folder, path)));
            // 다른 파일 둘이 같은 이름이면 호스트는 판이 높은 것을 싣는다. 여기서는 견주지 않고 모르는 것으로 둔다.
            found[name] = found.TryGetValue(name, out var other) && other != file ? null : file;
        }
    }
}
