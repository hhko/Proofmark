using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.CodeAnalysis.CSharp;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 틀린 코드로 돌려 볼 사용자의 앱 하나: 컴파일한 출력 폴더와, 그 옆의 수첩. 앱의 코드를 부른 프로세스는 저마다 수첩에 제 번호를 적으므로, 끝난 뒤 남은 프로세스를 밖에서 찾을 수 있다.
/// 앱은 <see cref="FreshRuns"/>만 띄운다. 이 작업대는 컴파일하고 놓기만 한다.
/// </summary>
internal sealed class FreshApp : IDisposable
{
    /// <summary>틀린 코드에서만 참인 식. 두 stub 모두에서 참이다(0과 -1).</summary>
    public const string Wrong = "(Numbers.Twice(1) != 2)";

    /// <summary>property마다 제 특성으로 바뀌는 자리.</summary>
    public const string Mark = "MARK";

    /// <summary>제 클래스의 이름으로 바뀌는 자리. 생성자를 적을 때 쓴다.</summary>
    const string Self = "SELF";

    /// <summary>TestApps의 Shop에 없는 모양의 제품.</summary>
    const string Store = """
        namespace Store;

        public static class Rates
        {
            /// <summary>정적 생성자가 받아 둔 답.</summary>
            public static readonly int Base = Compute();

            static int Compute() => 7;
        }

        public sealed class Basket
        {
            int count;

            public int Count => count;

            public void Add(int more) => count += more;
        }

        public static class Words
        {
            public static string Greet(string name) => "hi " + name;

            /// <summary>Numbers.Twice와 답이 같은 다른 메서드.</summary>
            public static int Double(int x) => x + x;
        }

        public static class Queries
        {
            /// <summary>조건이 거짓이면 받은 것을 그대로 돌려준다.</summary>
            public static System.Collections.Generic.IEnumerable<int> WhereIf(System.Collections.Generic.IEnumerable<int> all, bool isAsked, Func<int, bool> test) => isAsked ? System.Linq.Enumerable.Where(all, test) : all;
        }

        /// <summary>.NET의 상태를 바꾸고 바꿨다고 답하는 것 넷과, 그 상태에 따라 답하는 것 넷.</summary>
        public static class Ambient
        {
            public static bool Germanize() { System.Globalization.CultureInfo.CurrentCulture = new("de-DE"); return true; }

            public static string Show(double value) => value.ToString();

            public static bool Cache() { System.Text.RegularExpressions.Regex.CacheSize = 77; return true; }

            public static int Cached() => System.Text.RegularExpressions.Regex.CacheSize;

            public static bool GiveBack()
            {
                var rented = System.Buffers.ArrayPool<decimal>.Shared.Rent(1000);
                System.Array.Fill(rented, 7m);
                System.Buffers.ArrayPool<decimal>.Shared.Return(rented);
                return true;
            }

            public static decimal Found()
            {
                var rented = System.Buffers.ArrayPool<decimal>.Shared.Rent(1000);
                var first = rented[0];
                System.Buffers.ArrayPool<decimal>.Shared.Return(rented);
                return first;
            }

            public static bool Redirect() { System.Console.SetOut(new System.IO.StringWriter { NewLine = "!" }); return true; }

            public static string NewLine() => System.Console.Out.NewLine;
        }
        """;

    static readonly Lazy<byte[]> StoreImage = new(() => TestApps.Compile("Store", Store));

    /// <summary>한 번의 판정을 기다리는 한도. 값은 가설이다.</summary>
    public static readonly TimeSpan JudgeLimit = TimeSpan.FromMinutes(5);

    static readonly string[] Products = ["Shop.dll", "Store.dll"];

    readonly DirectoryInfo root;
    readonly IReadOnlyList<PlannedProperty> plan;
    readonly IReadOnlyList<string> products = Products;

    public FreshApp(TestFramework framework, string code, string settings = "", string library = "", string name = "app", params IReadOnlyList<AddedAssembly> added)
    {
        products = [.. Products, .. added.Where(a => a.IsProduct).Select(a => a.Name + ".dll")];
        root = Directory.CreateTempSubdirectory("proofmark-fresh-");
        Folder = root.CreateSubdirectory(name).FullName;
        Notes = root.CreateSubdirectory("notes").FullName;
        Temporary = root.CreateSubdirectory("temporary " + name).FullName;

        try
        {
            Dictionary<string, byte[]> images = new(StringComparer.Ordinal) { ["Shop"] = TestApps.ShopImage, ["Store"] = StoreImage.Value };
            foreach (var one in added.Where(a => a.Culture.Length == 0)) images.Add(one.Name, one.Image);
            if (library.Length > 0) images["App.Library"] = Emit(TestApps.Build(framework, [TestApps.Source(framework, library)], images.Values, optimized: false, "App.Library"));
            byte[][] references = [.. images.Values];
            byte[] Tests(string notes) => Emit(TestApps.Build(framework, [TestApps.Source(framework, code + notes)], references, optimized: false, "App.Tests", "DEBUG"));
            images["App.Tests"] = Tests("\nstatic class Notes { public static void Write(string what) { } public static void Wait() { } public static int Next(string what) => 0; public static int Count(string what) => 0; }");
            foreach (var (assembly, image) in images) File.WriteAllBytes(Path.Combine(Folder, assembly + ".dll"), image);
            foreach (var one in added.Where(a => a.Culture.Length > 0)) File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(Path.Combine(Folder, one.Culture)).FullName, one.Name + ".dll"), one.Image);
            foreach (var file in framework.Files.Concat(framework.Packages).Append(typeof(Prop).Assembly.Location)) File.Copy(file, Path.Combine(Folder, Path.GetFileName(file)), overwrite: true);
            File.WriteAllText(RuntimeConfig, $$"""
                {
                  "runtimeOptions": {
                    "tfm": "net11.0",
                    "framework": { "name": "Microsoft.NETCore.App", "version": "11.0.0" },
                    "configProperties": { {{settings}} }
                  }
                }
                """);
            // 수첩은 파일과 프로세스를 쓰므로, 그것이 든 앱의 property는 모두 닫히지 않은 것(함께 쓰는 것이 있을 수 있음)으로 읽힌다. 사용자의 앱처럼 보이게, 닿는 것과 빠진 까닭은 수첩이 빈 앱에서 읽는다.
            string[] projects = ["App.Tests.dll", .. added.Where(a => a is { IsProduct: false, IsPackage: false }).Select(a => a.Name + ".dll")];
            if (library.Length > 0) projects = [.. projects, "App.Library.dll"];
            var plain = PlanOf(Folder, framework, projects, products).ToDictionary(p => p.Id!, StringComparer.Ordinal);
            File.WriteAllBytes(Path.Combine(Folder, "App.Tests.dll"), Tests(NotesCode(Notes)));
            plan = [.. PlanOf(Folder, framework, projects, products).Select(p => p with { Reach = plain[p.Id!].Reach, LeftOut = plain[p.Id!].LeftOut })];
            File.WriteAllText(Path.Combine(root.FullName, "plan.json"), JsonSerializer.Serialize(new Saved(name, plan)));
        }
        catch
        {
            root.Delete(recursive: true);
            throw;
        }
    }

    /// <summary>다른 프로세스가 만들어 둔 앱을 연다. 지우는 것은 만든 쪽이다.</summary>
    FreshApp(string folder)
    {
        root = new(folder);
        var saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(Path.Combine(folder, "plan.json")))!;
        (Folder, Notes, Temporary, plan) = (Path.Combine(folder, saved.Name), Path.Combine(folder, "notes"), Path.Combine(folder, "temporary " + saved.Name), saved.Plan);
    }

    sealed record Saved(string Name, IReadOnlyList<PlannedProperty> Plan);

    public static FreshApp Open(string root) => new(root);

    /// <summary>property마다 클래스 하나인 MSTest 앱. 클래스의 순서와 ID의 순서는 다르다.</summary>
    public static FreshApp Of(params IEnumerable<(string Id, string Members)> properties) => new(TestFramework.MSTest, CodeOf(properties));

    public static string CodeOf(params IEnumerable<(string Id, string Members)> properties) =>
        string.Join("\n", properties.Reverse().Select((p, i) => string.Create(CultureInfo.InvariantCulture, $"[TestClass] public sealed class Row{i} {{ {Marked(TestFramework.MSTest, p.Id, p.Members).Replace(Self, $"Row{i}", StringComparison.Ordinal)} }}")));

    /// <summary>멤버들에서 <see cref="Mark"/>를 그 ID의 property 특성으로 바꾼다.</summary>
    public static string Marked(TestFramework framework, string id, string members) =>
        members.Replace(Mark, framework.Test.Replace("Proposition", $"Proposition(Id = {SymbolDisplay.FormatLiteral(id, quote: true)})", StringComparison.Ordinal), StringComparison.Ordinal);

    /// <summary>정수 <c>x</c>(1에서 100까지)를 뽑는 property 하나. 본문에 await가 있으면 비동기다.</summary>
    public static string Check(string body) => body.Contains("await ", StringComparison.Ordinal)
        ? $"{Mark} public Task P() => Prop.CheckAsync(async (d, stop) => {{ var x = d.Draw(Gen.Int(1, 100)); {body} }});"
        : $"{Mark} public void P() => Prop.Check(d => {{ var x = d.Draw(Gen.Int(1, 100)); {body} }});";

    public string Root => root.FullName;

    public string Folder { get; }

    public string Notes { get; }

    /// <summary>틀린 코드를 돌리는 쪽이 쓰라고 준 임시 폴더. 비어 있다.</summary>
    public string Temporary { get; }

    public string RuntimeConfig => Path.Combine(Folder, "App.Tests.runtimeconfig.json");

    public void Dispose()
    {
        // 남은 프로세스가 파일을 붙잡고 있으면 지울 수 없다. 그 앞의 단언이 까닭을 말하므로 여기서 던져 가리지 않는다.
        foreach (var left in Living()) Stop(left);
        try
        {
            root.Delete(recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    static void Stop(int process)
    {
        try
        {
            using var left = Process.GetProcessById(process);
            left.Kill();
            left.WaitForExit(TimeSpan.FromSeconds(10));
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }
    }

    // ---- 부르기 ----

    /// <summary>첫 <c>dotnet test</c>에서 이 앱이 썼다고 칠 시간. 느린 property를 담은 테스트는 그만큼 늘린다.</summary>
    public TimeSpan Took { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>준 차례대로 담은 앱. 주지 않으면 property 모두다.</summary>
    public ClosedApp With(params IReadOnlyList<string> ids) => new(Folder, "App.Tests", products, ids.Count == 0 ? plan : [.. ids.Select(id => plan.Single(p => p.Id == id))], Took);

    public IReadOnlyList<FreshVerdict> Judge(params IReadOnlyList<string> ids) => Judge(With(ids), Temporary);

    /// <summary>
    /// 판정한다. 작업대의 한도(<see cref="JudgeLimit"/>)까지 끝나지 않으면 취소하고 실패한다: 끝나지 않는 것을 끊지 못하는 구현이 테스트 실행 전체를 붙잡지 않게 한다.
    /// </summary>
    public static IReadOnlyList<FreshVerdict> Judge(ClosedApp app, string temporary, CancellationToken stop = default)
    {
        using var guard = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var token = guard.Token;
        var judging = Task.Run(() => FreshRuns.Judge(app, temporary, token), CancellationToken.None);
        if (Task.WhenAny(judging, Task.Delay(JudgeLimit, CancellationToken.None)).GetAwaiter().GetResult() == judging) return judging.GetAwaiter().GetResult();
        guard.Cancel();
        throw new AssertFailedException($"The judgment did not end within {JudgeLimit}.");
    }

    // ---- 밖에서 보기 ----

    FreshAppFolder Outside => new(Folder, Notes, Temporary);

    public IReadOnlyList<string> Noted => Outside.Noted;

    public IReadOnlyList<int> Living() => Outside.Living();

    public void AssertNothingLeft() => Outside.AssertNothingLeft();

    public string Output() => Outside.Output();

    /// <summary>앱의 코드가 <c>Notes.Next</c>로 그 이름을 센 횟수.</summary>
    public int Counted(string what) => Directory.Exists(Path.Combine(Root, Counts)) ? Directory.GetFiles(Path.Combine(Root, Counts), what + ".*").Length : 0;

    /// <summary>결과를 견줄 수 있는 글로. 까닭의 글도 같아야 같은 결과다.</summary>
    public static string Shown(IEnumerable<FreshVerdict> verdicts) =>
        string.Join('\n', verdicts.Select(v => $"{v.Id}: " + (v.Why is null ? string.Join("; ", v.Stubs.Select(s => $"{s.Stub} {(s.IsRejected ? "rejected" : $"{s.Why} ({s.Text})")}")) : $"{v.Why} ({v.Text})")));

    /// <summary>결과가 기대와 같고, stub이 하나도 빠지지 않았고, 거부하지 않은 것마다 사용자가 읽을 까닭이 있다.</summary>
    public static void AssertVerdict(IReadOnlyList<FreshVerdict> verdicts, string id, Expected expected)
    {
        var found = verdicts.Where(v => v.Id == id).ToList();
        Assert.HasCount(1, found, $"One verdict for [{id}] in:\n{Shown(verdicts)}");
        var one = found[0];
        var shown = Shown(found);
        Assert.AreEqual(expected.Why, one.Why, shown);
        Assert.AreEqual(one.Why is null, string.IsNullOrWhiteSpace(one.Text), $"A reason exactly when it was not asked:\n{shown}");
        (string, Unrejected?)[] stubs = expected.Why is null ? [(EngineStubs.Default, expected.OnDefault), (EngineStubs.Negative, expected.OnNegative)] : [];
        CollectionAssert.AreEqual(stubs, one.Stubs.Select(s => (s.Stub, s.Why)).ToArray(), shown);
        foreach (var stub in one.Stubs) Assert.AreEqual(stub.IsRejected, string.IsNullOrWhiteSpace(stub.Text), $"A reason exactly when it is not a rejection:\n{shown}");
        Assert.AreEqual(stubs.Count(s => s.Item2 is null), one.Rejected, shown);
    }

    // ---- 컴파일 ----

    static IReadOnlyList<PlannedProperty> PlanOf(string folder, TestFramework framework, IReadOnlyList<string> projects, IReadOnlyList<string> products) =>
        ClosedCode.Of(folder, framework.Files.Append(typeof(Prop).Assembly.Location).Select(f => Path.GetFileName(f)), projects, products, []).Properties;

    static byte[] Emit(Microsoft.CodeAnalysis.Compilation app)
    {
        using var image = new MemoryStream();
        var emitted = app.Emit(image);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        return image.ToArray();
    }

    /// <summary><c>Notes.Wait</c>에서 기다리는 앱을 보낸다. 뒤에 오는 것은 기다리지 않는다.</summary>
    public void Release() => File.WriteAllText(Path.Combine(Root, Gate), "");

    /// <summary>앱이 기다리는 파일의 이름. 수첩의 옆에 놓인다.</summary>
    const string Gate = "released";

    /// <summary>앱이 센 것을 두는 폴더의 이름. 수첩의 옆에 놓인다.</summary>
    const string Counts = "counts";

    /// <summary>앱을 불러온 프로세스마다 제 번호와 시작한 때를 적는 코드. 앱의 코드도 <c>Notes.Write</c>로 말을 남기고, <c>Notes.Wait</c>로 시험이 보낼 때까지 기다린다. <c>Notes.Next</c>는 그 이름을 몇 번째 세는지(1부터) 돌려주고, 프로세스가 달라도 이어 센다.</summary>
    public static string NotesCode(string folder) => $$"""

        static class Notes
        {
            [ModuleInitializer]
            internal static void Enter() => Write("process");

            public static void Wait()
            {
                if (File.Exists({{SymbolDisplay.FormatLiteral(Path.Combine(folder, "..", Gate), quote: true)}})) return;
                Write("waiting");
                while (!File.Exists({{SymbolDisplay.FormatLiteral(Path.Combine(folder, "..", Gate), quote: true)}})) System.Threading.Thread.Sleep(10);
            }

            public static int Count(string what) => Directory.CreateDirectory({{SymbolDisplay.FormatLiteral(Path.Combine(folder, "..", Counts), quote: true)}}).GetFiles(what + ".*").Length;

            public static int Next(string what)
            {
                var place = Directory.CreateDirectory({{SymbolDisplay.FormatLiteral(Path.Combine(folder, "..", Counts), quote: true)}}).FullName;
                for (var n = 1; ; n++)
                {
                    var file = Path.Combine(place, string.Create(CultureInfo.InvariantCulture, $"{what}.{n}"));
                    if (File.Exists(file)) continue;
                    try
                    {
                        new FileStream(file, FileMode.CreateNew).Dispose();
                        return n;
                    }
                    catch (IOException) when (File.Exists(file))
                    {
                        // 다른 프로세스가 먼저 세었다.
                    }
                }
            }

            public static void Write(string what)
            {
                using var self = System.Diagnostics.Process.GetCurrentProcess();
                File.WriteAllText(Path.Combine({{SymbolDisplay.FormatLiteral(folder, quote: true)}}, string.Create(CultureInfo.InvariantCulture, $"{what},{self.Id},{self.StartTime.ToUniversalTime().Ticks}")), "");
            }
        }
        """;
}

/// <summary>앱에 더 놓을 어셈블리 하나. 제품이면 틀리게 할 것에 들고, 패키지이면 사용자가 쓰지 않은 코드이고, 둘 다 아니면 테스트 프로젝트의 코드다.</summary>
/// <param name="Culture">위성 어셈블리의 문화권. 빌드는 그 이름의 하위 폴더에 놓고 컴파일러에는 넘기지 않는다.</param>
internal sealed record AddedAssembly(string Name, byte[] Image, bool IsProduct, bool IsPackage = false, string Culture = "");

/// <summary>property 하나에 기대하는 것: 물어볼 수 없던 까닭이거나, 두 엔진 stub에서 저마다의 결과(null이면 거부).</summary>
internal sealed record Expected(Unasked? Why, Unrejected? OnDefault, Unrejected? OnNegative)
{
    public static readonly Expected Rejected = Each(null, null);

    public static readonly Expected FailsAlone = new(Unasked.FailsAlone, null, null);

    public static readonly Expected NoWrongCode = new(Unasked.NoWrongCode, null, null);

    public static Expected Both(Unrejected why) => Each(why, why);

    public static Expected Each(Unrejected? onDefault, Unrejected? onNegative) => new(null, onDefault, onNegative);
}

/// <summary>앱의 출력 폴더, 수첩, 임시 폴더를 밖에서 본 것.</summary>
internal sealed record FreshAppFolder(string Folder, string Notes, string Temporary)
{
    /// <summary>앱의 코드가 수첩에 적은 말들.</summary>
    public IReadOnlyList<string> Noted => [.. Directory.EnumerateFiles(Notes).Select(f => Path.GetFileName(f).Split(',')[0])];

    /// <summary>앱의 코드를 부른 프로세스 가운데 아직 도는 것.</summary>
    public IReadOnlyList<int> Living()
    {
        List<int> living = [];
        foreach (var (process, started) in Directory.EnumerateFiles(Notes).Select(f => Path.GetFileName(f).Split(',')).Select(p => (int.Parse(p[1], CultureInfo.InvariantCulture), long.Parse(p[2], CultureInfo.InvariantCulture))).Distinct())
        {
            try
            {
                using var one = Process.GetProcessById(process);
                // 번호는 다시 쓰인다. Linux에서는 읽는 프로세스마다 시작한 때가 몇 밀리초씩 다르다.
                if (!one.HasExited && Math.Abs(one.StartTime.ToUniversalTime().Ticks - started) < TimeSpan.TicksPerSecond) living.Add(process);
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // 이미 없다.
            }
        }

        return [.. living.Distinct()];
    }

    /// <summary>띄운 프로세스와 임시 파일이 남지 않았다.</summary>
    public void AssertNothingLeft()
    {
        var living = Living();
        Assert.IsEmpty(living, "Processes that ran the app are still alive: " + string.Join(", ", living));
        var left = Directory.GetFileSystemEntries(Temporary, "*", SearchOption.AllDirectories);
        Assert.IsEmpty(left, "Temporary files are left:\n" + string.Join('\n', left.Select(entry => Path.GetRelativePath(Temporary, entry)).Order(StringComparer.Ordinal)));
    }

    /// <summary>출력 폴더의 모든 파일과 폴더: 이름, 고친 때, 내용.</summary>
    public string Output() => string.Join('\n', new DirectoryInfo(Folder).EnumerateFileSystemInfos("*", SearchOption.AllDirectories).OrderBy(e => e.FullName, StringComparer.Ordinal)
        .Select(e => e is FileInfo file ? $"{file.FullName} {file.LastWriteTimeUtc:O} {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file.FullName)))}" : e.FullName));
}
