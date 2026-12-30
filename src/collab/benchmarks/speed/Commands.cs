using System.Diagnostics;
using System.IO.Compression;
using System.Xml.Linq;

namespace Proofmark.Benchmarks.Speed;

/// <summary>명령을 부르는 방법. 켜지는 데 드는 시간이 방법마다 다르므로, 같은 방법으로 부른 것끼리만 견준다.</summary>
internal static class Calls
{
    /// <summary>
    /// installed는 dotnet tool install --tool-path로 임시 폴더에 설치한 명령이다. 전역으로 설치한 것과 같은 파일이 놓인다. dotnet은 로컬 도구 목록으로 설치하고 <c>dotnet proofmark</c>로
    /// 부르는 것이다. direct는 설치한 DLL이나 실행 파일을 바로 부르는 것으로, 시간이 어디에서 드는지 가를 때만 보는 참고 값이다.
    /// </summary>
    public const string Installed = "installed", Dotnet = "dotnet", Direct = "direct";

    public static readonly string[] All = [Installed, Dotnet, Direct];
}

/// <summary>
/// 설치한 명령 하나. 사용자가 설치하는 길 그대로 dotnet pack으로 만든 패키지를 dotnet tool로 설치한다. <paramref name="Folder"/>는 장비가 만든 폴더다. 패키지, 설치한 도구, .NET CLI의 홈,
/// NuGet 캐시, 엔진의 DLL을 명령마다 따로 두므로, 판의 이름이 같은 두 명령이 섞이지 않고 이 컴퓨터의 전역 도구와 설정은 그대로다.
/// </summary>
/// <param name="Commit">패키지에 적힌 커밋. 패키지에 없으면 null이다.</param>
/// <param name="Changed">소스 폴더에 커밋하지 않은 고침이 있었나.</param>
/// <param name="Ways">부르는 방법마다 하나.</param>
internal sealed record Command(string Name, string Folder, string Version, string? Commit, bool Changed, IReadOnlyList<Call> Ways)
{
    const string Package = "Proofmark.Cli", Tool = "proofmark";

    /// <summary>앱이 참조하는 엔진. 소스 폴더에서의 자리다. 도구를 패키지로 만들 때 함께 Release로 빌드된다.</summary>
    static readonly string[] EngineFiles =
    [
        "src/engine/src/bin/Release/net11.0/Proofmark.dll",
        "src/engine/gen/bin/Release/netstandard2.0/Proofmark.Generators.dll",
        "src/engine/src/build/Proofmark.targets",
    ];

    public string Engine => Path.Combine(Folder, "engine");

    /// <summary><paramref name="source"/>는 Proofmark의 소스 폴더다. 거기서 Release로 빌드하므로, 재는 것은 늘 지금의 소스다.</summary>
    public static Command Install(string name, string source, string folder, IReadOnlyList<string> calls, Family family)
    {
        var project = Path.Combine(source, "src", "collab", "src", Package + ".csproj");
        if (!File.Exists(project)) throw new UsageException($"--command {name}: there is no src/collab/src/{Package}.csproj in {source}");
        var packages = Directory.CreateDirectory(Path.Combine(folder, "packages")).FullName;
        var temp = Directory.CreateDirectory(Path.Combine(folder, "tmp")).FullName;
        var tool = Path.Combine(folder, "tool");
        var servers = Path.GetFileName(Path.GetDirectoryName(folder)) + "-" + name;
        object setup = new();
        family.Turn(setup);
        void Dotnet(string step, string at, IReadOnlyDictionary<string, string?> environment, params string[] arguments)
        {
            Console.Error.WriteLine($"speed: {name}: {step}");
            Clock.Run(new("setup", "dotnet"), arguments, at, environment, Path.Combine(folder, step.Replace(' ', '-'))).Succeeded($"{name}: {step}");
        }

        try
        {
            // 소스 폴더의 빌드는 평소의 NuGet 캐시와 홈으로 한다. 장비의 임시 캐시로 복원하면, 그 폴더가 사라진 뒤 소스 폴더의 다음 빌드가 깨진다.
            Dotnet("dotnet pack", source, Surroundings.OwnServers(servers), "pack", project, "-c", "Release", "-o", packages);
            var (version, commit) = Read(packages);
            foreach (var file in EngineFiles) Copy(Path.Combine(source, file), Path.Combine(folder, "engine"));

            var settings = Path.Combine(folder, "tool.config");
            File.WriteAllText(settings, $"""<configuration><packageSources><clear /><add key="{name}" value="{packages}" /></packageSources></configuration>""" + "\n");
            var environment = Surroundings.Of(folder, temp, servers);
            Dotnet("dotnet tool install", folder, environment, "tool", "install", Package, "--version", version, "--tool-path", tool, "--configfile", settings);
            if (calls.Contains(Calls.Dotnet))
            {
                // 앱보다 위에 있는 폴더의 목록이다. 앱의 글자는 그대로다. 사용자의 목록과 같은 모양이다(dotnet new tool-manifest, dotnet tool install).
                File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(folder, ".config")).FullName, "dotnet-tools.json"), $$"""
                    {
                      "version": 1,
                      "isRoot": true,
                      "tools": {
                        "{{Package.ToLowerInvariant()}}": { "version": "{{version}}", "commands": ["{{Tool}}"], "rollForward": false }
                      }
                    }

                    """);
                Dotnet("dotnet tool restore", folder, environment, "tool", "restore", "--configfile", settings);
            }

            return new(name, folder, version, commit, Changes(source), [.. calls.Select(call => call switch
            {
                Calls.Installed => new Call(call, Shim(name, tool)),
                Calls.Dotnet => new(call, "dotnet", Tool),
                _ => Entry(name, call, tool),
            })]);
        }
        finally
        {
            family.End(setup);
        }
    }

    /// <summary>설치가 놓은 얇은 실행 파일. 이름은 SDK와 도구의 종류가 정한다.</summary>
    static string Shim(string name, string tool) =>
        ((string[])[Tool + ".exe", Tool + ".cmd", Tool]).Select(file => Path.Combine(tool, file)).FirstOrDefault(File.Exists)
            ?? throw new NotMeasuredException($"{name}: dotnet tool install left no {Tool} command.");

    /// <summary>얇은 실행 파일이 부르는 것. 패키지의 DotnetToolSettings.xml이 이름과 종류(dotnet으로 돌리는 DLL인지, 스스로 도는 실행 파일인지)를 적는다.</summary>
    static Call Entry(string name, string call, string tool)
    {
        foreach (var file in Directory.EnumerateFiles(tool, "DotnetToolSettings.xml", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }))
            if (XDocument.Load(file).Descendants("Command").FirstOrDefault(c => c.Attribute("EntryPoint") is not null) is { } command
                && Path.Combine(Path.GetDirectoryName(file)!, command.Attribute("EntryPoint")!.Value) is var entry && File.Exists(entry))
                return command.Attribute("Runner")?.Value == "dotnet" ? new(call, "dotnet", entry) : new(call, entry);
        throw new NotMeasuredException($"{name}: the installed tool does not say which file it runs.");
    }

    /// <summary>방금 만든 패키지에 적힌 판과 커밋. 폴더의 상태가 아니라 재는 그 패키지에서 읽는다.</summary>
    static (string Version, string? Commit) Read(string packages)
    {
        var file = Directory.GetFiles(packages, Package + ".*.nupkg") is [var only] ? only : throw new NotMeasuredException($"dotnet pack did not make one {Package} package.");
        using var package = ZipFile.OpenRead(file);
        using var stream = package.Entries.Single(e => e.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase)).Open();
        var nuspec = XDocument.Load(stream).Descendants().ToLookup(e => e.Name.LocalName);
        return (nuspec["version"].First().Value, nuspec["repository"].FirstOrDefault()?.Attribute("commit")?.Value);
    }

    static bool Changes(string source)
    {
        using var git = Process.Start(new ProcessStartInfo("git", ["status", "--porcelain"]) { WorkingDirectory = source, RedirectStandardOutput = true, UseShellExecute = false })!;
        var changes = git.StandardOutput.ReadToEnd();
        git.WaitForExit();
        return changes.Trim().Length > 0;
    }

    static void Copy(string file, string folder)
    {
        if (!File.Exists(file)) throw new NotMeasuredException($"there is no {file}.");
        File.Copy(file, Path.Combine(Directory.CreateDirectory(folder).FullName, Path.GetFileName(file)));
    }
}

/// <summary>
/// 명령이 앱과 그 임시 폴더 밖에 둔 파일을 찾는다. 있으면 first가 처음이 아닐 수 있다. 명령을 설치한 폴더는 안까지 모두 보고, 사용자의 폴더는 이름에 proofmark가 든 것만 맨 위에서 본다.
/// 다른 이름으로 사용자의 폴더에 둔 것은 찾지 못한다.
/// </summary>
internal static class Outside
{
    static readonly EnumerationOptions Everything = new() { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = true };

    /// <summary>지금 있는 것과 그 고친 시각. 이름은 이 컴퓨터의 경로가 아니라 어느 폴더의 것인지로 적는다.</summary>
    public static HashSet<(string Name, DateTime Changed)> Look(IEnumerable<Command> commands)
    {
        HashSet<(string, DateTime)> found = [];
        foreach (var command in commands)
            foreach (var place in (string[])["tool", "nuget/proofmark.cli", "home"])
                if (Path.Combine(command.Folder, place) is var folder && Directory.Exists(folder))
                    foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", Everything))
                        if (place != "home" || file.FullName[folder.Length..].Contains(Name, StringComparison.OrdinalIgnoreCase))
                            found.Add(($"{command.Name}/{place}/{Path.GetRelativePath(folder, file.FullName).Replace('\\', '/')}", file.LastWriteTimeUtc));

        foreach (var (name, folder) in Shared)
            if (Directory.Exists(folder))
                foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos("*" + Name + "*", new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive, AttributesToSkip = 0, IgnoreInaccessible = true }))
                    found.Add(($"{name}/{entry.Name}", entry.LastWriteTimeUtc));
        return found;
    }

    const string Name = "proofmark";

    static readonly (string Name, string Folder)[] Shared =
    [
        .. ((Environment.SpecialFolder[])[Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData])
            .Select(folder => (folder.ToString(), Environment.GetFolderPath(folder))),
        .. OperatingSystem.IsWindows() ? ((string, string)[])[] : [("/tmp", "/tmp"), ("/var/tmp", "/var/tmp"), ("/dev/shm", "/dev/shm"), ("cache", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache"))],
    ];
}
