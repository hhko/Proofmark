using System.IO.Compression;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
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
/// --command 하나가 가리키는 코드. 폴더이면 지금의 그 폴더이고, 커밋 id나 tag이면 이 저장소의 그 커밋이다.
/// </summary>
/// <param name="Repository">커밋과 tag를 물을 저장소: 받은 폴더, 커밋으로 받았으면 이 장비의 저장소.</param>
/// <param name="Folder">코드가 있는 폴더. 커밋으로 받았으면 꺼내기 전까지 null이다.</param>
/// <param name="Commit">코드의 커밋. git에 담긴 코드가 아니면 null이다.</param>
/// <param name="Clean">코드가 그 커밋 그대로인가. 아니면 커밋 id가 그 코드를 가리키지 않는다.</param>
internal sealed record Source(string Name, string Repository, string? Folder, string? Commit, bool Clean)
{
    public const string Tool = "src/collab/src/Proofmark.Cli.csproj", Engine = "src/engine/src/Proofmark.csproj";

    /// <summary>폴더가 먼저다. 같은 이름의 가지나 tag가 있어도 눈앞의 폴더를 재지 않고 다른 코드를 재는 일이 없다.</summary>
    public static Source Of(string name, string value)
    {
        if (Directory.Exists(value))
        {
            var folder = Path.GetFullPath(value);
            foreach (var project in (string[])[Tool, Engine])
                if (!File.Exists(Path.Combine(folder, project))) throw new UsageException($"--command {name}: there is no {project} in {folder}");
            return new(name, folder, folder, Git.Head(folder, Tool), Git.IsClean(folder));
        }

        return Git.Root is { } repository && Git.Commit(repository, value) is { } commit
            ? new(name, repository, null, commit, Clean: true)
            : throw new UsageException($"--command {name}: '{value}' is neither a folder nor a commit or tag of this repository");
    }

    /// <summary>커밋으로 받았으면 그 커밋을 <paramref name="folder"/>에 꺼낸다. 옛 코드를 따로 복사해 두지 않으므로, 기준이 되는 코드는 언제나 그 커밋 자체다.</summary>
    public Source Ready(string folder)
    {
        if (Folder is not null) return this;
        Console.Error.WriteLine($"speed: {Name}: checking out {Commit}");
        Git.CheckOut(Repository, Commit!, folder);
        return this with { Folder = folder };
    }

    /// <summary>이 코드를 가리키는 커밋. 커밋하지 않은 고침이 있으면 없다. HEAD를 적으면 서로 다른 두 코드가 같은 커밋으로 보여, 코드의 차이를 기계의 흔들림이라고 하게 된다.</summary>
    public string? Named => Clean ? Commit : null;

    /// <summary>이 코드를 기록할 수 없는 까닭. 기록은 몇 달 뒤에 커밋 id만으로 같은 코드를 다시 만들 수 있어야 한다.</summary>
    public string? Unrecordable =>
        Commit is null ? $"{Name} is not in a git repository, so no commit names its code"
        : !Clean ? $"{Name} has changes that are not committed, so its commit does not name its code"
        : !Git.HasHistory(Repository) ? $"{Name} comes from a shallow clone, so its version and its nearest tag are not known (fetch the whole history with tags)"
        : null;
}

/// <summary>
/// 설치한 명령 하나. 사용자가 설치하는 길 그대로 dotnet pack으로 만든 패키지를 dotnet tool로 설치한다. <paramref name="Folder"/>는 장비가 만든 폴더다. 패키지, 설치한 도구, .NET CLI의 홈,
/// NuGet 캐시, 엔진의 DLL을 명령마다 따로 두므로, 판의 이름이 같은 두 명령이 섞이지 않고 이 컴퓨터의 전역 도구와 설정은 그대로다.
/// </summary>
/// <param name="Packages">도구의 패키지와, 앱이 참조하는 엔진의 패키지.</param>
/// <param name="Sdk">패키지를 빌드한 SDK. 소스 폴더의 global.json이 고른다.</param>
/// <param name="Ways">부르는 방법마다 하나.</param>
internal sealed record Command(string Name, string Folder, Source Source, IReadOnlyList<Package> Packages, string Sdk, IReadOnlyList<Call> Ways)
{
    public const string Configuration = "Release";

    const string Tool = "proofmark", ToolPackage = "Proofmark.Cli", EnginePackage = "Proofmark";

    /// <summary>앱이 참조하는 엔진. 엔진의 패키지 안에서의 자리다. 재는 것이 기록에 적은 그 패키지이도록 빌드 폴더가 아니라 패키지에서 꺼낸다.</summary>
    static readonly string[] EngineFiles = ["lib/net11.0/Proofmark.dll", "analyzers/dotnet/cs/Proofmark.Generators.dll", "build/Proofmark.targets"];

    public string Engine => Path.Combine(Folder, "engine");

    string PackageFolder => Path.Combine(Folder, "packages");

    public string Version => Packages.Single(p => p.Id == ToolPackage).Version;

    /// <summary>
    /// 소스에서 Release로 빌드해 설치한다. 그래서 재는 것은 늘 지금의 소스다. <paramref name="earlier"/>에 같은 커밋이 있으면 그 패키지를 그대로 쓴다. 그래야 둘의 차이가 이 기계의 흔들림뿐이다.
    /// </summary>
    public static Command Install(Source source, string folder, IReadOnlyList<string> calls, IReadOnlyList<Command> earlier, Family family)
    {
        var name = source.Name;
        var packages = Directory.CreateDirectory(Path.Combine(folder, "packages")).FullName;
        var temp = Directory.CreateDirectory(Path.Combine(folder, "tmp")).FullName;
        var tool = Path.Combine(folder, "tool");
        var servers = Path.GetFileName(Path.GetDirectoryName(folder)) + "-" + name;
        object setup = new();
        family.Turn(setup);
        Ran Dotnet(string step, string at, IReadOnlyDictionary<string, string?> environment, params string[] arguments)
        {
            Console.Error.WriteLine($"speed: {name}: {step}");
            var ran = Clock.Run(new("setup", "dotnet"), arguments, at, environment, Path.Combine(folder, step.Replace(' ', '-')));
            ran.Succeeded($"{name}: {step}");
            return ran;
        }

        try
        {
            string sdk;
            if (source.Named is { } commit && earlier.FirstOrDefault(c => c.Source.Named == commit) is { } same)
            {
                foreach (var file in Directory.GetFiles(same.PackageFolder)) File.Copy(file, Path.Combine(packages, Path.GetFileName(file)));
                sdk = same.Sdk;
            }
            else
            {
                // 소스 폴더의 빌드는 평소의 NuGet 캐시와 홈으로 한다. 장비의 임시 캐시로 복원하면, 그 폴더가 사라진 뒤 소스 폴더의 다음 빌드가 깨진다.
                source = source.Ready(Path.Combine(folder, "source"));
                var own = Surroundings.OwnServers(servers);
                sdk = Dotnet("dotnet version", source.Folder!, own, "--version").Output.Trim();
                Dotnet("dotnet pack Proofmark", source.Folder!, own, "pack", Source.Engine, "-c", Configuration, "-o", packages);
                Dotnet("dotnet pack Proofmark.Cli", source.Folder!, own, "pack", Source.Tool, "-c", Configuration, "-o", packages);
                // 만드는 동안 누가 고쳤을 수 있다.
                source = source with { Commit = Git.Head(source.Folder!, Source.Tool), Clean = Git.IsClean(source.Folder!) };
            }

            Package[] made = [.. ((string[])[ToolPackage, EnginePackage]).Select(id => Read(packages, id, source))];
            var version = made[0].Version;
            Unpack(packages, made[1], Path.Combine(folder, "engine"));

            var settings = Path.Combine(folder, "tool.config");
            File.WriteAllText(settings, $"""<configuration><packageSources><clear /><add key="{name}" value="{packages}" /></packageSources></configuration>""" + "\n");
            var environment = Surroundings.Of(folder, temp, servers);
            Dotnet("dotnet tool install", folder, environment, "tool", "install", ToolPackage, "--version", version, "--tool-path", tool, "--configfile", settings);
            if (calls.Contains(Calls.Dotnet))
            {
                // 앱보다 위에 있는 폴더의 목록이다. 앱의 글자는 그대로다. 사용자의 목록과 같은 모양이다(dotnet new tool-manifest, dotnet tool install).
                File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(folder, ".config")).FullName, "dotnet-tools.json"), $$"""
                    {
                      "version": 1,
                      "isRoot": true,
                      "tools": {
                        "{{ToolPackage.ToLowerInvariant()}}": { "version": "{{version}}", "commands": ["{{Tool}}"], "rollForward": false }
                      }
                    }

                    """);
                Dotnet("dotnet tool restore", folder, environment, "tool", "restore", "--configfile", settings);
            }

            return new(name, folder, source, made, sdk, [.. calls.Select(call => call switch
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

    /// <summary>기록에 적을 것. 저장소에서 커밋을 찾아 그 시각과 지금의 tag를 붙인다. 부른 프로그램은 이 컴퓨터의 경로가 아니라 작업 폴더에서의 자리로 적는다.</summary>
    public MeasuredCommand Measured(string argument, Personal personal, bool red)
    {
        var commit = Source.Named ?? Unknown.Text;
        return new(Name, commit, Git.Committed(Source.Repository, commit), Git.Tags(Source.Repository, commit), Git.Describe(Source.Repository, commit), Packages, Sdk, Configuration, Examples(Path.Combine(Engine, "Proofmark.dll")),
            [.. Ways.Select(way => new MeasuredCall(way.Name, personal.Hide(way.Program).Replace('\\', '/'), [.. way.First.Append(argument).Select(a => personal.Hide(a).Replace('\\', '/'))]))], red);
    }

    /// <summary>
    /// 이 엔진이 property마다 돌리는 입력의 수. 앱은 수를 정하지 않으므로 엔진에 상수로 적힌 기본값이다. 엔진을 불러오지 않고 파일에서 읽는다. 그런 상수가 하나로 정해지지 않으면 null이다.
    /// </summary>
    internal static int? Examples(string engine)
    {
        if (!File.Exists(engine)) return null;
        using PEReader file = new(File.OpenRead(engine));
        var code = file.GetMetadataReader();
        int[] found =
        [
            .. from handle in code.FieldDefinitions
               let field = code.GetFieldDefinition(handle)
               where field.Attributes.HasFlag(FieldAttributes.Literal) && code.StringComparer.Equals(field.Name, "DefaultExamples")
               let value = code.GetConstant(field.GetDefaultValue())
               where value.TypeCode == ConstantTypeCode.Int32
               select code.GetBlobReader(value.Value).ReadInt32(),
        ];
        return found is [var only] ? only : null;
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

    /// <summary>방금 만든 패키지에 적힌 판과 커밋. 폴더의 상태가 아니라 재는 그 패키지에서 읽는다. 패키지의 커밋이 소스의 커밋과 다르면 다른 코드를 재는 것이다.</summary>
    static Package Read(string packages, string id, Source source)
    {
        List<Package> found = [];
        foreach (var file in Directory.GetFiles(packages, id + ".*.nupkg"))
        {
            using var package = ZipFile.OpenRead(file);
            using var stream = package.Entries.Single(e => e.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase)).Open();
            var nuspec = XDocument.Load(stream).Descendants().ToLookup(e => e.Name.LocalName);
            if (nuspec["id"].First().Value != id) continue;
            if (source.Commit is not null && nuspec["repository"].FirstOrDefault()?.Attribute("commit")?.Value is { } commit && commit != source.Commit)
                throw new NotMeasuredException($"{source.Name}: the package {id} says it was built from {commit}, not from {source.Commit}.");
            found.Add(new(id, nuspec["version"].First().Value, Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)))));
        }

        return found is [var only] ? only : throw new NotMeasuredException($"{source.Name}: dotnet pack made {found.Count} {id} packages, not one.");
    }

    static void Unpack(string packages, Package engine, string folder)
    {
        Directory.CreateDirectory(folder);
        using var package = ZipFile.OpenRead(Path.Combine(packages, $"{engine.Id}.{engine.Version}.nupkg"));
        foreach (var file in EngineFiles)
            (package.GetEntry(file) ?? throw new NotMeasuredException($"the package {engine.Id} {engine.Version} has no {file}.")).ExtractToFile(Path.Combine(folder, Path.GetFileName(file)));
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
