using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>
/// 판정한 어셈블리가 지금의 소스에서 나왔는지 본다(#188). 옛 어셈블리를 돌리는 길(인자, 속성, 환경 변수, 수정 시각이 오래된 고침)을 나열해 막으면 새 길이 남으므로,
/// 어떻게 빌드했는지가 아니라 나온 것을 확인한다. 확인할 수 없으면 증명하지 않는다.
/// <list type="number">
/// <item>dotnet test의 빌드에 타깃 하나를 끼운다(<see cref="Targets"/>). 프로젝트마다 출력을 놓은 뒤, 컴파일러에 넘긴 소스의 목록과 참조한 프로젝트의 출력을 파일 하나
/// (빌드 기록)에 적는다. 이번에 빌드하지 않은 프로젝트에는 기록이 없다.</item>
/// <item>테스트가 끝나면 이번 세션이 불러온 어셈블리와 모든 테스트 프로젝트에서 시작해, 참조한 프로젝트를 따라가며 어셈블리마다 PDB의 소스 체크섬을 디스크의 소스와 견준다.
/// C#, VB, F# 컴파일러는 빈 파일까지 모든 소스를 PDB에 적으므로(실측), 목록에 있는데 PDB에 없으면 고쳤거나 더한 소스다. PDB에만 있으면 지운 소스다. 소스 생성기의
/// 출력은 PDB에 내용째 실려 있어 가려낸다. 체크섬이 없는 이름은 #line이 댄 것이다.</item>
/// <item>불러온 어셈블리와 출력 폴더에 복사된 제품이 확인한 그 빌드인지 MVID로 잇는다.</item>
/// </list>
/// 경로는 견주지 않는다. PathMap과 심볼릭 링크가 PDB의 경로를 바꾸기 때문이다. 파일 이름과 체크섬으로 짝짓는다.
/// 패키지나 파일로 참조한 남의 어셈블리는 보지 않는다. 소스가 이 저장소의 것이 아니다.
/// </summary>
internal sealed class ThisBuild : IDisposable
{
    /// <summary>
    /// .NET SDK가 마지막에 가져오는 파일의 목록(';'로 나눔)인 MSBuild 속성. 환경 변수로 주면 사용자와 SDK가 더한 것과 함께 남는다. 전역 속성으로 주면 SDK가 더하는
    /// 것(WPF 등)을 지운다.
    /// </summary>
    const string ImportVariable = "AfterMicrosoftNETSdkTargets";

    /// <summary>빌드 기록을 쓸 폴더. 전역 속성이라 테스트가 스스로 띄운 빌드에는 닿지 않는다. 비면 타깃은 아무것도 하지 않는다.</summary>
    const string FolderProperty = "ProofmarkThisBuild";

    const string RecordSuffix = ".built";

    /// <summary>한 메시지에 이름을 적는 파일의 최대 수. 나머지는 수만 알린다.</summary>
    const int ShownFiles = 3;

    /// <summary>
    /// 줄마다 종류, 탭, 값이다. 참조는 값 뒤에 탭과 그 프로젝트 파일을 더한다. 소스는 CoreCompile에 넘어간 Compile 항목이고, SkipCompilerExecution처럼 컴파일러가 돌지
    /// 않은 빌드도 목록은 지금의 것이다.
    /// </summary>
    const string Targets = $"""
        <Project>
          <Target Name="ProofmarkThisBuild" AfterTargets="CopyFilesToOutputDirectory" Condition="'$({FolderProperty})' != ''">
            <ItemGroup>
              <_ProofmarkBuilt Include="project%09$(MSBuildProjectFullPath)" />
              <_ProofmarkBuilt Include="target%09$(TargetPath)" />
              <_ProofmarkBuilt Include="configuration%09$(Configuration)" />
              <_ProofmarkBuilt Include="test%09" Condition="'$(IsTestProject)' == 'true' or '$(IsTestingPlatformApplication)' == 'true'" />
              <_ProofmarkBuilt Include="@(_DebugSymbolsIntermediatePath->'symbols%09%(FullPath)')" />
              <_ProofmarkBuilt Include="@(ReferencePath->'reference%09%(FullPath)%09%(MSBuildSourceProjectFile)')" Condition="'%(ReferencePath.ReferenceSourceTarget)' == 'ProjectReference'" />
              <_ProofmarkBuilt Include="@(Analyzer->'reference%09%(FullPath)%09%(MSBuildSourceProjectFile)')" Condition="'%(Analyzer.MSBuildSourceProjectFile)' != ''" />
              <_ProofmarkBuilt Include="@(ReferenceCopyLocalPaths->'local%09%(Filename)%(Extension)')" />
              <_ProofmarkBuilt Include="@(Compile->'compile%09%(FullPath)')" />
            </ItemGroup>
            <WriteLinesToFile File="$({FolderProperty})/$([System.Guid]::NewGuid()){RecordSuffix}" Lines="@(_ProofmarkBuilt)" />
          </Target>
        </Project>

        """;

    static readonly StringComparer Paths = OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    readonly string folder;
    readonly string targets;
    readonly ConcurrentDictionary<(string Path, string Algorithm), string?> checksums = [];
    readonly Dictionary<string, PortableBuild> builds = [with(Paths)];

    /// <summary>
    /// 타깃을 이번 호출만의 임시 폴더에 쓴다. MSBuild는 가져온 파일을 경로와 수정 시각으로 기억하므로 경로가 호출마다 달라야 하고, 컴파일의 입력 가운데 가장 새 프로젝트
    /// 파일의 시각도 보므로 시각은 오래된 것이어야 한다. 그래야 이것 때문에 다시 컴파일하지 않는다.
    /// </summary>
    public ThisBuild(string session)
    {
        folder = Path.Combine(Path.GetTempPath(), "proofmark-build-" + session);
        targets = Path.Combine(folder, "Proofmark.ThisBuild.targets");
        Directory.CreateDirectory(folder);
        File.WriteAllText(targets, Targets, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.SetLastWriteTimeUtc(targets, new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    }

    /// <summary>dotnet test에 더할 인자. MSBuild가 값에서 다르게 읽는 글자는 이스케이프한다.</summary>
    public IReadOnlyList<string> Arguments =>
        [$"-p:{FolderProperty}={folder.Replace("%", "%25", StringComparison.Ordinal).Replace(";", "%3B", StringComparison.Ordinal).Replace(",", "%2C", StringComparison.Ordinal)}"];

    public void Set(IDictionary<string, string?> environment) =>
        environment[ImportVariable] = environment.TryGetValue(ImportVariable, out var others) && !string.IsNullOrWhiteSpace(others) ? others + ";" + targets : targets;

    public void Dispose()
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>빌드 기록 하나: 프로젝트 하나를 한 번 빌드하며 적은 것.</summary>
    sealed record Built(string Project, string Target, string Configuration, bool Test, string? Symbols, IReadOnlyList<(string Target, string Project)> References,
        IReadOnlySet<string> Local, IReadOnlyList<string> Sources);

    List<Built> Records() => [.. Directory.EnumerateFiles(folder, "*" + RecordSuffix).Order(StringComparer.Ordinal).Select(Read)];

    /// <summary>
    /// 앱의 출력 폴더 <paramref name="output"/>에 있는 <paramref name="files"/> 가운데 이번 빌드가 프로젝트 참조로(건너서도) 놓은 것. 심볼릭 링크를 지나면 한 프로젝트가 두 경로로
    /// 보이므로, 출력과 그 사본은 경로가 아니라 이름과 MVID로 잇는다. 앱의 기록이 없으면 비었다. 그 앱은 증명되지 않고 까닭은 <see cref="Problems"/>가 알린다. 다른 프로젝트를 아직 빌드하는 동안에도 부르므로
    /// 부를 때마다 새로 읽는다.
    /// </summary>
    public IReadOnlyList<string> ProjectsAmong(string output, string app, IReadOnlyList<string> files)
    {
        List<Built> records;
        try
        {
            records = Records();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }

        if (PortableBuild.MvidOf(Path.Combine(output, app + ".dll")) is not { } own) return [];
        var projects = Reached(records, records.Select(r => r.Target).Where(t => string.Equals(Path.GetFileNameWithoutExtension(t), app, StringComparison.OrdinalIgnoreCase) && PortableBuild.MvidOf(t) == own));
        var byName = projects.ToLookup(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase);
        return [.. files.Where(file => PortableBuild.MvidOf(Path.Combine(output, file)) is { } copy && byName[file].Any(project => PortableBuild.MvidOf(project) == copy))];
    }

    /// <summary>
    /// 이번 빌드의 테스트 프로젝트들과, 그것이 건너서도 참조한 프로젝트들의 출력. dotnet test는 다 빌드한 뒤에 테스트 앱을 띄우므로, 앱 하나가 시작했으면 함께 돌 앱의 것이 모두 있다.
    /// </summary>
    public IReadOnlyCollection<string> TestCode()
    {
        var records = Records();
        return Reached(records, records.Where(static r => r.Test).Select(static r => r.Target));
    }

    /// <summary>이 출력들과, 거기서 프로젝트 참조를 따라가 닿는 출력들.</summary>
    static HashSet<string> Reached(List<Built> records, IEnumerable<string> from)
    {
        var byTarget = records.ToLookup(static r => r.Target, Paths);
        HashSet<string> reached = [with(Paths), .. from];
        Queue<string> pending = [with(reached)];
        while (pending.TryDequeue(out var target))
        {
            foreach (var (reference, _) in byTarget[target].SelectMany(static r => r.References))
                if (reached.Add(reference)) pending.Enqueue(reference);
        }

        return reached;
    }

    /// <summary>
    /// 결과 폴더 <paramref name="results"/>의 세션 <paramref name="session"/>이 돌린 어셈블리와 모든 테스트 프로젝트가 지금의 소스에서 나왔는지. 아니거나 확인할 수 없으면
    /// 어셈블리마다 한 문장(끝의 마침표 없이)이고, 모두 맞으면 비었다.
    /// </summary>
    public IReadOnlyList<string> Problems(string results, string session)
    {
        List<Built> records;
        try
        {
            records = Records();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [$"the record of this build cannot be read ({error.Message}), so nothing shows which source the tests were built from"];
        }

        var byTarget = records.ToLookup(r => r.Target, Paths);
        SortedDictionary<string, string> problems = [with(Paths)];
        Queue<string> pending = [with(records.Where(r => r.Test).Select(r => r.Target))];
        foreach (var (assembly, build) in Loaded(results, session))
        {
            var named = records.Where(r => string.Equals(Path.GetFileNameWithoutExtension(r.Target), assembly, StringComparison.OrdinalIgnoreCase)).ToList();
            if (named.FirstOrDefault(r => BuildOf(r).Mvid == build) is { } ran) pending.Enqueue(ran.Target);
            else if (named.Count > 0)
                problems[assembly] = $"the tests ran a build of {assembly} that differs from {named[0].Target}, so nothing shows which source it was built from. Run proofmark test again";
            else if (!IsExternal(assembly, records))
                problems[assembly] = $"{assembly} was not built in this run, so nothing shows that it comes from the current source. Give dotnet test the project or solution, not an assembly. If you did, its project replaces the {ImportVariable} property: add to the property instead";
        }

        HashSet<string> seen = [with(Paths)];
        while (pending.TryDequeue(out var target))
        {
            if (!seen.Add(target)) continue;
            // 한 출력을 두 번 빌드했으면(전역 속성이 다른 두 평가) 디스크에 남은 것은 그 가운데 하나다.
            var candidates = byTarget[target].ToList();
            var found = candidates.Select(Problem).ToList();
            if (found.All(p => p is not null)) problems[target] = found[0]!;
            foreach (var (reference, project) in candidates.SelectMany(c => c.References))
            {
                if (byTarget.Contains(reference)) pending.Enqueue(reference);
                else
                    problems[reference] = $"{Path.GetFileNameWithoutExtension(reference)}, which {Path.GetFileNameWithoutExtension(target)} uses, was not built in this run, so nothing shows that it comes from the current source. "
                        + $"Remove what turns off the build of {project}, for example --no-dependencies or BuildProjectReferences=false. If it was built, that project replaces the {ImportVariable} property: add to the property instead";
            }

            if (candidates.Any(c => c.Test) && StaleCopy(target, byTarget) is { } copy)
                problems[copy] = $"{copy} is not the build of {Path.GetFileNameWithoutExtension(copy)} that this run made, so the tests ran another one. {Rebuild(candidates[0])}";
        }

        return [.. problems.Values];
    }

    /// <summary>이름이 이번 빌드의 프로젝트가 아니라 패키지나 파일 참조로 출력에 복사된 어셈블리다.</summary>
    static bool IsExternal(string assembly, List<Built> records) =>
        records.Any(r => r.Local.Contains(assembly + ".dll")) && !records.SelectMany(r => r.References).Any(r => Paths.Equals(Path.GetFileNameWithoutExtension(r.Target), assembly));

    /// <summary>테스트의 출력 폴더에 복사된, 참조한 프로젝트의 어셈블리 가운데 그 프로젝트의 출력과 다른 첫 번째.</summary>
    string? StaleCopy(string target, ILookup<string, Built> byTarget)
    {
        var output = Path.GetDirectoryName(target)!;
        HashSet<string> seen = [with(Paths), target];
        Queue<string> pending = [with((string[])[target])];
        // 이름이 같은 출력이 여럿이면(대상 프레임워크마다 하나) 그 가운데 하나와 같으면 된다.
        Dictionary<string, HashSet<Guid?>> known = [with(Paths)];
        while (pending.TryDequeue(out var current))
        {
            foreach (var built in byTarget[current])
            {
                foreach (var (reference, _) in built.References)
                {
                    if (!seen.Add(reference) || !byTarget.Contains(reference)) continue;
                    pending.Enqueue(reference);
                    var name = Path.GetFileName(reference);
                    if (!known.TryGetValue(name, out var mvids)) known[name] = mvids = [];
                    mvids.Add(BuildOf(byTarget[reference].First()).Mvid);
                }
            }
        }

        return known.Select(k => (Copy: Path.Combine(output, k.Key), Mvids: k.Value)).OrderBy(c => c.Copy, StringComparer.Ordinal)
            .FirstOrDefault(c => File.Exists(c.Copy) && !c.Mvids.Contains(PortableBuild.MvidOf(c.Copy))).Copy;
    }

    PortableBuild BuildOf(Built built)
    {
        if (!builds.TryGetValue(built.Target, out var build)) builds[built.Target] = build = PortableBuild.Read(built.Target, built.Symbols);
        return build;
    }

    /// <summary>어셈블리 하나가 지금의 소스에서 나왔음을 보이지 못하는 까닭. 보이면 null이다.</summary>
    string? Problem(Built built)
    {
        var name = Path.GetFileNameWithoutExtension(built.Target);
        var build = BuildOf(built);
        if (build.Mvid is null) return $"{built.Target} cannot be read, so nothing shows which source it was built from";
        if (build.Sources is not { } compiled)
            return $"{name} has no portable PDB of its own, so nothing shows which source it was built from. Set DebugType to portable or embedded in {built.Project}, then build it again";

        // 이름과 체크섬이 같은 소스가 둘이면 PDB에도 둘이다.
        var remaining = compiled.GroupBy(s => (s.Name, s.Checksum)).ToDictionary(g => g.Key, g => g.Count());
        var algorithm = compiled.Select(s => s.Algorithm).FirstOrDefault(a => a.Length > 0) ?? nameof(SHA256);
        List<string> sources = [.. built.Sources.Distinct(Paths)];
        Parallel.ForEach(sources, source => ChecksumOf(source, algorithm));
        List<string> differing = [];
        foreach (var source in sources)
        {
            var key = (Path.GetFileName(source), ChecksumOf(source, algorithm) ?? "");
            if (key.Item2.Length > 0 && remaining.TryGetValue(key, out var count) && count > 0) remaining[key] = count - 1;
            else differing.Add(source);
        }

        if (differing.Count > 0) return $"{name} was not built from the current source: {Shown(differing)} differs from what was compiled. A build that sees only file times keeps the old assembly when an edited file has an old time. {Rebuild(built)}";
        List<string> removed = [.. compiled.Where(s => !s.Embedded && IsSourceFile(s.Name) && remaining[(s.Name, s.Checksum)] > 0).Select(s => s.Name).Distinct(StringComparer.Ordinal)];
        return removed.Count == 0 ? null : $"{name} was not built from the current source: {Shown(removed)} was compiled into it but is no longer in the project. {Rebuild(built)}";
    }

    /// <summary>컴파일러가 직접 읽는 소스인지. #pragma checksum이 대는 다른 언어의 파일(.razor 등)이 아니다.</summary>
    static bool IsSourceFile(string name) => Path.GetExtension(name).ToUpperInvariant() is ".CS" or ".VB" or ".FS" or ".FSI";

    static string Shown(List<string> files) => string.Join(", ", files.Take(ShownFiles)) + (files.Count > ShownFiles ? string.Create(CultureInfo.InvariantCulture, $" and {files.Count - ShownFiles} more") : "");

    /// <summary>증분 빌드를 끈 명령이다. 그냥 dotnet build는 오래된 시각의 파일을 또 건너뛴다.</summary>
    static string Rebuild(Built built) =>
        $"Rebuild it with dotnet build \"{built.Project}\" --no-incremental -c {built.Configuration} (and the -p arguments you give to proofmark test), then run proofmark test again";

    /// <summary>디스크에 있는 파일의 체크섬(16진수). 읽지 못하면 null이다.</summary>
    string? ChecksumOf(string path, string algorithm) => checksums.GetOrAdd((path, algorithm), static key =>
    {
        try
        {
            using var stream = File.OpenRead(key.Path);
            return Convert.ToHexString(CryptographicOperations.HashData(new HashAlgorithmName(key.Algorithm), stream));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    });

    static Built Read(string file)
    {
        string project = "", target = "", configuration = "";
        string? symbols = null;
        var test = false;
        List<(string, string)> references = [];
        HashSet<string> local = [with(StringComparer.OrdinalIgnoreCase)];
        List<string> sources = [];
        foreach (var line in File.ReadLines(file))
        {
            var parts = line.Split('\t');
            var value = parts.Length > 1 ? parts[1] : "";
            switch (parts[0])
            {
                case "project": project = value; break;
                case "target": target = Path.GetFullPath(value); break;
                case "configuration": configuration = value; break;
                case "symbols": symbols = value; break;
                case "test": test = true; break;
                case "reference": references.Add((Path.GetFullPath(value), parts.Length > 2 ? parts[2] : value)); break;
                case "local": local.Add(value); break;
                case "compile": sources.Add(Path.GetFullPath(value)); break;
            }
        }

        return new(project, target, configuration, test, symbols, references, local, sources);
    }

    /// <summary>
    /// 이번 세션이 불러온 어셈블리의 이름과 빌드(MVID). 읽지 못하는 목록은 건너뛴다. 리포트가 같은 파일을 읽고 판정을 거부한다.
    /// </summary>
    static HashSet<(string Assembly, Guid Build)> Loaded(string results, string session)
    {
        HashSet<(string, Guid)> loaded = [];
        var tag = ResultFormat.SessionTag(session);
        foreach (var file in Directory.EnumerateFiles(results, "*" + ResultFormat.ListSuffix).Where(f => ResultFormat.PartsOf(Path.GetFileName(f), ResultFormat.ListSuffix).Session == tag))
        {
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllBytes(file));
                loaded.Add((document.RootElement.GetProperty("assembly").GetString()!, document.RootElement.GetProperty("build").GetGuid()));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
            {
            }
        }

        return loaded;
    }
}
