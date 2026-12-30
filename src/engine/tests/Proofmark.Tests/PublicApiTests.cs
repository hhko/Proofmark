using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Proofmark.Tests;

/// <summary>
/// git으로 관리하는 공개 API 전체 목록 public-api.txt(#137, Q467). 컴파일한 Proofmark.dll의 공개·보호 형식과 멤버를 숨긴 진입점까지 C# 선언
/// 모양으로 한 줄에 하나씩 싣는다. 엔진 빌드가 어셈블리와 견주어 다르면 PML003으로 멈추고, llms.txt와 함께 다시 쓰는 명령을 알려 준다.
/// 커밋한 목록의 기준은 테스트가 리플렉션으로 따로 만들고, 엔진에 없는 모양(보호 멤버, 이벤트, 제약 등)은 손으로 쓴 선언과 견준다.
/// 빌드 검사는 엔진 소스를 임시 폴더에 복사해 거기서 알려 준 명령을 그대로 돌린다. 저장소 파일은 건드리지 않는다.
/// 형식 이름에 네임스페이스를 붙일지, 들여쓰기와 중괄호, 머리글은 구현이 정하므로 견주기 전에 맞춘다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class PublicApiTests
{
    const string EngineProject = "src/engine/src/Proofmark.csproj";

    const string UpdateCommand = "dotnet build src/engine/src/Proofmark.csproj -p:UpdateLlmsTxt=true";

    const string MissingList = "public-api.txt does not exist. It must be committed at src/engine/src/public-api.txt.";

    /// <summary>선언 줄에서 접근 한정자 뒤에 올 수 있는 한정자. static만 따로 견준다.</summary>
    const string OtherModifiers = "(?:(?:override|virtual|sealed|abstract|readonly|new|partial|async|extern|unsafe) )*";

    static readonly string EngineSource = Path.Combine(PackageTests.RepositoryRoot(), "src", "engine", "src");

    static readonly string PublicApi = Path.Combine(EngineSource, "public-api.txt");

    /// <summary>엔진 소스의 사본. 저장소와 같은 폴더 구조라서 알려 준 명령이 그대로 돈다.</summary>
    static DirectoryInfo? copy;

    [ClassInitialize]
    public static void CopyEngine(TestContext _)
    {
        copy = Directory.CreateTempSubdirectory("proofmark-public-api-");
        var root = PackageTests.RepositoryRoot();
        foreach (var name in (string[])["Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "global.json", "nuget.config", ".editorconfig"])
            if (File.Exists(Path.Combine(root, name))) File.Copy(Path.Combine(root, name), InCopy(name));
        foreach (var folder in (string[])["src/engine/src", "src/engine/gen", "src/engine/build", "tools/StyleAnalyzers"])
            CopyFolder(new(Path.Combine(root, folder)), InCopy(folder));
    }

    [ClassCleanup]
    public static void DeleteCopy()
    {
        try
        {
            copy?.Delete(recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // 임시 폴더다. 지우지 못해도 결과에 영향이 없다.
        }
    }

    /// <summary>테스트마다 사본의 엔진 소스를 저장소와 같게 되돌린다. obj는 남겨 다음 빌드가 빠르다.</summary>
    [TestInitialize]
    public void RestoreCopy()
    {
        foreach (var file in Directory.EnumerateFiles(InCopy("src/engine/src"), "*Probe.cs")) File.Delete(file);
        File.Delete(CopiedList);
        foreach (var file in Directory.EnumerateFiles(EngineSource)) File.WriteAllBytes(InCopy("src/engine/src/" + Path.GetFileName(file)), File.ReadAllBytes(file));
    }

    static string CopiedList => InCopy("src/engine/src/public-api.txt");

    static string CopiedLlmsTxt => InCopy("src/engine/src/llms.txt");

    /// <summary>
    /// 어셈블리의 공개·보호 형식과 멤버마다 선언 한 줄이 있고, 그 밖의 선언 줄은 없다. 숨긴 형식과 멤버, 컴파일러가 만든 것(매개변수 없는 생성자,
    /// record의 같음 비교)도 공개 API다. 반환 형식, null 허용 표기, 기본 인수 값, 상수 값, get/set/init까지 견준다.
    /// </summary>
    [TestMethod]
    public void Committed_list_has_one_line_for_every_public_type_and_member()
    {
        var expected = ReflectedApi();
        Assert.IsGreaterThan(40, expected.Count, "The reflection scan found too few entries; the scan itself is broken.");
        Assert.IsTrue(File.Exists(PublicApi), MissingList);
        var declarations = Lines(File.ReadAllText(PublicApi)).Where(IsDeclaration).ToList();

        List<string> problems = [];
        foreach (var group in expected.GroupBy(e => e, StringComparer.Ordinal))
        {
            var pattern = new Regex(group.Key);
            var found = declarations.Count(pattern.IsMatch);
            if (found != group.Count()) problems.Add($"expected {group.Count()} line(s), found {found}: {Readable(group.Key)}");
        }

        var patterns = expected.Distinct(StringComparer.Ordinal).Select(e => new Regex(e)).ToList();
        problems.AddRange(declarations.Where(l => !patterns.Any(p => p.IsMatch(l))).Select(l => "not in the assembly's public API: " + l));

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    /// <summary>생성된 코드만 부르는 숨긴 공개 진입점. llms.txt에는 없으므로 이 목록에서만 사라진 것이 보인다.</summary>
    [TestMethod]
    public void Committed_list_shows_the_hidden_entry_points()
    {
        Assert.IsTrue(File.Exists(PublicApi), MissingList);

        AssertListed(Lines(File.ReadAllText(PublicApi)),
        [
            "public static class PropertyEntry",
            "public static void Check(string propertyId, Action<Drawer> body, PropertyOptions? options, Assembly? owner = null)",
            "public static Task CheckAsync(string propertyId, Func<Drawer, CancellationToken, Task> body, PropertyOptions? options, CancellationToken cancellationToken, Assembly? owner = null)",
            "public static class PropertyRegistry",
            "public static void Register(Assembly owner, string propertyId)",
            "public static void Register(Assembly owner, string propertyId, string codeHash)",
            "public static void Register(Assembly owner, string propertyId, string? codeHash, string[] covers)",
            "public static void MarkAnalyzersOff(Assembly owner, string buildProperty)",
            "public static void IsolateCases(Assembly owner, Func<Func<Exception?>> isolate)",
        ]);
    }

    /// <summary>
    /// 호출하는 쪽에 영향이 있는 특성(특성을 붙일 수 있는 자리와 횟수)은 싣고, 구현과 컴파일러의 특성, C#으로 부를 수 없는 이름은 싣지 않는다.
    /// </summary>
    [TestMethod]
    public void Committed_list_shows_only_attributes_that_matter_to_callers()
    {
        Assert.IsTrue(File.Exists(PublicApi), MissingList);
        var text = File.ReadAllText(PublicApi);

        var usages = Lines(text).Where(l => l.Contains("AttributeUsage", StringComparison.Ordinal)).ToList();
        Assert.HasCount(2, usages, "RequirementAttribute and PropositionAttribute each declare AttributeUsage.");
        Assert.AreEqual(1, usages.Count(u => u.Contains("AllowMultiple = true", StringComparison.Ordinal)), string.Join(Environment.NewLine, usages));

        string[] noise = ["StackTraceHidden", "NullableContext", "NullableAttribute", "Nullable(", "CompilerGenerated", "AsyncStateMachine", "IsReadOnly", "DebuggerBrowsable", "IsExternalInit", "<Clone>$", "InternalsVisibleTo"];
        var found = noise.Where(n => text.Contains(n, StringComparison.Ordinal)).ToList();
        Assert.IsEmpty(found, "The list must leave out implementation attributes and unspeakable names: " + string.Join(", ", found));
    }

    /// <summary>줄 끝은 LF, 끝은 줄바꿈 하나, BOM 없음. 머리글에 시각, 버전, 커밋, 경로처럼 실행마다 바뀌는 값이 없다.</summary>
    [TestMethod]
    public void Committed_list_has_stable_bytes()
    {
        Assert.IsTrue(File.Exists(PublicApi), MissingList);
        var bytes = File.ReadAllBytes(PublicApi);
        var text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);

        Assert.IsFalse(bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble), "The file starts with a byte order mark.");
        Assert.IsFalse(text.Contains('\r', StringComparison.Ordinal), "Line endings must be LF.");
        Assert.IsTrue(text.EndsWith('\n'), "The file must end with a line feed.");
        Assert.IsFalse(text.EndsWith("\n\n", StringComparison.Ordinal), "The file ends with an empty line.");

        var lines = text.Split('\n');
        var header = lines.TakeWhile(l => !IsDeclaration(Normalize(l))).ToList();
        Assert.IsLessThan(lines.Length, header.Count, "No declaration line was found, so there is no header to check.");
        (string What, string Pattern)[] volatiles =
        [
            ("a date", @"\d{4}[-/.]\d{1,2}[-/.]\d{1,2}"),
            ("a time", @"\d{1,2}:\d{2}"),
            ("a version", @"\d+\.\d+\.\d+"),
            ("a commit", @"\b(?=[0-9a-f]*\d)(?=[0-9a-f]*[a-f])[0-9a-f]{7,40}\b"),
            ("an absolute path", @"(?<![\w:/])(?:[A-Za-z]:[\\/]|/(?:home|Users|tmp|usr|root|var)/)"),
        ];
        var found = volatiles.Where(v => header.Any(l => Regex.IsMatch(l, v.Pattern))).Select(v => v.What).ToList();
        Assert.IsEmpty(found, $"The header holds {string.Join(", ", found)}, which changes from run to run:{Environment.NewLine}{string.Join(Environment.NewLine, header)}");
    }

    /// <summary>
    /// 목록이 없으면 빌드가 멈추고 다시 만드는 명령을 알려 준다. 그 명령을 그대로 돌리면 커밋한 것과 같은 바이트가 나오고, Release로 만들어도 같다.
    /// Release에는 InternalsVisibleTo가 없고 최적화가 켜져 어셈블리가 다르다. 사본의 경로도 저장소와 다르다.
    /// </summary>
    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Missing_list_fails_the_build_and_the_command_writes_the_same_bytes_in_Debug_and_Release()
    {
        File.Delete(CopiedList);
        AssertDrift(Build($"dotnet build {EngineProject}"), "public-api.txt is missing");

        var debug = Update();
        File.Delete(CopiedList);
        var release = Update(" -c Release");

        AssertSameBytes(debug, release, "Debug and Release builds wrote different lists.");
        Assert.IsTrue(File.Exists(PublicApi), MissingList);
        AssertSameBytes(File.ReadAllBytes(PublicApi), debug, "The regenerated list differs from the committed one.");
    }

    /// <summary>
    /// 명령 하나가 llms.txt와 public-api.txt를 함께 맞추고, 그 뒤의 빌드는 통과한다. 엔진에 아직 없는 모양의 선언도 C#에 쓴 그대로 실린다.
    /// </summary>
    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void One_command_brings_both_files_up_to_date_with_every_kind_of_declaration()
    {
        WriteCopy("ShapesProbe.cs", ShapesProbe);

        var lines = Lines(Encoding.UTF8.GetString(Update()));

        Assert.Contains("VisibleProbe", File.ReadAllText(CopiedLlmsTxt), "The command did not rewrite llms.txt.");
        AssertListed(lines,
        [
            "public static class VisibleProbe",
            "public static int Zero()",
            // 제약, 기반 형식, 인터페이스는 형식의 줄에 있다.
            "public abstract class ShapesProbe<TKey> : ShapesProbeBase, IDisposable where TKey : notnull, IComparable<TKey>",
            "public const string Separator = \"a\\\"b\\\\\\n\"",
            "public const double Ratio = 1.5",
            "public const ProbeKind Preferred = ProbeKind.Second",
            "public static readonly int Limit",
            // 보호 멤버는 상속하는 쪽에 공개된 API다.
            "protected ShapesProbe(string name)",
            "public string Name { get; protected set; }",
            "public required string Title { get; init; }",
            "public event EventHandler? Changed",
            "public string this[int index] { get; }",
            "public static explicit operator int(ShapesProbe<TKey> probe)",
            "protected internal virtual void Shared()",
            "protected abstract Task<TResult?> RunAsync<TResult>(TKey key, CancellationToken cancellationToken = default) where TResult : class, new()",
            "public bool TryRead(in int start, ref int position, out string? text)",
            "public static int Sum(params ReadOnlySpan<int> values)",
            "public (int First, string? Second) Pair()",
            "public IReadOnlyDictionary<string, List<string?>> Table()",
            "public void Greet(string? greeting = \"hi\", ProbeKind kind = ProbeKind.First, double ratio = 0.5, bool loud = true, char end = '!')",
            "public void Old()",
            "public void Dispose()",
            "protected class Guarded",
            "public int Depth { get; }",
            "public enum ProbeKind",
            "First = 1",
            "Second = 2",
            "public delegate int ProbeCallback(string? text, int count = 3)",
            "public interface IProbe<out T>",
            "public readonly struct ProbePoint",
        ]);
        Assert.IsTrue(lines.Any(l => l.Contains("Obsolete", StringComparison.Ordinal) && l.Contains("Use Table.", StringComparison.Ordinal)), "Obsolete changes what callers see when they compile, so the list must show it.");
        Assert.IsEmpty(lines.Where(l => Regex.IsMatch(l, @"\b(?:Narrow|Inside|ProbeSecret|StackTraceHidden)\b")).ToList(), "Internal and private protected members and implementation attributes are not public API.");

        var (exitCode, log) = Build($"dotnet build {EngineProject}");
        Assert.AreEqual(0, exitCode, "The build still fails after the update command." + Environment.NewLine + log);
    }

    /// <summary>
    /// 공개 API의 변화마다 빌드가 멈추고, 목록의 두 버전을 비교하면 그 변화의 줄만 보인다. 변화를 한 번에 담아 빌드를 줄이고, 변화마다 사라진 줄과
    /// 생긴 줄을 따로 견준다. 소스에서 선언의 순서와 파일 이름을 바꾼 것은 보이지 않는다(컴파일 항목의 순서는 OS마다 다를 수 있다).
    /// 숨긴 진입점의 삭제는 실제 엔진의 것으로 본다. 탐침의 형식은 모두 숨겼으므로, 갱신해도 llms.txt는 한 바이트도 바뀌지 않는다(Q429).
    /// </summary>
    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Every_kind_of_change_fails_the_build_and_shows_as_its_own_lines()
    {
        WriteCopy("ZProbe.cs", ChangesProbeBefore);
        var before = Lines(Encoding.UTF8.GetString(Update()));
        AssertLlmsTxtUnchanged("a hidden type was added");

        File.Delete(InCopy("src/engine/src/ZProbe.cs"));
        WriteCopy("AProbe.cs", ChangesProbeAfter);
        var registry = File.ReadAllText(InCopy("src/engine/src/PropertyRegistry.cs"));
        const string hidden = "public static void MarkAnalyzersOff(";
        Assert.Contains(hidden, registry, "The probe hides PropertyRegistry.MarkAnalyzersOff; update the test if it moved.");
        WriteCopy("PropertyRegistry.cs", registry.Replace(hidden, "internal static void MarkAnalyzersOff(", StringComparison.Ordinal));

        AssertDrift(Build($"dotnet build {EngineProject}"), "public declarations changed");
        AssertDrift(Build($"dotnet build {EngineProject}"), "nothing was fixed since the last failed build");

        var updated = Encoding.UTF8.GetString(Update());
        var after = Lines(updated);
        AssertLlmsTxtUnchanged("hidden types and members were added, changed and removed");

        (string What, string? Before, string? After)[] changes =
        [
            ("added member", null, "public void Added()"),
            ("removed member", "public void Removed()", null),
            ("renamed member", "public void OldName()", "public void NewName()"),
            ("changed return type", "public int Answer()", "public long Answer()"),
            ("changed default value", "public void Step(int size = 1)", "public void Step(int size = 2)"),
            ("renamed parameter", "public void Move(int left)", "public void Move(int right)"),
            ("removed init", "public int Count { get; init; }", "public int Count { get; }"),
            ("changed nullability", "public string? Note()", "public string Note()"),
            ("changed constant", "public const int Limit = 10", "public const int Limit = 11"),
            ("changed constraint", "public void Use<T>() where T : class", "public void Use<T>() where T : struct"),
            ("changed protected member", "protected void Guard()", "protected void Guard(int level)"),
            ("changed enum value", "High = 2", "High = 3"),
            ("removed hidden entry point", "public static void MarkAnalyzersOff(Assembly owner, string buildProperty)", null),
        ];
        var removed = Minus(before, after);
        var added = Minus(after, before);
        List<string> problems = [];
        foreach (var (what, old, now) in changes)
        {
            if (old is not null && !removed.Any(l => Declares(l, old))) problems.Add($"{what}: no removed line for {old}");
            if (now is not null && !added.Any(l => Declares(l, now))) problems.Add($"{what}: no added line for {now}");
        }

        problems.AddRange(removed.Where(l => !changes.Any(c => c.Before is { } old && Declares(l, old))).Select(l => "unrelated line removed: " + l));
        problems.AddRange(added.Where(l => !changes.Any(c => c.After is { } now && Declares(l, now))).Select(l => "unrelated line added: " + l));
        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
        Assert.AreEqual(string.Join('\n', Minus(before, removed)), string.Join('\n', Minus(after, added)), "Unchanged declarations moved although only their order in the source changed.");

        // 비교가 이름이나 줄 수가 아니라 글 전체를 보는지, 기본값 한 글자만 낡은 목록으로 확인한다.
        Assert.Contains("size = 2", updated);
        File.WriteAllText(CopiedList, updated.Replace("size = 2", "size = 1", StringComparison.Ordinal));
        AssertDrift(Build($"dotnet build {EngineProject}"), "one default value differs");
    }

    /// <summary>
    /// 선언의 안쪽과 어셈블리에 붙어 사용자의 빌드를 바꾸는 특성도 보인다. 형식 매개변수의 DynamicallyAccessedMembers는 AOT로 게시하는
    /// 사용자에게 경고를 만들고, 속성의 null 특성과 접근자의 특성, 대리자의 반환 특성, 어셈블리의 Experimental은 컴파일 결과를 바꾼다.
    /// 어디에 어떤 모양으로 쓸지는 구현이 정하므로, 자리마다 다른 값을 넣고 그 값이 목록에 있는지 본다.
    /// </summary>
    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void List_shows_caller_attributes_on_type_parameters_accessors_delegate_returns_and_the_assembly()
    {
        WriteCopy("AttributesProbe.cs", AttributesProbe);

        var text = Encoding.UTF8.GetString(Update());

        (string Where, string Marker)[] expected =
        [
            ("type parameter of a type", "DynamicallyAccessedMemberTypes.PublicMethods"),
            ("type parameter of a method", "DynamicallyAccessedMemberTypes.PublicProperties"),
            ("type parameter of a delegate", "DynamicallyAccessedMemberTypes.PublicEvents"),
            ("parameter", "DynamicallyAccessedMemberTypes.PublicFields"),
            ("getter", "getter probe"),
            ("setter", "setter probe"),
            ("property that may return null", "MaybeNull"),
            ("property that accepts null", "AllowNull"),
            ("return value of a delegate", "NotNullIfNotNull"),
            ("assembly", "PROBE001"),
        ];
        var missing = expected.Where(e => !text.Contains(e.Marker, StringComparison.Ordinal)).Select(e => $"{e.Where}: {e.Marker}").ToList();
        Assert.IsEmpty(missing, $"These attributes change how callers compile, but the list does not show them:{Environment.NewLine}{string.Join(Environment.NewLine, missing)}");
    }

    /// <summary>
    /// 어긋난 목록은 파일의 수정 시각과 관계없이 빌드를 멈춘다. 백업을 되돌리거나 시각을 지키며 복사하면, 내용은 낡았는데 시각은 마지막
    /// 검사보다 앞선 파일이 생긴다. 갱신 명령도 그 파일을 고쳐야 한다.
    /// </summary>
    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Stale_list_with_an_old_timestamp_still_fails_the_build_and_is_rewritten()
    {
        var current = Encoding.UTF8.GetString(Update());
        const string entry = "MarkAnalyzersOff(";
        Assert.Contains(entry, current);
        File.WriteAllText(CopiedList, current.Replace(entry, "OldMarkAnalyzersOff(", StringComparison.Ordinal));
        File.SetLastWriteTimeUtc(CopiedList, DateTime.UtcNow.AddDays(-1));

        var check = Build($"dotnet build {EngineProject}");
        var updated = Encoding.UTF8.GetString(Update());

        AssertDrift(check, "public-api.txt is stale but older than the last check");
        Assert.AreEqual(current, updated, "The update command left a stale list whose timestamp is older than the last check.");
    }

    const string AttributesProbe = """
        using System.ComponentModel;
        using System.Diagnostics.CodeAnalysis;

        [assembly: Experimental("PROBE001")]

        namespace Proofmark;

        [EditorBrowsable(EditorBrowsableState.Never)]
        public class AttributesProbe<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)] T>
        {
            public void Use<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TOther>() => _ = typeof(TOther);

            public void Take([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields)] Type type) => _ = type;

            public int Level
            {
                [RequiresUnreferencedCode("getter probe")]
                get;
                [Obsolete("setter probe")]
                set;
            }

            [MaybeNull]
            public T Last { get; set; } = default!;

            [AllowNull]
            public string Label
            {
                get;
                set => field = value ?? "";
            } = "";
        }

        [EditorBrowsable(EditorBrowsableState.Never)]
        [return: NotNullIfNotNull(nameof(text))]
        public delegate string? AttributesCallback<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicEvents)] T>(string? text);

        """;

    const string ShapesProbe = """
        using System.ComponentModel;
        using System.Diagnostics;

        namespace Proofmark;

        /// <summary>Visible probe for the public API test.</summary>
        public static class VisibleProbe
        {
            /// <summary>Returns zero.</summary>
            public static int Zero() => 0;
        }

        [EditorBrowsable(EditorBrowsableState.Never)]
        public abstract class ShapesProbeBase;

        [EditorBrowsable(EditorBrowsableState.Never)]
        public abstract class ShapesProbe<TKey> : ShapesProbeBase, IDisposable where TKey : notnull, IComparable<TKey>
        {
            public const string Separator = "a\"b\\\n";
            public const double Ratio = 1.5;
            public const ProbeKind Preferred = ProbeKind.Second;
            public static readonly int Limit = 3;

            protected ShapesProbe(string name)
            {
                ArgumentNullException.ThrowIfNull(name);
                Name = name;
            }

            public string Name { get; protected set; }

            public required string Title { get; init; }

            public event EventHandler? Changed;

            public string this[int index] => Name + index;

            public static explicit operator int(ShapesProbe<TKey> probe) => probe.Name.Length;

            protected internal virtual void Shared() => Changed?.Invoke(this, EventArgs.Empty);

            private protected void Narrow() => Shared();

            internal void Inside() => Narrow();

            protected abstract Task<TResult?> RunAsync<TResult>(TKey key, CancellationToken cancellationToken = default) where TResult : class, new();

            public bool TryRead(in int start, ref int position, out string? text)
            {
                position += start;
                text = null;
                return false;
            }

            public static int Sum(params ReadOnlySpan<int> values) => values.Length;

            public (int First, string? Second) Pair() => (Name.Length, null);

            public IReadOnlyDictionary<string, List<string?>> Table() => new Dictionary<string, List<string?>> { [Name] = [null] };

            public void Greet(string? greeting = "hi", ProbeKind kind = ProbeKind.First, double ratio = 0.5, bool loud = true, char end = '!') => Name = $"{greeting}{kind}{ratio}{loud}{end}";

            [Obsolete("Use Table.")]
            [StackTraceHidden]
            public void Old() => Shared();

            public void Dispose() => GC.SuppressFinalize(this);

            protected class Guarded
            {
                public int Depth => 1;
            }
        }

        [EditorBrowsable(EditorBrowsableState.Never)]
        public enum ProbeKind
        {
            First = 1,
            Second = 2,
        }

        [EditorBrowsable(EditorBrowsableState.Never)]
        public delegate int ProbeCallback(string? text, int count = 3);

        [EditorBrowsable(EditorBrowsableState.Never)]
        public interface IProbe<out T>
        {
            T Value { get; }
        }

        [EditorBrowsable(EditorBrowsableState.Never)]
        public readonly struct ProbePoint
        {
            public int X { get; init; }
        }

        internal sealed class ProbeSecret
        {
            public int Value => 1;
        }

        """;

    const string ChangesProbeBefore = """
        using System.ComponentModel;

        namespace Proofmark;

        [EditorBrowsable(EditorBrowsableState.Never)]
        public class ChangesProbe
        {
            public const int Limit = 10;
            public void Stays() => Guard();
            public void StaysToo() => Guard();
            public void Removed() => Guard();
            public void OldName() => Guard();
            public int Answer() => 42;
            public void Step(int size = 1) => Move(size);
            public void Move(int left) => Step(left);
            public int Count { get; init; }
            public string? Note() => null;
            public void Use<T>() where T : class => Guard();
            protected void Guard() => Stays();
        }

        [EditorBrowsable(EditorBrowsableState.Never)]
        public enum ProbeLevel
        {
            Low = 1,
            High = 2,
        }

        """;

    /// <summary>앞의 탐침에 변화를 하나씩 넣고, 남은 선언과 형식의 순서를 뒤집은 것.</summary>
    const string ChangesProbeAfter = """
        using System.ComponentModel;

        namespace Proofmark;

        [EditorBrowsable(EditorBrowsableState.Never)]
        public enum ProbeLevel
        {
            Low = 1,
            High = 3,
        }

        [EditorBrowsable(EditorBrowsableState.Never)]
        public class ChangesProbe
        {
            protected void Guard(int level) => Move(level);
            public void Use<T>() where T : struct => Guard(1);
            public string Note() => "";
            public int Count { get; }
            public void Move(int right) => Step(right);
            public void Step(int size = 2) => Move(size);
            public long Answer() => 42;
            public void NewName() => Guard(1);
            public void StaysToo() => Guard(1);
            public void Stays() => Guard(1);
            public void Added() => Guard(1);
            public const int Limit = 11;
        }

        """;

    /// <summary>알려 준 갱신 명령을 사본에서 그대로 돌리고, 쓴 목록의 바이트를 돌려준다.</summary>
    static byte[] Update(string options = "")
    {
        var (exitCode, log) = Build(UpdateCommand + options);
        Assert.AreEqual(0, exitCode, log);
        Assert.IsTrue(File.Exists(CopiedList), $"'{UpdateCommand}{options}' did not write public-api.txt.");
        return File.ReadAllBytes(CopiedList);
    }

    /// <summary>빌드가 PML003으로 멈추고, 그 줄이 목록의 이름과 다시 만드는 명령 전체를 담는다.</summary>
    static void AssertDrift((int ExitCode, string Log) build, string why)
    {
        Assert.AreNotEqual(0, build.ExitCode, $"The build passed although {why}.{Environment.NewLine}{build.Log}");
        var errors = build.Log.Split('\n').Select(l => l.Trim()).Where(l => l.Contains(": error ", StringComparison.Ordinal)).Distinct().ToList();
        Assert.IsTrue(
            errors.Any(e => e.Contains(": error PML003:", StringComparison.Ordinal) && e.Contains("public-api.txt", StringComparison.Ordinal) && e.Contains(UpdateCommand, StringComparison.Ordinal)),
            $"No PML003 error names public-api.txt and '{UpdateCommand}' although {why}. Errors:{Environment.NewLine}{string.Join(Environment.NewLine, errors)}");
    }

    /// <summary>갱신한 뒤의 llms.txt가 저장소의 것과 같다. 빌드의 어느 단계가 먼저 멈추는지에 기대지 않는다.</summary>
    static void AssertLlmsTxtUnchanged(string why) =>
        AssertSameBytes(File.ReadAllBytes(Path.Combine(EngineSource, "llms.txt")), File.ReadAllBytes(CopiedLlmsTxt), $"llms.txt leaves out hidden entry points, but it changed although only {why}.");

    /// <summary>글로 먼저 견주어 다른 곳을 보이고, BOM처럼 글에 드러나지 않는 차이는 바이트로 본다.</summary>
    static void AssertSameBytes(byte[] expected, byte[] actual, string message)
    {
        Assert.AreEqual(Encoding.UTF8.GetString(expected), Encoding.UTF8.GetString(actual), message);
        Assert.IsTrue(expected.AsSpan().SequenceEqual(actual), message);
    }

    static (int ExitCode, string Log) Build(string command)
    {
        var words = command.Split(' ');
        var start = new ProcessStartInfo(words[0])
        {
            WorkingDirectory = InCopy("."),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        // 오류 줄을 읽으므로 SDK 메시지를 영어로 고정한다. 사본은 git 저장소가 아니므로 MinVer가 버전을 찾지 않게 한다.
        start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
        start.Environment["MinVerSkip"] = "true";
        foreach (var argument in (string[])[.. words[1..], "--disable-build-servers", "-nodeReuse:false"]) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, stdout.Result + stderr);
    }

    static string InCopy(string path) => Path.Combine((copy ?? throw new InvalidOperationException("ClassInitialize did not run.")).FullName, path);

    static void WriteCopy(string name, string text) => File.WriteAllText(InCopy("src/engine/src/" + name), text.ReplaceLineEndings("\n"));

    static void CopyFolder(DirectoryInfo from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in from.EnumerateFiles()) file.CopyTo(Path.Combine(to, file.Name));
        foreach (var folder in from.EnumerateDirectories().Where(d => d.Name is not ("bin" or "obj"))) CopyFolder(folder, Path.Combine(to, folder.Name));
    }

    static void AssertListed(List<string> lines, string[] declarations)
    {
        var missing = declarations.Where(d => !lines.Any(l => Declares(l, d))).ToList();
        Assert.IsEmpty(missing, $"Not listed as a declaration on one line:{Environment.NewLine}{string.Join(Environment.NewLine, missing)}{Environment.NewLine}--- list ---{Environment.NewLine}{string.Join(Environment.NewLine, lines)}");
    }

    /// <summary>줄이 이 선언인지 본다. 같은 줄 앞의 특성과, 선언 뒤의 구분 기호(; , { })는 허용한다. 뒤에 다른 글이 있으면 다른 선언이다.</summary>
    static bool Declares(string line, string declaration) =>
        Regex.IsMatch(line, $@"^(?:\[.*\] )?{Regex.Escape(Normalize(declaration))}[\s;,{{}}]*$");

    static bool IsDeclaration(string line) => Regex.IsMatch(line, @"^(?:\[.*\] )?(?:public|protected) ");

    /// <summary>비교할 줄: 공백과 이름 표기를 맞추고, 빈 줄과 EditorBrowsable만 있는 줄을 뺀다. 숨김 표시를 실을지는 구현이 정한다.</summary>
    static List<string> Lines(string text) =>
        [.. text.Split('\n').Select(Normalize).Where(l => l.Length > 0 && !Regex.IsMatch(l, @"^\[EditorBrowsable.*\]$"))];

    /// <summary>네임스페이스와 바깥 형식의 이름, global::, default(형식)의 형식을 떼고 공백을 하나로 줄인다.</summary>
    static string Normalize(string text)
    {
        var simple = Regex.Replace(text.Replace("global::", "", StringComparison.Ordinal), @"\b(?:[A-Z]\w*\.)+(?=[A-Z])", "");
        simple = Regex.Replace(simple, @"\bdefault\([^()]*\)", "default");
        return Regex.Replace(simple, @"\s+", " ").Trim();
    }

    /// <summary>여러 번 나오는 줄을 세면서 뺀 나머지. 순서는 그대로다.</summary>
    static List<string> Minus(List<string> lines, List<string> other)
    {
        var counts = other.GroupBy(l => l, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        List<string> left = [];
        foreach (var line in lines)
        {
            if (counts.TryGetValue(line, out var count) && count > 0) counts[line] = count - 1;
            else left.Add(line);
        }

        return left;
    }

    /// <summary>리플렉션으로 읽은 공개·보호 형식과 멤버의 선언 줄을 찾는 정규식. 엔진이 쓰는 모양만 알고, 모르는 모양이 생기면 멈춘다.</summary>
    static List<string> ReflectedApi()
    {
        List<string> entries = [];
        foreach (var type in typeof(Prop).Assembly.GetTypes().Where(IsVisible))
        {
            if (type.IsNested || !type.IsClass || type.IsSubclassOf(typeof(Delegate)))
                throw new InvalidOperationException($"The public API test does not know how to read the type {type}; extend the scan.");
            var modifiers = type is { IsAbstract: true, IsSealed: true } ? "static " : type.IsSealed ? "sealed " : type.IsAbstract ? "abstract " : "";
            var kind = type.GetMethod("<Clone>$") is null ? "class" : "record";
            entries.Add(Line($"public {modifiers}{kind} {TypeName(type)}", tail: "(?: : .+)?"));

            foreach (var member in type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                if (Declaration(type, member) is { } declaration) entries.Add(declaration);
        }

        return entries;
    }

    static bool IsVisible(Type type) => type.IsPublic || ((type.IsNestedPublic || type.IsNestedFamily || type.IsNestedFamORAssem) && IsVisible(type.DeclaringType!));

    static string? Declaration(Type type, MemberInfo member)
    {
        NullabilityInfoContext nullability = new();
        switch (member)
        {
            case ConstructorInfo { IsStatic: false } constructor when Access(constructor) is { } access:
                return Line($"{access} {type.Name.Split('`')[0]}({Parameters(constructor)})");
            case MethodInfo method when Access(method) is { } access:
                // <Clone>$처럼 C#으로 부를 수 없는 이름과, 속성과 이벤트의 접근자는 선언이 아니다.
                if (method.Name.Contains('<', StringComparison.Ordinal)) return null;
                if (method.IsSpecialName && !method.Name.StartsWith("op_", StringComparison.Ordinal)) return null;
                var name = method.Name switch
                {
                    "op_Equality" => "operator ==",
                    "op_Inequality" => "operator !=",
                    var other when other.StartsWith("op_", StringComparison.Ordinal) => throw new InvalidOperationException($"The public API test does not know the operator {other}; extend the scan."),
                    var plain => plain,
                };
                if (method.GetGenericArguments().Any(a => a.GetGenericParameterConstraints().Length > 0 || a.GenericParameterAttributes != GenericParameterAttributes.None))
                    throw new InvalidOperationException($"The public API test does not know the constraints of {type}.{method}; extend the scan.");
                var typeParameters = method.IsGenericMethod ? $"<{string.Join(", ", method.GetGenericArguments().Select(a => a.Name))}>" : "";
                return Line($"{access} {(method.IsStatic ? "static " : "")}{TypeName(method.ReturnType, nullability.Create(method.ReturnParameter))} {name}{typeParameters}({Parameters(method)})");
            case PropertyInfo { GetMethod: { } getter } property when Access(getter) is { } access:
                if (property.GetIndexParameters().Length > 0) throw new InvalidOperationException($"The public API test does not know the indexer of {type}; extend the scan.");
                var setter = property.SetMethod is { } set && Access(set) is { } setAccess
                    ? (setAccess == access ? "" : setAccess + " ") + (set.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit)) ? "init; " : "set; ")
                    : "";
                return Line($"{access} {(getter.IsStatic ? "static " : "")}{TypeName(property.PropertyType, nullability.Create(property))} {property.Name} {{ get; {setter}}}");
            case FieldInfo { IsPublic: true, IsLiteral: true } constant:
                return Line($"public const {TypeName(constant.FieldType)} {constant.Name} = {Literal(constant.GetRawConstantValue(), constant.FieldType)}");
            case FieldInfo { IsPublic: true } or FieldInfo { IsFamily: true } or FieldInfo { IsFamilyOrAssembly: true } or EventInfo:
                throw new InvalidOperationException($"The public API test does not know how to read {type}.{member.Name}; extend the scan.");
            default:
                return null;
        }
    }

    static string? Access(MethodBase method) => method switch
    {
        { IsPublic: true } => "public",
        { IsFamily: true } => "protected",
        { IsFamilyOrAssembly: true } => "protected internal",
        _ => null,
    };

    /// <summary>선언 한 줄의 정규식. 접근 한정자와 static 뒤의 다른 한정자(override 등)는 있어도 된다.</summary>
    static string Line(string declaration, string tail = "")
    {
        var head = Regex.Match(declaration, "^(?:public|protected internal|protected) (?:static )?").Value;
        return $@"^(?:\[.*\] )?{Regex.Escape(head)}{OtherModifiers}{Regex.Escape(Normalize(declaration[head.Length..]))}{tail}[\s;{{}}]*$";
    }

    /// <summary><see cref="Line"/>의 정규식을 오류 글에 쓸 선언으로 되돌린다.</summary>
    static string Readable(string pattern) => Regex.Unescape(pattern
        .Replace(@"^(?:\[.*\] )?", "", StringComparison.Ordinal)
        .Replace(OtherModifiers, "", StringComparison.Ordinal)
        .Replace("(?: : .+)?", "", StringComparison.Ordinal)
        .Replace(@"[\s;{}]*$", "", StringComparison.Ordinal));

    static string Parameters(MethodBase method)
    {
        NullabilityInfoContext nullability = new();
        return string.Join(", ", method.GetParameters().Select(p =>
        {
            if (p.ParameterType.IsByRef) throw new InvalidOperationException($"The public API test does not know by-reference parameters ({method}); extend the scan.");
            var prefix = p.IsDefined(typeof(ParamArrayAttribute)) ? "params " : "";
            var value = p.HasDefaultValue ? " = " + Literal(p.RawDefaultValue, p.ParameterType) : "";
            return $"{prefix}{TypeName(p.ParameterType, nullability.Create(p))} {p.Name}{value}";
        }));
    }

    static string Literal(object? value, Type type) => value switch
    {
        null => type.IsValueType && Nullable.GetUnderlyingType(type) is null ? "default" : "null",
        int number => number.ToString(CultureInfo.InvariantCulture),
        _ => throw new InvalidOperationException($"The public API test does not know how to write {value} of {type}; extend the scan."),
    };

    static string TypeName(Type type, NullabilityInfo? nullability = null)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying) return TypeName(underlying) + "?";
        var mark = !type.IsValueType && !type.IsGenericParameter && nullability?.ReadState == NullabilityState.Nullable ? "?" : "";
        if (type.IsArray) return $"{TypeName(type.GetElementType()!, nullability?.ElementType)}[]{mark}";
        if (type.IsGenericType)
        {
            var arguments = type.GetGenericArguments().Select((a, i) => TypeName(a, nullability?.GenericTypeArguments.ElementAtOrDefault(i)));
            return $"{type.Name.Split('`')[0]}<{string.Join(", ", arguments)}>{mark}";
        }

        var name = type switch
        {
            _ when type == typeof(void) => "void",
            _ when type == typeof(bool) => "bool",
            _ when type == typeof(int) => "int",
            _ when type == typeof(long) => "long",
            _ when type == typeof(ulong) => "ulong",
            _ when type == typeof(string) => "string",
            _ when type == typeof(object) => "object",
            _ => type.Name,
        };
        return name + mark;
    }
}
