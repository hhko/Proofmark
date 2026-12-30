using System.Buffers;
using System.Collections.Concurrent;
using System.Text.Json;

namespace Proofmark;

/// <summary>
/// property 실행 하나의 결과. 결과 파일에 쓰는 값이고, 모두 결정적이다(시각, 메시지, 스택, 경로가 없다).
/// Outcome은 이번 실행에서 property에 일어난 일(started, passed, failed, rejected, cancelled)이고 결과 파일의 outcome에 적는다. 리포트의 verdict(증거의
/// 판단)와 다른 층이다(Q409). CodeHash는 생성기가 계산한 property의 코드 해시(결과 파일의 codeHash), Assertion은 실패가 단언으로 반증된 것인지다(<see cref="Refutations"/>).
/// 같은 값으로 한 번 더 돌려 다시 실패한 것만 그렇게 적는다. NotReproduced는 다시 실패하지 않은 실패다(Q484). 그때만 결과 파일에 "reproduced": false를 적는다.
/// Covers는 [Covers]가 표시한 요구사항 ID(결과 파일의 covers, 서수 순)이고 판정과 관계없이 싣는다.
/// 나머지는 stub 실행의 것이고 뜻은 <see cref="ResultFormat.Compared"/>, <see cref="ResultFormat.Misfit"/>, <see cref="ResultFormat.Called"/>, <see cref="ResultFormat.Cases"/>에 있다. Runs는 이 프로세스에서 이 property가 돈 수다.
/// Seen은 이 결과가 난 코드에서 본 것이고, 없으면 지금까지 본 것을 적는다.
/// </summary>
internal sealed record PropertyResult(
    string Id,
    string Outcome,
    IReadOnlyList<string>? Counterexample = null,
    string? Exception = null,
    string? Replay = null,
    string? Signature = null,
    bool Stale = false,
    ulong? Seed = null,
    string? CodeHash = null,
    bool Assertion = false,
    IReadOnlyList<string>? Covers = null,
    bool NotReproduced = false,
    bool Compared = false,
    int Runs = 1,
    string? Misfit = null,
    bool NotCalled = false,
    int Cases = 0,
    Traces? Seen = null)
{
    public const string Passed = "passed";
    public const string Failed = "failed";

    /// <summary>검사한 사례가 하나도 없다. 테스트는 실패하고, 리포트는 거부로 판정한다.</summary>
    public const string Rejected = "rejected";
    public const string Cancelled = "cancelled";

    /// <summary>시작했고 아직 끝나지 않았다. 프로세스가 도중에 죽으면 이것이 남아, 앞의 통과가 증거가 되지 않는다(#187).</summary>
    public const string Started = "started";

    /// <summary>
    /// 같은 property가 여러 번 돌았을 때 남길 것: 나쁜 쪽(failed, rejected, cancelled, 낡은 토큰의 통과, 통과 순). 똑같이 나쁘면 처음 것이고, 통과는 마지막 것이다.
    /// </summary>
    public static PropertyResult Worse(PropertyResult? before, PropertyResult after) =>
        before is null || after.Rank < before.Rank || (after.Rank == before.Rank && after.Outcome == Passed) ? after : before;

    int Rank => Outcome switch
    {
        Failed => 0,
        Rejected => 1,
        Cancelled => 2,
        _ => Stale ? 3 : 4,
    };
}

/// <summary>
/// 결과 폴더의 파일(`ADR 0025`의 판정 전달). 엔진이 쓰고 CLI가 읽는다.
/// 폴더는 환경 변수 PROOFMARK_RESULTS가 가리키고, 없으면 테스트 어셈블리 옆(AppContext.BaseDirectory)의 proofmark/다.
/// 파일은 폴더 바로 아래에 둔다.
/// <list type="bullet">
/// <item>결과 파일 <c>&lt;이름&gt;.result.json</c>: 프로세스가 돌린 property마다 하나(<see cref="PropertyRecord"/>).</item>
/// <item>stub 실행의 결과 <c>&lt;이름&gt;.stub-results.jsonl</c>: 세션이 있는 stub 실행의 프로세스마다 하나(<see cref="StubLog"/>). 위의 것 대신 쓴다.</item>
/// <item>ID 목록 <c>&lt;이름&gt;.ids.json</c>: 프로세스가 불러온 어셈블리마다 하나. 불러올 때 쓰므로 property가 하나도 돌지 않아도 있다.</item>
/// </list>
/// 한 세션에는 프로세스와 빌드가 여럿일 수 있다(재시도, 이름이 같은 두 프로젝트, 대상 프레임워크 둘). 그래서 파일마다 쓰는 프로세스가 하나다.
/// 이름이 이미 있으면 번호를 붙여 새로 만들고(<see cref="ResultFormat.FileName"/>), 다른 프로세스의 파일을 바꾸거나 지우지 않는다(#187). 번호는 쓴 순서다.
/// 세션이 있으면 이름에도 세션을 드러낸다. 다른 세션의 파일은 망가졌든 잠겼든 엔진도 CLI도 열지 않고 넘긴다.
/// 세션이 없는 파일은 증거가 아니므로 다음 세션 없는 실행이 바꿔 쓴다. 그래야 dotnet test만 돌리는 폴더에 파일이 쌓이지 않는다.
/// proofmark test가 봉인한 세션(<see cref="ResultFormat.SealName"/>)에는 아무것도 쓰지 않는다(Q507, <see cref="OwnFile"/>).
/// 두 파일 모두 빌드(MVID)와 실행(<see cref="PropertyOwner.Run"/>)을 적고, 세션(<see cref="ResultFormat.SessionVariable"/>, Q439)이 있으면 "run" 뒤에 "session"을 적는다.
/// 엔진 stub 위에서 돈 실행(<see cref="ResultFormat.StubVariable"/>, #226)이면 "session" 뒤에 "stub"으로 그 이름을 적는다.
/// 세션과 stub은 쓸 때마다 환경 변수에서 읽는다. ID 목록은 생성기가 분석기를 끈 빌드라고 표시한 어셈블리면 "analyzersOff"에 끈 빌드 속성 이름을 적고(Q442),
/// property가 있는 라이브러리를 참조하거나 빌드가 배포했으면(Q516) "libraries"에 그 이름, 빌드 표지, ID와, 이 프로세스가 불러왔으면 그 실행을 적는다(Q490, Q505).
/// 그 어셈블리의 배포 집합을 확인하지 못했으면 "deploymentUnknown"에 까닭을 적는다. 결과는 목록을 쓴 뒤에만 쓴다.
/// 파일 이름은 사람이 읽을 부분과 원래 키(ID, 어셈블리 이름)의 해시다. 해시가 유일성을 맡으므로
/// 대소문자나 유니코드 정규화를 무시하는 파일 시스템, 쓸 수 없는 문자, Windows 예약 이름에서도 겹치지 않는다. 파일 안의 키가 원본이다.
/// 쓰기는 임시 파일에 쓴 뒤 바꿔 넣으므로, 읽는 쪽은 쓰다 만 파일을 보지 않는다.
/// </summary>
internal static class ResultFiles
{
    public const string Variable = ResultFormat.Variable;
    public const string ResultSuffix = ResultFormat.ResultSuffix;
    public const string ListSuffix = ResultFormat.ListSuffix;
    public const int Format = ResultFormat.Format;

    /// <summary>다른 프로세스가 같은 파일을 바꿔 넣는 중이면 다시 해 보는 횟수와 간격(밀리초). 값은 가설이다.</summary>
    const int MoveAttempts = 50;
    const int MoveRetryDelay = 10;

    static readonly ConcurrentDictionary<string, Lock> Gates = [with(StringComparer.Ordinal)];

    /// <summary>지금 실행의 결과 폴더(절대 경로)와, 그 폴더를 환경 변수로 정했는지.</summary>
    public static (string Path, bool Configured) Folder() =>
        RunVariables.Get(Variable) is { } configured && !string.IsNullOrWhiteSpace(configured)
            ? (Path.GetFullPath(configured), true)
            : (Path.Combine(AppContext.BaseDirectory, "proofmark"), false);

    /// <summary>지금의 세션. 변수가 없거나 비었거나 공백뿐이면 null이고, 그 밖의 값은 다듬지 않는다.</summary>
    public static string? Session() =>
        RunVariables.Get(ResultFormat.SessionVariable) is { } session && !string.IsNullOrWhiteSpace(session) ? session : null;

    /// <summary>이 실행이 도는 엔진 stub의 이름(#226). 변수가 없거나 비었거나 공백뿐이면 null(구현 실행)이고, 그 밖의 값은 다듬지 않는다.</summary>
    public static string? Stub() =>
        RunVariables.Get(ResultFormat.StubVariable) is { } stub && !string.IsNullOrWhiteSpace(stub) ? stub : null;

    public static byte[] ListBytes(PropertyOwner owner, string? session) => Json(writer =>
    {
        writer.WriteNumber("format", Format);
        writer.WriteString("assembly", owner.Name);
        writer.WriteString("build", owner.Build.ToString("D"));
        writer.WriteString("run", owner.Run.ToString("D"));
        if (session is not null) writer.WriteString("session", session);
        if (Stub() is { } stub) writer.WriteString("stub", stub);
        // 참조한 쪽의 목록이 적은 빌드와 맞춰 본다. 참조 어셈블리의 MVID는 실제 빌드와 다르므로 build로는 맞출 수 없다.
        if (PropertyRegistry.VariantOf(owner) is { } variant) writer.WriteString("variant", variant);
        // Q442: 분석기(PMG011)가 돌지 않은 빌드. 세션 리포트는 이 어셈블리의 결과를 증거로 세지 않는다. 표시가 없으면 멤버도 없다.
        if (PropertyRegistry.AnalyzersOffOf(owner) is { Count: > 0 } off)
        {
            writer.WriteStartArray("analyzersOff");
            foreach (var property in off) writer.WriteStringValue(property);
            writer.WriteEndArray();
        }

        // Q516: 이 어셈블리의 배포 집합을 확인하지 못한 까닭(DeployedLibraries). 리포트는 그 실행을 0으로 끝내지 않는다.
        if (PropertyRegistry.DeploymentUnknownOf(owner) is { } unknown) writer.WriteString("deploymentUnknown", unknown);
        writer.WriteStartArray("ids");
        foreach (var id in PropertyRegistry.IdsOf(owner)) writer.WriteStringValue(id);
        writer.WriteEndArray();
        // Q425: 돌지 않은 property도 리포트에 covers를 보이도록 목록이 [Covers]가 있는 property마다 요구사항 ID를 싣는다. 없으면 멤버도 없다.
        WriteCovers(writer, PropertyRegistry.CoversOf(owner));
        // Q490: 참조한 라이브러리. 이 프로세스가 불러왔으면 run이 있고, 리포트는 그 실행의 목록을 본다. 아니면 같은 표지의 빌드를 누가 불러왔는지 본다.
        if (PropertyRegistry.LibrariesOf(owner) is not { Count: > 0 } libraries) return;
        writer.WriteStartArray("libraries");
        foreach (var (library, loaded) in libraries)
        {
            writer.WriteStartObject();
            writer.WriteString("assembly", library.Assembly);
            writer.WriteString("variant", library.Variant);
            if (loaded is not null) writer.WriteString("run", loaded.Run.ToString("D"));
            writer.WriteStartArray("ids");
            foreach (var id in library.Ids) writer.WriteStringValue(id);
            writer.WriteEndArray();
            WriteCovers(writer, library.Covers);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    });

    static void WriteCovers(Utf8JsonWriter writer, IReadOnlyList<(string Id, IReadOnlyList<string> Covers)> covers)
    {
        if (covers.Count == 0) return;
        writer.WriteStartObject("covers");
        foreach (var (id, requirements) in covers)
        {
            writer.WriteStartArray(id);
            foreach (var requirement in requirements) writer.WriteStringValue(requirement);
            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    }

    public static byte[] ResultBytes(PropertyOwner owner, PropertyResult result, string? session) => Json(writer =>
    {
        writer.WriteNumber("format", Format);
        writer.WriteString("build", owner.Build.ToString("D"));
        writer.WriteString("run", owner.Run.ToString("D"));
        if (session is not null) writer.WriteString("session", session);
        if (Stub() is { } stub) writer.WriteString("stub", stub);
        writer.WriteString("id", result.Id);
        if (result.Covers is { Count: > 0 } covers)
        {
            writer.WriteStartArray("covers");
            foreach (var requirement in covers) writer.WriteStringValue(requirement);
            writer.WriteEndArray();
        }

        writer.WriteString("outcome", result.Outcome);
        if (result.CodeHash is { } codeHash) writer.WriteString("codeHash", codeHash);
        if (result.Assertion) writer.WriteBoolean("assertion", true);
        if (result.NotReproduced) writer.WriteBoolean("reproduced", false);
        if (result.Compared) writer.WriteBoolean(ResultFormat.Compared, true);
        if (session is not null && result.Runs > 1) writer.WriteNumber(ResultFormat.Runs, result.Runs);
        if (result.Misfit is { } misfit) writer.WriteString(ResultFormat.Misfit, misfit);
        if (result.NotCalled) writer.WriteBoolean(ResultFormat.Called, false);
        if (result.Cases > 0) writer.WriteNumber(ResultFormat.Cases, result.Cases);
        if (session is not null && result.Outcome != PropertyResult.Started) WriteSeen(writer, result.Id, result.Seen ?? StubRun.SeenBy(result.Id));
        if (result.Counterexample is { } values)
        {
            writer.WriteStartArray("counterexample");
            foreach (var value in values) writer.WriteStringValue(value);
            writer.WriteEndArray();
        }

        if (result.Exception is { } exception) writer.WriteString("exception", exception);
        if (result.Replay is { } replay) writer.WriteString("replay", replay);
        if (result.Signature is { } signature) writer.WriteString("signature", signature);
        if (result.Stale) writer.WriteBoolean("stale", true);
        if (result.Seed is { } seed) writer.WriteString("seed", seed.ToString(System.Globalization.CultureInfo.InvariantCulture));
    });

    /// <summary>
    /// 이 결과가 틀린 답 때문인지 알 수 없게 하는 것들. 앞 실행이 디스크에 남긴 것을 보았거나 바깥 상태에 닿으려다 막혔으면 리포트는 그 실패를 거부로 세지 않는다(#226). 런타임이 코드를 불러오거나 컴파일하지 못한 것은
    /// 구현 실행의 것과 견주어, stub에서만 났으면 stub이 잘못 만들어진 것이다. reached는 테스트 프로젝트가 허락한 곳 가운데 닿은 것이다.
    /// </summary>
    static void WriteSeen(Utf8JsonWriter writer, string id, Traces seen)
    {
        if (seen.Leftover is { } leftover) writer.WriteString("leftover", leftover);
        if (seen.Blocked is { } blocked)
        {
            writer.WriteString("blocked", blocked);
            if (seen.Place is { } place) writer.WriteString("allow", place);
        }

        Texts("reached", StubRun.PlacesOf(id));
        Texts("faults", [.. seen.Faults.Keys.Order(StringComparer.Ordinal)]);

        void Texts(string name, IReadOnlyList<string> values)
        {
            if (values.Count == 0) return;
            writer.WriteStartArray(name);
            foreach (var value in values) writer.WriteStringValue(value);
            writer.WriteEndArray();
        }
    }

    static byte[] Json(Action<Utf8JsonWriter> body)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            body(writer);
            writer.WriteEndObject();
        }

        return [.. buffer.WrittenSpan, (byte)'\n'];
    }

    /// <summary>
    /// 결과 폴더에 쓴다. PROOFMARK_RESULTS로 정한 폴더에 쓰지 못하면 그 폴더를 이르는 예외를 던진다. 조용히 넘기면 증거가 빠진 것을 아무도 모른다.
    /// 기본 폴더에 쓰지 못하면 넘기고 false를 돌려준다(Q390).
    /// </summary>
    public static bool WriteOrSkip(string folder, bool configured, Action write)
    {
        try
        {
            write();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (configured) throw new IOException($"Proofmark cannot write to the results folder {folder} (set by {Variable}): {error.Message}", error);
            return false;
        }
    }

    /// <summary>임시 파일에 쓰고 제 파일과 바꿔 넣는다.</summary>
    public static void Replace(string path, byte[] bytes) => WithTemporary(path, bytes, temporary => Move(temporary, path, overwrite: true));

    /// <summary>
    /// 아직 없는 이름으로 파일 하나를 만들고 그 경로를 돌려준다. 있는 이름 위에는 쓰지 않으므로, 두 프로세스가 같은 이름을 고르면 하나는 다음 번호로 간다.
    /// 세션이 없으면 앞의 세션 없는 파일과 바꿔 넣는다.
    /// 이름은 먼저 빈 파일로 잡고(<see cref="Reserve"/>) 그 위에 바꿔 넣는다. 덮어쓰지 않는 File.Move는 Linux에서 원자적이지 않다. 두 프로세스가 같은
    /// 이름으로 동시에 옮기면 둘 다 성공하고 뒤의 것이 앞의 것을 덮는다(WSL에서 3000번 중 810번). 이름이 같은 두 어셈블리가 함께 돌면 한쪽 목록이 사라져,
    /// 돌아서 통과한 property가 not-run이 됐다(PR #216의 coverage CI). 파일을 새로만 여는 것(FileMode.CreateNew, O_EXCL)은 원자적이다(같은 시험에서 0번).
    /// </summary>
    public static string Create(string folder, string key, string suffix, byte[] bytes, string? session)
    {
        Directory.CreateDirectory(folder);
        List<string> taken = [.. Directory.EnumerateFileSystemEntries(folder, ResultFormat.Stem(key) + "*" + suffix)];
        if (session is null && taken.Order(StringComparer.Ordinal).FirstOrDefault(path => ResultFormat.PartsOf(Path.GetFileName(path), suffix).Session is null && File.Exists(path)) is { } old)
        {
            Replace(old, bytes);
            return old;
        }

        var number = taken.Select(path => ResultFormat.PartsOf(Path.GetFileName(path), suffix).Number).DefaultIfEmpty(0).Max();
        FileStream? reserved;
        string created;
        do created = Path.Combine(folder, ResultFormat.FileName(key, session, ++number, suffix));
        while ((reserved = Reserve(created, FileShare.None)) is null);
        reserved.Dispose();
        Replace(created, bytes);
        return created;
    }

    /// <summary>이어 적을 파일 하나를 아직 없는 이름으로 만들어 연다. 버퍼를 두지 않으므로 적은 줄은 프로세스가 바로 죽어도 남는다.</summary>
    public static FileStream CreateLog(string folder, string key, string session, string suffix)
    {
        Directory.CreateDirectory(folder);
        for (var number = 1; ; number++)
            if (Reserve(Path.Combine(folder, ResultFormat.FileName(key, session, number, suffix)), FileShare.Read | FileShare.Delete) is { } created) return created;
    }

    /// <summary>
    /// 이름 하나를 빈 파일로 잡는다. 이미 있으면(파일이든 폴더든) 잡지 않고 null을 돌려준다. 두 프로세스가 같은 이름을 잡으려 하면 하나만 잡는다.
    /// 잡은 뒤 내용을 바꿔 넣기 전에 프로세스가 죽으면 빈 파일이 남는다. 리포트는 그것을 읽지 못하는 파일로 알리고 판정하지 않는다(65).
    /// </summary>
    static FileStream? Reserve(string path, FileShare share)
    {
        try
        {
            return new(path, FileMode.CreateNew, FileAccess.Write, share, bufferSize: 0);
        }
        catch (Exception error) when ((error is IOException or UnauthorizedAccessException) && (File.Exists(path) || Directory.Exists(path)))
        {
            return null;
        }
    }

    static void WithTemporary(string path, byte[] bytes, Action<string> move)
    {
        var temporary = ResultFormat.Temporary(path);
        try
        {
            File.WriteAllBytes(temporary, bytes);
            move(temporary);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    /// <summary>
    /// 임시 파일을 제 이름으로 옮긴다. 같은 프로세스의 쓰기는 경로마다 잠금으로 줄 세우고, 다른 프로세스가 파일을 읽는 중이면 조금 기다려 다시 한다.
    /// <paramref name="overwrite"/>가 아닌데 그 이름이 이미 있으면 옮기지 않고 false를 돌려준다.
    /// </summary>
    static bool Move(string temporary, string path, bool overwrite)
    {
        lock (Gates.GetOrAdd(path, static _ => new Lock()))
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    File.Move(temporary, path, overwrite);
                    return true;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    if (!overwrite && (File.Exists(path) || Directory.Exists(path))) return false;
                    if (attempt >= MoveAttempts) throw;
                    Thread.Sleep(MoveRetryDelay);
                }
            }
        }
    }

    /// <summary>파일을 지운다. 지우지 못해도 넘긴다. 남는 것은 그 세션에 실제로 일어난 일이다.</summary>
    public static void Discard(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>
/// 이 프로세스가 쓰는 파일 하나. 처음 쓸 때 이름을 얻고, 그 뒤로는 그 파일만 바꿔 쓴다. 이름에 세션이 드러나므로 세션이 바뀌면 이름을 새로 얻고 앞 세션의
/// 제 파일은 지운다. 세션 없는 파일은 다른 프로세스도 바꿔 쓰므로 지우지 않는다. 부르는 쪽이 한 번에 하나씩 부른다.
/// 결과 폴더의 모든 쓰기가 여기를 지나므로, 쓰기마다 바로 앞에서 세션의 봉인을 본다(Q507). 봉인한 세션이면 아무것도 쓰거나 지우지 않고
/// <see cref="SealedSessionException"/>을 던진다. 세션이 있는 쓰기는 쓰는 동안 쓰는 중 표지(<see cref="ResultFormat.Writing"/>)를 두고 그 표지를 둔 뒤에
/// 봉인을 다시 본다. 봉인은 그 표지가 끝나기를 기다리므로, 봉인 전에 들어간 쓰기는 판정에서 빠지지 않는다(#214).
/// </summary>
internal sealed class OwnFile(string folder, string key, string suffix)
{
    string? path;
    string? session;
    byte[] written = [];

    /// <summary>이 세션의 것을 이미 썼는가.</summary>
    public bool Has(string current) => path is not null && session == current;

    /// <summary>
    /// 테스트 전용 이음매(#214). 쓰기 하나가 세션이 봉인되지 않았다고 보고 들어가기로 한 뒤, 그 바이트가 결과 폴더에 닿기 전에 결과 폴더와 키(property ID나
    /// 어셈블리 이름, stub 실행이면 stub 이름)를 받아 부른다. 출시하는 코드는 정하지 않으므로 늘 null이다. 테스트는 여기서 쓰기를 멈춰 봉인과 엇갈리는 순서를 결정적으로 만든다.
    /// 여기서 멈춘 쓰기는 봉인한 세션의 판정에서 빠지지 않아야 한다.
    /// </summary>
    internal static Action<string, string>? Admitted { get; set; }

    public void Write(byte[] bytes, string? current)
    {
        if (ResultFormat.Sealed(folder, current)) throw new SealedSessionException(folder, current!);
        // #214: 세션의 쓰기는 쓰는 중 표지를 두고 봉인을 다시 본다. 봉인은 봉인한 때 있던 표지가 끝나기를 기다리므로, 여기를 지난 쓰기는 판정보다 먼저 닿는다.
        using var writing = current is null ? null : ResultFormat.Writing.Begin(folder, current);
        if (ResultFormat.Sealed(folder, current)) throw new SealedSessionException(folder, current!);
        Admitted?.Invoke(folder, key);
        if (path is not null && File.Exists(path) && session == current)
        {
            if (!written.AsSpan().SequenceEqual(bytes)) ResultFiles.Replace(path, bytes);
        }
        else
        {
            var before = session is not null && current is not null && session != current ? path : null;
            path = ResultFiles.Create(folder, key, suffix, bytes, current);
            if (before is not null) ResultFiles.Discard(before);
        }

        (session, written) = (current, bytes);
    }
}

/// <summary>
/// 이 프로세스의 stub 실행(#226)이 결과를 이어 적는 파일 하나(<see cref="ResultFormat.StubResultsSuffix"/>). 폴더와 세션과 stub마다 하나고, 어셈블리가 여럿이면 함께 쓴다.
/// 줄은 줄바꿈까지 한 번에 적는다. 적다가 실패하면 줄이 잘렸을 수 있으므로 더 적지 않는다. 뒤의 줄이 잘린 줄에 이어지면 둘 다 읽지 못한다.
/// 누가 그 파일을 지우거나 바꿔 놓았으면 연 파일에 적은 것은 아무도 읽지 못한다. 그래서 적기 전에 보고, 그러면 새 파일을 만든다.
/// </summary>
internal sealed class StubLog(string folder, string session, string stub)
{
    static readonly ConcurrentDictionary<(string Folder, string Session, string Stub), StubLog> Logs = [];

    readonly Lock gate = new();
    FileStream? file;
    long length;
    Exception? failed;

    /// <summary>지금 실행의 것. 세션이 있는 stub 실행이 아니면 null이고, 그때는 property마다 파일을 쓴다.</summary>
    public static StubLog? Of(string folder, string? session) =>
        session is not null && ResultFiles.Stub() is { } stub ? Logs.GetOrAdd((folder, session, stub), static key => new(key.Folder, key.Session, key.Stub)) : null;

    /// <summary>결과 한 줄(줄바꿈으로 끝난다)을 적는다. 봉인한 세션이면 아무것도 적지 않고 <see cref="SealedSessionException"/>을 던진다.</summary>
    public void Write(byte[] line)
    {
        if (ResultFormat.Sealed(folder, session)) throw new SealedSessionException(folder, session);
        // #214: OwnFile.Write와 같다. 빠진 줄은 거부하지 않은 실행을 감출 수 있으므로, 봉인은 이 쓰기도 기다린다.
        using var writing = ResultFormat.Writing.Begin(folder, session);
        if (ResultFormat.Sealed(folder, session)) throw new SealedSessionException(folder, session);
        OwnFile.Admitted?.Invoke(folder, stub);
        lock (gate)
        {
            if (file is not null && (new FileInfo(file.Name) is not { Exists: true } there || (failed is null && there.Length != length)))
            {
                file.Dispose();
                (file, failed) = (null, null);
            }

            if (failed is not null) throw new IOException("an earlier result could not be written: " + failed.Message, failed);
            if (file is null) (file, length) = (ResultFiles.CreateLog(folder, stub, session, ResultFormat.StubResultsSuffix), 0);
            try
            {
                file.Write(line);
                length += line.Length;
            }
            catch (Exception error)
            {
                failed = error;
                throw;
            }
        }
    }
}

/// <summary>
/// 봉인한 세션(<see cref="ResultFormat.SealName"/>)에 결과를 더하려 했다. proofmark test가 그 세션을 이미 판정했으므로, 같은 값으로 돈 실행은 증거를 더하지
/// 못한다. 입출력 오류가 아니므로 기본 폴더에서도 넘기지 않고, property는 사례를 돌지 않고 실패한다. 조용히 통과하면 판정에 없는 통과가 생긴다.
/// </summary>
internal sealed class SealedSessionException(string folder, string session) : InvalidOperationException(
    $"Proofmark cannot add results to session {session} in {folder}: proofmark test sealed that session after judging it. "
    + "Run the tests with proofmark test, which opens a new session, instead of reusing the value of PROOFMARK_SESSION.");

/// <summary>
/// 이 프로세스에서 property 하나가 결과 폴더 하나에 남기는 것. 같은 property는 여러 번 돌 수 있고(픽스처마다, 행마다), 파일 하나(stub 실행이면 <see cref="StubLog"/>의 마지막 줄)에 그 가운데 가장 나쁜
/// 것을 적는다(Q397, Q489). 끝나지 않은 실행이 있는 동안의 통과는 started로 적는다. 사례를 돌기 전에 적으므로, 죽거나 결과 없이 끝난 실행도 흔적이 남는다.
/// </summary>
internal sealed class PropertyRecord(PropertyOwner owner, string folder, string propertyId)
{
    readonly Lock gate = new();
    readonly OwnFile file = new(folder, propertyId, ResultFiles.ResultSuffix);
    Tally? latest;

    /// <summary>세션 하나에서 센 것. 세션이 바뀌면 새로 센다.</summary>
    sealed class Tally(string? session)
    {
        public string? Session { get; } = session;

        public int Begun { get; set; }

        public int Unfinished { get; set; }

        public PropertyResult? Worst { get; set; }
    }

    /// <summary>실행 하나가 시작했다고 적는다. 돌려준 대리자로 그 결과를 한 번 적는다. 정한 폴더에 쓰지 못하면 둘 다 던진다.</summary>
    public Action<PropertyResult> Begin(bool configured)
    {
        Tally tally;
        lock (gate)
        {
            var session = ResultFiles.Session();
            if (latest is null || latest.Session != session) latest = new(session);
            tally = latest;
            tally.Begun++;
            tally.Unfinished++;
            Write(tally, configured);
        }

        return result =>
        {
            lock (gate)
            {
                // 쓰기 전에 센다. 실패를 쓰지 못해도 뒤의 통과가 그 자리를 채우지 않는다.
                tally.Unfinished--;
                tally.Worst = PropertyResult.Worse(tally.Worst, result);
                if (tally == latest) Write(tally, configured);
            }
        };
    }

    void Write(Tally tally, bool configured)
    {
        var result = tally.Worst is { } worst && (tally.Unfinished == 0 || worst.Outcome != PropertyResult.Passed) ? worst : new(propertyId, PropertyResult.Started);
        // 견주는 호스트는 되풀이할 때의 수를 스스로 적는다: 여기서 센 것에는 틀린 코드마다의 실행이 섞여 있다.
        if (!Judge.On) result = result with { Runs = tally.Begun };
        ResultFiles.WriteOrSkip(folder, configured, () =>
        {
            var bytes = ResultFiles.ResultBytes(owner, result, tally.Session);
            if (StubLog.Of(folder, tally.Session) is { } log) log.Write(bytes);
            else file.Write(bytes, tally.Session);
        });
    }
}
