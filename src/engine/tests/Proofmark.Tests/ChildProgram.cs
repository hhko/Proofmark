using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Proofmark.Tests;

/// <summary>
/// 자식 프로세스로 한 번 돌리는 작은 콘솔 프로그램. 엔진의 여러 형식은 환경 변수를 시작할 때 한 번 읽거나 프로세스에 하나뿐인 것(정적 필드, 종료 처리, 현재 폴더)을 바꾸므로, 시험하는 프로세스에서는 볼 수 없다.
/// 프로그램은 한 번에 여러 가지를 보고, 하나마다 이름과 답을 말한다(<see cref="Telling"/>의 Told). 제 폴더에서만 돌고 임시 폴더도 그 안에 있어, 이 컴퓨터에 남기는 것이 없다.
/// </summary>
internal sealed class ChildProgram : IDisposable
{
    /// <summary>끝나지 않는 프로그램을 끊는 한도. 시험이 멈추지 않게 하려는 것이고, 값은 가설이다.</summary>
    static readonly TimeSpan Limit = TimeSpan.FromMinutes(2);

    /// <summary>모든 프로그램에 함께 컴파일하는 것. 답은 줄바꿈이나 한글이 들어도 한 줄로 간다. .NET의 다른 부분을 깨우지 않게 가장 작은 것만 쓴다.</summary>
    const string Telling = """
        namespace Proofmark;

        using System.IO;
        using System.Text;

        static class Told
        {
            static readonly TextWriter Out = TextWriter.Synchronized(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });

            public static void Say(string name, object? answer) => Out.WriteLine($"told {Coded(name)} {Coded(answer?.ToString() ?? "null")}");

            /// <summary>한 일의 답을 말한다. 던지면 예외의 형식과 말이 답이다.</summary>
            public static void Try(string name, Func<object?> work)
            {
                object? answer;
                try
                {
                    answer = work();
                }
                catch (Exception error)
                {
                    answer = $"{error.GetType().Name}: {error.Message}";
                }

                Say(name, answer);
            }

            static string Coded(string text) => "=" + Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
        }
        """;

    readonly string program;
    readonly List<(string Name, string Answer)> told = [];
    readonly StringBuilder output = new();

    /// <param name="program">진입점이 있는 어셈블리의 이름.</param>
    /// <param name="images">프로그램과, 그 옆에 둘 다른 어셈블리들. 엔진(Proofmark)이 없으면 시험하는 빌드의 것을 둔다.</param>
    public ChildProgram(string program, params IEnumerable<(string Name, byte[] Image)> images)
    {
        this.program = program;
        Root = FolderCopy.Real(Directory.CreateTempSubdirectory("proofmark-child-").FullName);
        foreach (var folder in (string[])["app", "work", "temporary"]) Directory.CreateDirectory(At(folder));
        foreach (var (name, image) in images) File.WriteAllBytes(At($"app/{name}.dll"), image);
        if (!File.Exists(At("app/Proofmark.dll"))) File.Copy(typeof(Prop).Assembly.Location, At("app/Proofmark.dll"));
        // 계층 컴파일과 배경 GC는 저마다 스레드를 만든다. 끄면 프로그램이 만든 스레드만 남는다.
        File.WriteAllText(At($"app/{program}.runtimeconfig.json"), $$"""
            {
              "runtimeOptions": {
                "framework": { "name": "Microsoft.NETCore.App", "version": "{{Environment.Version.ToString(3)}}" },
                "configProperties": { "System.Runtime.TieredCompilation": false, "System.GC.Concurrent": false }
              }
            }
            """);
    }

    /// <summary>프로그램의 폴더. app에 어셈블리들이, temporary에 임시 파일이 있고, work가 현재 폴더다.</summary>
    public string Root { get; }

    public int ExitCode { get; private set; }

    public string Errors { get; private set; } = "";

    /// <summary>프로그램이 말한 것, 말한 차례대로.</summary>
    public IReadOnlyList<(string Name, string Answer)> All => told;

    /// <summary>한 번 말한 것.</summary>
    public string this[string name] => told.Where(one => one.Name == name).Select(static one => one.Answer).ToList() switch
    {
        [var one] => one,
        [] => throw new AssertFailedException($"The program did not tell '{name}'.\n{Said}"),
        var many => throw new AssertFailedException($"The program told '{name}' {many.Count} times.\n{Said}"),
    };

    public bool Has(string name) => told.Exists(one => one.Name == name);

    /// <summary>실패한 시험이 보일 것: 종료 코드와 프로그램이 한 말 모두.</summary>
    public string Said => $"exit code {ExitCode}\n{string.Join('\n', told.Select(static one => $"{one.Name}: {one.Answer}"))}\n{output}{Errors}";

    public string At(string path) => Path.Combine(Root, path.Replace('/', Path.DirectorySeparatorChar));

    public void Dispose() => Directory.Delete(Root, recursive: true);

    /// <summary>프로그램들을 나란히 돌린다. 띄우지 못한 것은 Lazy가 그것을 보는 시험마다 같은 예외를 던진다.</summary>
    public static void StartAll(IEnumerable<Lazy<ChildProgram>> programs)
    {
        List<Thread> threads = [.. programs.Select(static one => new Thread(() =>
        {
            try
            {
                _ = one.Value;
            }
            catch (Exception)
            {
                // 위에 적은 대로다.
            }
        }))];
        foreach (var thread in threads) thread.Start();
        foreach (var thread in threads) thread.Join();
    }

    /// <summary>돌린 프로그램들의 폴더를 지운다.</summary>
    public static void DeleteAll(IEnumerable<Lazy<ChildProgram>> programs)
    {
        foreach (var one in programs)
            if (one.IsValueCreated) one.Value.Dispose();
    }

    /// <summary>콘솔 프로그램을 컴파일한다. 이름이 시험의 어셈블리와 같으면 엔진의 internal을 쓴다.</summary>
    public static byte[] Compile(string assembly, string source, params IEnumerable<byte[]> references) => Emit(assembly, OutputKind.ConsoleApplication, [("/repo/Program.cs", source), ("/repo/Told.cs", Telling)], references);

    /// <summary>프로그램이 쓰는 라이브러리(제품, 패키지)를 컴파일한다.</summary>
    public static byte[] Library(string assembly, string source, params IEnumerable<byte[]> references) => Emit(assembly, OutputKind.DynamicallyLinkedLibrary, [($"/repo/{assembly}.cs", source)], references);

    /// <summary>사용자의 테스트 어셈블리를 컴파일한다. 생성기가 붙으므로 ID를 등록하는 모듈 초기화와 인터셉터가 있다.</summary>
    public static byte[] Tests(string assembly, string source, params IEnumerable<byte[]> references)
    {
        var build = Sample.Compile([($"/repo/{assembly}.cs", source)], assembly, references.Select(static one => MetadataReference.CreateFromImage(one)));
        Assert.IsEmpty(build.Errors, string.Join('\n', build.Errors));
        return Emit(build.Output);
    }

    static byte[] Emit(string assembly, OutputKind kind, IEnumerable<(string Path, string Source)> files, IEnumerable<byte[]> references)
    {
        var compiled = Sample.Compilation(files, assembly, references.Select(static one => MetadataReference.CreateFromImage(one)));
        // 시험의 어셈블리와 이름이 같으면 그것은 참조할 수 없다.
        return Emit(compiled.WithReferences(compiled.References.Where(one => Path.GetFileNameWithoutExtension(one.Display) != assembly)).WithOptions(compiled.Options.WithOutputKind(kind).WithAllowUnsafe(true)));
    }

    static byte[] Emit(Compilation compiled)
    {
        using var image = new MemoryStream();
        var emitted = compiled.Emit(image);
        Assert.IsTrue(emitted.Success, string.Join('\n', emitted.Diagnostics.Where(static one => one.Severity == DiagnosticSeverity.Error)));
        return image.ToArray();
    }

    /// <summary>
    /// 틀린 코드와 원래 코드를 견주는 엔진. 견주는 코드가 아직 들어오지 않은 나무에서는 <see cref="Judge.On"/>이 늘 거짓이라 그것을 보는 코드가 돌지 않는다. 그러면 엔진의 사본에서 그 답 하나만 참으로 바꾼다. 나머지는 빌드한
    /// 그대로이므로, 시험하는 것은 제품의 코드다. 그 나무가 아니면 계획(<see cref="ResultFormat.StubPlanVariable"/>)이 켠다.
    /// </summary>
    public static byte[] JudgingEngine()
    {
        var image = File.ReadAllBytes(typeof(Prop).Assembly.Location);
        using var pe = new PEReader(new MemoryStream(image));
        var reader = pe.GetMetadataReader();
        var on = reader.MethodDefinitions.Select(reader.GetMethodDefinition).Single(method => reader.GetString(method.Name) == "get_" + nameof(Judge.On)
            && reader.GetTypeDefinition(method.GetDeclaringType()) is var type && reader.GetString(type.Name) == nameof(Judge) && reader.GetString(type.Namespace) == nameof(Proofmark));
        var headers = pe.PEHeaders;
        var section = headers.SectionHeaders[headers.GetContainingSectionIndex(on.RelativeVirtualAddress)];
        var at = on.RelativeVirtualAddress - section.VirtualAddress + section.PointerToRawData;
        // 작은 머리(코드 두 바이트), ldc.i4.0, ret.
        if (image.AsSpan(at, 3).SequenceEqual((ReadOnlySpan<byte>)[0x0A, 0x16, 0x2A])) image[at + 1] = 0x17;
        return image;
    }

    /// <summary>제품의 이름만 적은 계획.</summary>
    public Dictionary<string, string> Planned(params IEnumerable<string> products) =>
        Planned(new StubPlan(false, null, [], products.ToDictionary(static name => name, static _ => new PlannedProduct(1, [], []), StringComparer.Ordinal), []));

    /// <summary>계획을 프로그램의 폴더에 적고, 엔진이 그것을 읽게 하는 변수를 돌려준다.</summary>
    public Dictionary<string, string> Planned(StubPlan plan)
    {
        using (var file = File.Create(At("plan.json"))) plan.Write(file);
        return new() { [ResultFormat.StubVariable] = "child", [ResultFormat.StubPlanVariable] = At("plan.json") };
    }

    /// <summary>프로그램이 계획 옆에 남긴, 도는 중이던 property들(<see cref="Alive"/>). CLI가 읽는 대로 읽는다. 끊는 중이던 것은 둘 모두에 있다.</summary>
    public (bool IsDone, string[] Running, string[] Cut) Marks()
    {
        var places = File.ReadAllBytes(At("plan.json") + ResultFormat.RunningSuffix).Chunk(ResultFormat.RunningSize).ToList();
        return (places is [[ResultFormat.RunningDone, ..], ..], Of(ResultFormat.RunningNow, ResultFormat.RunningCut), Of(ResultFormat.RunningCut));

        string[] Of(params byte[] states) => [.. places.Skip(1).Where(place => states.Contains(place[0])).Select(static place => Encoding.UTF8.GetString(place, 1, place.Length - 1).TrimEnd('\0')).Order(StringComparer.Ordinal)];
    }

    /// <summary>프로그램을 돌리고 끝나기를 기다린다. 엔진의 변수는 <paramref name="variables"/>에 적은 것만 있다.</summary>
    public ChildProgram Run(IReadOnlyDictionary<string, string>? variables = null, params string[] arguments)
    {
        // 시험 자신은 dotnet이 아니라 제 실행 파일로 돈다.
        var dotnet = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
        ProcessStartInfo start = new(dotnet, ["exec", At($"app/{program}.dll"), .. arguments])
        {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = At("work"),
        };
        foreach (var name in start.Environment.Keys.Where(static name => name.StartsWith("PROOFMARK_", StringComparison.OrdinalIgnoreCase)).ToList()) start.Environment.Remove(name);
        foreach (var name in OperatingSystem.IsWindows() ? (string[])["TEMP", "TMP"] : ["TMPDIR"]) start.Environment[name] = At("temporary") + (OperatingSystem.IsWindows() ? "" : "/");
        if (variables is not null)
            foreach (var (name, value) in variables) start.Environment[name] = value;
        using var process = Process.Start(start)!;
        // 이 시험이 띄운 것만 끊는다.
        using CancellationTokenSource limit = new(Limit);
        using var ending = limit.Token.Register(() => process.Kill(entireProcessTree: true));
        var errors = process.StandardError.ReadToEndAsync();
        while (process.StandardOutput.ReadLine() is { } line)
        {
            if (line.Split(' ') is ["told", var name, var answer]) told.Add((Read(name), Read(answer)));
            else output.AppendLine(line);
        }

        process.WaitForExit();
        (ExitCode, Errors) = (process.ExitCode, errors.Result);
        if (limit.IsCancellationRequested)
        {
            // 스스로 끝난 것과 이 시험이 끊은 것은 종료 코드로 가릴 수 없다.
            Dispose();
            throw new AssertFailedException($"The program did not end in {Limit}.\n{Said}");
        }

        return this;

        static string Read(string coded) => Encoding.UTF8.GetString(Convert.FromBase64String(coded[1..]));
    }
}
