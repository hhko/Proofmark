using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>호스트 하나가 돌 자리: 출력 폴더의 사본.</summary>
/// <param name="Stub">몇째 stub인가.</param>
/// <param name="Holders">남겨 두는 사본이면 <see cref="AppImage.Holders"/>, 새로 만든 사본이면 null.</param>
/// <param name="Changed">잠글 때 이미 있어야 할 내용이 아니던 파일.</param>
internal sealed record StubSeat(int Stub, string Folder, string? Holders, CodeLock Lock, string? Changed);

/// <summary>
/// stub을 돌릴 테스트 앱 하나(#226): 제품에서 만든 stub, 감싼 어셈블리, 엔진에 줄 계획의 재료(<see cref="ClosedCode"/>), 호스트가 돌 사본.
/// <list type="bullet">
/// <item>stub은 출력 폴더의 사본에서 돈다. 원래 폴더 옆에 두고 AppContext.BaseDirectory도 사본이다: 거기서 위로 올라가 저장소를 찾는 테스트는 같은 자리를 보고, 테스트가 제 어셈블리 옆에 쓴 것은
/// 원래 폴더와 다른 stub에 닿지 않는다.</item>
/// <item>사본은 stub마다 하나를 남겨 두고 되돌려 가며 쓴다(<see cref="AppImage"/>). 쓸 수 없으면 새로 만들고 다 쓰면 지운다. 모두 복사한다. 하드 링크로 이으면 제자리로 쓴 것이 원본을 바꾸고, 하나씩 잇는
/// 것이 함께 복사하는 것보다 느리기도 했다.</item>
/// <item>사용자의 어셈블리와 패키지를 감싸(<see cref="DiskProbe"/>) 바깥에 닿는 호출을 엔진이 보게 한다. 감쌀 수 없는 것이 하나라도 있으면 그 앱의 stub은 돌리지 않는다: 감싸지 않은 코드가 틀린 값을 들고
/// 바깥을 바꾸면 막을 수 없다.</item>
/// </list>
/// </summary>
internal sealed class StubApp : IDisposable
{
    const string AspNetCore = "Microsoft.AspNetCore.App";

    /// <summary>남겨 두는 사본의 이름. stub마다 하나다.</summary>
    static readonly string[] Images = ["image", "image2"];

    /// <summary>새로 만든 사본의 이름에 드는 난수의 바이트 수와, 그 임자 파일(<see cref="OwnerFile"/>)의 꼬리.</summary>
    const int TokenBytes = 4;

    /// <inheritdoc cref="TokenBytes"/>
    const string Owner = ".owner";

    readonly string results, data;
    readonly DateTime started;
    readonly IReadOnlySet<string> tools, projects;
    readonly IReadOnlyDictionary<string, DriverPart> drivers;
    readonly IReadOnlyList<(string File, byte[] Image)> product;
    readonly HashSet<string> others;
    readonly List<string> frameworks;
    readonly Definitions definitions;

    /// <summary>준비를 시작할 때 출력 폴더에 있던 파일과 폴더의 상대 경로.</summary>
    readonly List<string> files = [];

    /// <inheritdoc cref="files"/>
    readonly HashSet<string> folders = [with(AppImage.Names)];

    /// <summary>실행에 쓰이는 파일의 크기와 시각.</summary>
    readonly Dictionary<string, (long, DateTime)> stamps;

    /// <summary>테스트가 바꿀 수 있는 자료 파일의, 준비를 시작할 때의 내용.</summary>
    readonly Dictionary<string, AppImage.Part> kept;
    readonly AppImage?[] images = new AppImage?[Images.Length];
    readonly ConcurrentDictionary<string, (CodeLock Lock, FileStream Owner)> copies = [with(StringComparer.Ordinal)];
    readonly ConcurrentQueue<Task> deleting = [];

    /// <summary>제품 말고 사본에 있어야 할 것과, 그 가운데 출력 폴더의 것과 다른 것.</summary>
    AppImage.Content common = new((Dictionary<string, AppImage.Part>)[with(AppImage.Names)], (HashSet<string>)[with(AppImage.Names)]);
    KeyValuePair<string, AppImage.Part>[] rest = [];

    /// <summary>stub마다, 사본에 놓을 제품.</summary>
    KeyValuePair<string, AppImage.Part>[][] swapped = [];
    volatile bool resolvesXml;

    StubApp(TestHost host, ThisBuild? build, string results, string data, Action? kept)
    {
        Host = host;
        this.results = Path.TrimEndingDirectorySeparator(results);
        this.data = data;
        started = new(host.Started, DateTimeKind.Utc);
        Collect(new(host.Folder));
        stamps = StampsOf(host.Folder);
        this.kept = Keep();
        kept?.Invoke();
        (tools, drivers) = TestTools.In(host.Folder, host.App);
        (projects, var files) = ProductAssemblies.Projects(host.Folder, host.App, tools, build);
        (product, var unfit) = ProductAssemblies.Of(host.Folder, host.App, projects, tools);
        string[] why = [.. files, .. unfit];
        WhyNoStub = product.Count > 0 ? $"no method in {string.Join(", ", product.Select(static p => p.File))} has a body that a stub can change" : why.Length > 0 ? string.Join("; ", why) : "it references no project";
        others = Others();
        frameworks = FrameworksOf(host);
        definitions = new([host.Folder, .. Definitions.Shared]);
        Hooks = AppHooks.Of(host);
    }

    public TestHost Host { get; }

    /// <summary>앱이 스스로 정한 시작 훅.</summary>
    public AppHooks Hooks { get; }

    /// <summary>출력 폴더 밖에서 불러오는 어셈블리.</summary>
    public OutsideAssemblies Loads { get; private set; } = new();

    public IReadOnlyList<EngineStub> Stubs { get; private set; } = [];

    /// <summary>stub이 없을 때, 그 까닭.</summary>
    public string WhyNoStub { get; }

    public IReadOnlyDictionary<string, PlannedProduct> Products { get; private set; } = System.Collections.Frozen.FrozenDictionary<string, PlannedProduct>.Empty;

    public IReadOnlyList<PlannedProperty> Properties { get; private set; } = [];

    /// <summary>
    /// 감싸지 않은 코드가 언제 파일을 읽는지 모르는 앱인가. 패키지와 사용자의 어셈블리는 감싸므로 엔진이 보낸 경로(StubShadow)를 따라간다. ASP.NET Core는 폴더와 이름을 안에서 합쳐 읽지만(설정, 정적 파일)
    /// 폴더를 넘기는 호출을 바꾼다. 그 밖의 공유 프레임워크(Windows Desktop)는 보지 못하고, XmlUrlResolver는 문서 안에 적힌 파일을 읽는다. 알아볼 수 없으면 그렇다고 본다.
    /// </summary>
    public bool ReadsUnseen => resolvesXml || frameworks.Count == 0 || frameworks.Exists(static name => name is not ("Microsoft.NETCore.App" or AspNetCore));

    /// <summary>
    /// 사용자의 테스트가 도는 동안 함께 돌 수 있는가. 엔진은 제 것이 아닌 데에 처음 닿는 호출에서 기다리므로(엔진의 Turn), 그 호출을 볼 수 없는 앱은 안 된다: 언제 파일을 읽는지 모르는 코드, 감쌀 판을 모르는 웹
    /// 서버, 출력 폴더 밖의 훅과 어셈블리. 늘어난 프로세스가 사용자의 코드에 보여도 안 된다(<see cref="Neighbours"/>).
    /// </summary>
    public bool CanRunBeside => !ReadsUnseen && (!IsWeb || WebServer.IsKnown) && Hooks.Outside.Count == 0 && Loads.Sent.Count == 0 && !SeesNeighbours;

    bool IsWeb => frameworks.Contains(AspNetCore);

    /// <summary>사용자가 쓴 코드가 프로세스를 나열하거나 다른 프로그램을 띄우는 앱인가. 읽지 못하면 그렇다고 본다.</summary>
    bool SeesNeighbours
    {
        get
        {
            try
            {
                return projects.Where(file => !tools.Contains(file)).Select(file => Path.Combine(Host.Folder, file)).Where(File.Exists).Any(static file => Neighbours.Of(File.ReadAllBytes(file)) is (true, _) or (_, true));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException)
            {
                return true;
            }
        }
    }

    /// <summary>stub을 만들고 어셈블리를 감싼다. 읽거나 감싸지 못하면 던진다.</summary>
    /// <param name="build">이번 빌드의 기록(<see cref="ProductAssemblies.Projects"/>).</param>
    /// <param name="results">결과 폴더. 출력 폴더 안에 있어도 베끼지 않는다.</param>
    /// <param name="data">자료 파일을 베껴 둘 폴더.</param>
    /// <param name="kept">자료 파일을 다 베꼈을 때 한 번 부른다.</param>
    public static StubApp Prepare(TestHost host, ThisBuild? build, string results, string data, Action? kept)
    {
        StubApp app = new(host, build, results, data, kept);
        try
        {
            DeleteAbandoned(host.Folder);
            app.Make();
            return app;
        }
        catch
        {
            app.Dispose();
            throw;
        }
    }

    void Make()
    {
        AppImage.Content? plain = null;
        Loads = OutsideAssemblies.Of(Host, product, Hooks, tools, image => DiskProbe.Wrap(image, web: IsWeb, definitions: definitions));
        Parallel.Invoke(
            () => plain = Plain(),
            () => (Products, Properties) = ClosedCode.Of(Host.Folder, tools, projects, product.Select(static p => p.File), Host.Loaded),
            () => rest = Rest(),
            () =>
            {
                Stubs = EngineStubs.Of([.. product.Select(static p => p.Image), .. Loads.Builds], definitions);
                swapped = Together.Make(Stubs, Swapped);
            });
        common = plain!.With(rest);
        for (var i = 0; i < Stubs.Count; i++) images[i] = AppImage.Open(Host.Folder, Images[i]);
    }

    /// <summary>준비한 뒤로 출력 폴더의 실행에 쓰이는 파일이 그대로인가. 테스트가 자료 파일을 바꾸는 것은 흔한 일이고, 다시 띄울 호스트도 처음에 베껴 둔 것에서 시작한다.</summary>
    public bool IsCurrent()
    {
        try
        {
            var now = StampsOf(Host.Folder);
            return now.Count == stamps.Count && now.All(f => stamps.TryGetValue(f.Key, out var was) && was == f.Value);
        }
        catch (Exception error) when (IsAccess(error))
        {
            return false;
        }
    }

    static Dictionary<string, (long, DateTime)> StampsOf(string folder) =>
        new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }).Where(static f => AppImage.IsCode(f.Name)).ToDictionary(static f => f.FullName, static f => (f.Length, f.LastWriteTimeUtc), StringComparer.Ordinal);

    /// <summary>
    /// stub 하나의 자리를 처음 내용으로 놓는다. 거기서 돌던 호스트는 끝났어야 한다. 남겨 둔 사본을 되돌리지 못하면(디스크가 모자라거나 다른 프로그램이 파일을 쥐고 있다) 버리고 새 사본을 만든다.
    /// </summary>
    public StubSeat SeatFor(int stub)
    {
        var want = common.With(swapped[stub]);
        if (images[stub] is { } image)
        {
            try
            {
                image.Sync(want, started);
                return new(stub, image.Folder, image.Holders, image.Lock, null);
            }
            catch (Exception error) when (IsAccess(error))
            {
                images[stub] = null;
                image.Abandon();
            }
        }

        // 한 프로세스나, 번호를 따로 세는 컨테이너에서 도는 두 명령이 같은 이름을 쓰면 서로의 사본을 지운다. 그래서 이름은 난수다.
        var folder = Path.TrimEndingDirectorySeparator(Host.Folder) + ResultFormat.CopyMark + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(TokenBytes));
        CodeLock held = new();
        // 사본보다 먼저 만든다. 그래서 임자 파일이 없는 사본은 버려진 것이다.
        copies[folder] = (held, OwnerFile.Take(folder + Owner));
        Directory.CreateDirectory(folder);
        foreach (var name in want.Folders) Directory.CreateDirectory(Path.Combine(folder, name));
        Parallel.ForEach(want.Files, file =>
        {
            var to = Path.Combine(folder, file.Key);
            if (file.Value.Bytes is { } bytes) File.WriteAllBytes(to, bytes);
            else FolderCopy.CopyStable(file.Value.Kept ?? Path.Combine(Host.Folder, file.Key), to);
        });
        return new(stub, folder, null, held, held.Take(folder, want, started));
    }

    /// <summary>그 자리에서, 실행에 쓰이는 파일 가운데 있어야 할 내용이 아닌 것 하나. 없으면 null이다.</summary>
    public string? ChangedIn(StubSeat seat) => seat.Changed ?? AppImage.ChangedCode(seat.Folder, common.With(swapped[seat.Stub]), seat.Lock);

    /// <summary>호스트가 끝난 자리. 새로 만든 사본이면 뒤에서 지운다.</summary>
    public void Leave(StubSeat seat)
    {
        if (copies.TryRemove(seat.Folder, out var copy)) deleting.Enqueue(Task.Run(() => Delete(seat.Folder, copy.Lock, copy.Owner)));
    }

    /// <summary>새로 만든 사본을 지운다. 지우지 못한 것이 있으면 임자 파일을 남겨, 이 프로세스가 끝난 뒤의 명령이 지우게 한다.</summary>
    static void Delete(string folder, CodeLock held, FileStream owner)
    {
        held.Dispose();
        FolderCopy.Delete(folder);
        owner.Dispose();
        if (Directory.Exists(folder)) return;
        try
        {
            File.Delete(folder + Owner);
        }
        catch (Exception error) when (IsAccess(error))
        {
        }
    }

    /// <summary>제품 말고 감쌀 어셈블리의, 출력 폴더에서 본 경로. 아래 폴더도 본다: 운영체제마다 다른 구현(runtimes/win/lib)은 거기 것이 불려 온다. 네이티브 라이브러리도 .dll이고, 리소스 어셈블리에는 코드가 없다.</summary>
    HashSet<string> Others()
    {
        HashSet<string> files = [with(StringComparer.OrdinalIgnoreCase), .. product.Select(static p => p.File)];
        List<string> found = [.. Directory.EnumerateFiles(Host.Folder, "*.dll", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(Host.Folder, file))
            .Where(name => !files.Contains(name) && !tools.Contains(name) && !name.EndsWith(".resources.dll", StringComparison.OrdinalIgnoreCase))];
        return [with(StringComparer.OrdinalIgnoreCase), .. Together.Where(found, name => IsAssembly(Path.Combine(Host.Folder, name)))];
    }

    static bool IsAssembly(string file)
    {
        try
        {
            using var pe = new PEReader(File.OpenRead(file));
            return pe.HasMetadata;
        }
        catch (BadImageFormatException)
        {
            return false;
        }
    }

    /// <summary>출력 폴더에 있는 것을 적는다. 결과를 쓰는 폴더와 링크는 뺀다. 구현 실행이 시작된 뒤에 생긴 것도 뺀다: 거기에 구현의 답이 들어 있으면, 그것과 견주기만 하는 약한 property가 틀린 코드에서 떨어진다.</summary>
    void Collect(DirectoryInfo from)
    {
        files.AddRange(from.EnumerateFiles().Where(file => !FolderCopy.IsBornSince(file, started)).Select(file => Path.GetRelativePath(Host.Folder, file.FullName)));
        foreach (var child in from.EnumerateDirectories())
        {
            if (child.Name is AppImage.Results or "proofmark" || child.LinkTarget is not null || string.Equals(child.FullName, results, StringComparison.OrdinalIgnoreCase) || FolderCopy.IsBornSince(child, started)) continue;
            folders.Add(Path.GetRelativePath(Host.Folder, child.FullName));
            Collect(child);
        }
    }

    /// <summary>
    /// 자료 파일의 내용을 지금의 것으로 정한다. 사본은 테스트가 도는 동안 만드므로, 그때 읽으면 같은 코드의 판정이 언제 읽었는지에 따라 달라진다. 남겨 둔 사본에 같은 것이 있어 보이면 해시만 적고, 아니면 베껴 둔다.
    /// </summary>
    Dictionary<string, AppImage.Part> Keep()
    {
        Directory.CreateDirectory(data);
        return Together.Make([.. files.Index().Where(static f => !AppImage.IsCode(f.Item) && !f.Item.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase))], f => KeyValuePair.Create(f.Item, Kept(f.Index, f.Item)))
            .ToDictionary(AppImage.Names);

        AppImage.Part Kept(int index, string name)
        {
            FileInfo file = new(Path.Combine(Host.Folder, name));
            if (Images.All(image => new FileInfo(Path.Combine(AppImage.FolderOf(Host.Folder, image), name)) is { Exists: true } copy && copy.Length == file.Length && copy.LastWriteTimeUtc == file.LastWriteTimeUtc))
                return AppImage.PartOf(file, null);
            var copied = Path.Combine(data, index.ToString(CultureInfo.InvariantCulture));
            FolderCopy.CopyShared(file.FullName, copied);
            return AppImage.PartOf(new(copied), null) with { Kept = copied };
        }
    }

    /// <summary>출력 폴더에서 그대로 옮길 것. 처음부터 있던 파일을 구현이 고친 뒤에야 베낀 것은 옮기고, 읽으면 엔진이 앞 실행의 흔적으로 센다(DiskTrace).</summary>
    AppImage.Content Plain()
    {
        HashSet<string> elsewhere = [with(StringComparer.OrdinalIgnoreCase), .. others, .. product.Select(static p => p.File), .. Hooks.Configs.Select(static c => c.Name), .. kept.Keys];
        return new AppImage.Content(Together.Make([.. files.Where(name => !elsewhere.Contains(name))], name => KeyValuePair.Create(name, AppImage.PartOf(new(Path.Combine(Host.Folder, name)), null))).ToDictionary(AppImage.Names), folders).With(kept);
    }

    /// <summary>감싼 어셈블리(제품이 아닌 사용자의 것, 패키지, 훅, 밖에서 불러온 것, 웹 서버)와 훅을 뺀 설정. stub마다 같다.</summary>
    KeyValuePair<string, AppImage.Part>[] Rest()
    {
        List<(string Name, string From, byte[] Image)> files =
        [
            .. Together.Make([.. others.Select(name => (Name: name, From: Path.Combine(Host.Folder, name))).Concat(Hooks.Files)], f => (f.Name, f.From, Wrap(f.Name, File.ReadAllBytes(f.From)))),
            .. Together.Make([.. tools.Where(name => name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(Host.Folder, name)))], Tool).Where(static f => f.Image.Length > 0),
            .. Loads.Files, .. Hooks.Configs.Select(c => (c.Name, Path.Combine(Host.Folder, c.Name), c.Bytes)), .. IsWeb ? WebServer.Of(Host) : [],
        ];
        return Together.Make(files, static f => KeyValuePair.Create(f.Name, AppImage.PartOf(new(f.From), f.Image)));
    }

    /// <summary>
    /// 테스트 도구에서는 프로세스를 끝내는 것만 감싼다. xUnit의 실행기는 앱이 끝나고 11초 뒤에도 프로세스가 살아 있으면 끝내는데, 그때 엔진이 가리고 있을 수 있다. 그런 호출이 없는 도구면 비어 있다.
    /// </summary>
    (string Name, string From, byte[] Image) Tool(string name)
    {
        var from = Path.Combine(Host.Folder, name);
        var image = File.ReadAllBytes(from);
        var wrapped = DiskProbe.Wrap(image, DriverPart.Tool);
        return (name, from, wrapped == image ? [] : wrapped);
    }

    /// <summary>stub 하나의 제품 어셈블리를 감싼 것. 밖에서 불러오는 제품의 사본도 함께다.</summary>
    KeyValuePair<string, AppImage.Part>[] Swapped(EngineStub stub)
    {
        var made = Together.Make([.. product.Index()], p => KeyValuePair.Create(p.Item.File, AppImage.PartOf(new(Path.Combine(Host.Folder, p.Item.File)), Wrap(p.Item.File, stub.Assemblies[p.Index].Image))));
        return [.. made, .. Loads.Products.Select(copy => KeyValuePair.Create(copy.Name, AppImage.PartOf(new(copy.From), copy.Product < made.Length ? made[copy.Product].Value.Bytes : Wrap(Path.GetFileName(copy.Name), stub.Assemblies[copy.Product].Image))))];
    }

    /// <summary>파일 API가 있는 네임스페이스를 참조하지 않는 것은 메타데이터만 보고 읽은 그대로 둔다. 사용자가 쓴 어셈블리에서는 끝없는 재귀와 정적 생성자도 본다.</summary>
    byte[] Wrap(string file, byte[] image)
    {
        try
        {
            if (DiskProbe.ResolvesXml(image)) resolvesXml = true;
            var wrapped = DiskProbe.Wrap(image, drivers.GetValueOrDefault(file), IsWeb, definitions);
            if (WebServer.IsEventLog(file)) wrapped = DiskProbe.Quiet(wrapped);
            return projects.Contains(Path.GetFileNameWithoutExtension(file) + ".dll") ? StackGuard.Watch(StaticWatch.Watch(DiskProbe.Thaw(wrapped))) : wrapped;
        }
        catch (Exception error) when (error is BadImageFormatException or InvalidOperationException or ArgumentException or OverflowException or IndexOutOfRangeException)
        {
            throw new InvalidOperationException($"Proofmark cannot watch what {file} does outside the tests, and a stub could make it damage data: {error.Message}", error);
        }
    }

    /// <summary>앱이 도는 공유 프레임워크의 이름. 알아볼 수 없으면 비어 있다.</summary>
    static List<string> FrameworksOf(TestHost host)
    {
        try
        {
            using var config = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(host.Folder, host.App + ".runtimeconfig.json")));
            var options = config.RootElement.GetProperty("runtimeOptions");
            List<JsonElement> found = [];
            if (options.TryGetProperty("framework", out var one)) found.Add(one);
            foreach (var name in (string[])["frameworks", "includedFrameworks"])
                if (options.TryGetProperty(name, out var many)) found.AddRange(many.EnumerateArray());
            return [.. found.Select(static f => f.GetProperty("name").GetString() ?? "")];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return [];
        }
    }

    /// <summary>끊긴 명령이 남긴 사본을 지운다. 임자가 살아 있으면 그대로 둔다.</summary>
    static void DeleteAbandoned(string folder)
    {
        folder = Path.TrimEndingDirectorySeparator(folder);
        var mark = Path.GetFileName(folder) + ResultFormat.CopyMark;
        foreach (var copy in Directory.EnumerateDirectories(Path.GetDirectoryName(folder)!, mark + "*"))
        {
            var token = Path.GetFileName(copy)[mark.Length..];
            if (token.Length != 2 * TokenBytes || !token.All(char.IsAsciiHexDigitLower)) continue;
            try
            {
                if (File.Exists(copy + Owner) && !OwnerFile.IsAbandoned(copy + Owner)) continue;
                FolderCopy.Delete(copy);
                if (!Directory.Exists(copy)) File.Delete(copy + Owner);
            }
            catch (Exception error) when (IsAccess(error))
            {
                // 다른 명령이 같은 것을 치우는 중이거나 볼 수 없다.
            }
        }
    }

    static bool IsAccess(Exception error) => (error is AggregateException many ? many.Flatten().InnerExceptions[0] : error) is IOException or UnauthorizedAccessException;

    public void Dispose()
    {
        foreach (var (folder, copy) in copies) Delete(folder, copy.Lock, copy.Owner);
        copies.Clear();
        Task.WaitAll([.. deleting]);
        foreach (var image in images)
        {
            image?.Tidy();
            image?.Dispose();
        }

        Array.Clear(images);
        FolderCopy.Delete(data);
    }
}
