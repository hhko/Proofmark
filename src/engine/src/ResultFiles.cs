using System.Buffers;
using System.Collections.Concurrent;
using System.Text.Json;

namespace Proofmark;

/// <summary>
/// property 실행 하나의 결과. 결과 파일에 쓰는 값이고, 모두 결정적이다(시각, 메시지, 스택, 경로가 없다).
/// Outcome은 이번 실행에서 property에 일어난 일(passed, failed, rejected, cancelled)이고 결과 파일의 outcome에 적는다. 리포트의 verdict(증거의
/// 판단)와 다른 층이다(Q409). CodeHash는 생성기가 계산한 property의 코드 해시(결과 파일의 codeHash), Assertion은 실패가 단언으로 반증된 것인지다(<see cref="Refutations"/>).
/// 같은 값으로 한 번 더 돌려 다시 실패한 것만 그렇게 적는다. NotReproduced는 다시 실패하지 않은 실패다(Q484). 그때만 결과 파일에 "reproduced": false를 적는다.
/// Covers는 [Covers]가 표시한 요구사항 ID(결과 파일의 covers, 서수 순)이고 판정과 관계없이 싣는다.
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
    bool NotReproduced = false)
{
    public const string Passed = "passed";
    public const string Failed = "failed";

    /// <summary>검사한 사례가 하나도 없다. 테스트는 실패하고, 리포트는 거부로 판정한다.</summary>
    public const string Rejected = "rejected";
    public const string Cancelled = "cancelled";
}

/// <summary>
/// 결과 폴더의 파일(`ADR 0025`의 판정 전달). 엔진이 쓰고 CLI가 읽는다.
/// 폴더는 환경 변수 PROOFMARK_RESULTS가 가리키고, 없으면 테스트 어셈블리 옆(AppContext.BaseDirectory)의 proofmark/다.
/// 파일은 폴더 바로 아래에 둔다.
/// <list type="bullet">
/// <item>결과 파일 <c>&lt;이름&gt;.result.json</c>: property마다 하나. 같은 property를 다시 돌리면 마지막 결과로 바꾼다.</item>
/// <item>ID 목록 <c>&lt;이름&gt;.ids.json</c>: 테스트 어셈블리 이름마다 하나. 다시 빌드한 어셈블리가 돌면 그 빌드의 목록으로 바꾼다.</item>
/// </list>
/// 두 파일 모두 빌드(MVID)와 실행(<see cref="PropertyOwner.Run"/>)을 적고, 세션(<see cref="ResultFormat.SessionVariable"/>, Q439)이 있으면 "run" 뒤에 "session"을 적는다.
/// 세션은 쓸 때마다 환경 변수에서 읽는다. ID 목록은 생성기가 분석기를 끈 빌드라고 표시한 어셈블리면 "analyzersOff"에 끈 빌드 속성 이름을 적는다(Q442). 목록은 property가 사례를 돌기 전에 이 실행의 것으로 바꾼다.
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
        Environment.GetEnvironmentVariable(Variable) is { } configured && !string.IsNullOrWhiteSpace(configured)
            ? (Path.GetFullPath(configured), true)
            : (Path.Combine(AppContext.BaseDirectory, "proofmark"), false);

    public static string ResultName(string propertyId) => Stem(propertyId) + ResultSuffix;

    public static string ListName(string assemblyName) => Stem(assemblyName) + ListSuffix;

    /// <summary>
    /// 테스트 어셈블리의 ID 목록을 이 실행의 것으로 쓴다. 폴더가 없으면 만든다. property가 사례를 돌기 전에 부르므로, 그 뒤 결과를 적지
    /// 못해도 앞 실행의 결과는 이 실행의 목록과 맞지 않아 증거가 되지 않는다.
    /// </summary>
    public static void WriteList(string folder, PropertyOwner owner) => WriteList(folder, owner, Session());

    static void WriteList(string folder, PropertyOwner owner, string? session)
    {
        Directory.CreateDirectory(folder);
        Replace(Path.Combine(folder, ListName(owner.Name)), ListBytes(owner, session), skipIfSame: true);
    }

    /// <summary>테스트 어셈블리의 ID 목록과 property 하나의 결과를 쓴다. 폴더가 없으면 만든다.</summary>
    public static void Write(string folder, PropertyOwner owner, PropertyResult result)
    {
        var session = Session();
        WriteList(folder, owner, session);
        Replace(Path.Combine(folder, ResultName(result.Id)), ResultBytes(owner, result, session), skipIfSame: false);
    }

    /// <summary>지금의 세션. 변수가 없거나 비었거나 공백뿐이면 null이고, 그 밖의 값은 다듬지 않는다.</summary>
    static string? Session() =>
        Environment.GetEnvironmentVariable(ResultFormat.SessionVariable) is { } session && !string.IsNullOrWhiteSpace(session) ? session : null;

    static byte[] ListBytes(PropertyOwner owner, string? session) => Json(writer =>
    {
        writer.WriteNumber("format", Format);
        writer.WriteString("assembly", owner.Name);
        writer.WriteString("build", owner.Build.ToString("D"));
        writer.WriteString("run", owner.Run.ToString("D"));
        if (session is not null) writer.WriteString("session", session);
        // Q442: 분석기(PMG011)가 돌지 않은 빌드. 세션 리포트는 이 어셈블리의 결과를 증거로 세지 않는다. 표시가 없으면 멤버도 없다.
        if (PropertyRegistry.AnalyzersOffOf(owner) is { Count: > 0 } off)
        {
            writer.WriteStartArray("analyzersOff");
            foreach (var property in off) writer.WriteStringValue(property);
            writer.WriteEndArray();
        }

        writer.WriteStartArray("ids");
        foreach (var id in PropertyRegistry.IdsOf(owner)) writer.WriteStringValue(id);
        writer.WriteEndArray();
        // Q425: 돌지 않은 property도 리포트에 covers를 보이도록 목록이 [Covers]가 있는 property마다 요구사항 ID를 싣는다. 없으면 멤버도 없다.
        var covers = PropertyRegistry.CoversOf(owner);
        if (covers.Count == 0) return;
        writer.WriteStartObject("covers");
        foreach (var (id, requirements) in covers)
        {
            writer.WriteStartArray(id);
            foreach (var requirement in requirements) writer.WriteStringValue(requirement);
            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    });

    static byte[] ResultBytes(PropertyOwner owner, PropertyResult result, string? session) => Json(writer =>
    {
        writer.WriteNumber("format", Format);
        writer.WriteString("build", owner.Build.ToString("D"));
        writer.WriteString("run", owner.Run.ToString("D"));
        if (session is not null) writer.WriteString("session", session);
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

    static string Stem(string key) => ResultFormat.Stem(key);

    /// <summary>
    /// 임시 파일에 쓰고 바꿔 넣는다. 같은 프로세스의 쓰기는 경로마다 잠금으로 줄 세우고, 다른 프로세스와 부딪히면 조금 기다려 다시 한다.
    /// <paramref name="skipIfSame"/>이면 같은 내용이 이미 있을 때 쓰지 않는다.
    /// </summary>
    static void Replace(string path, byte[] bytes, bool skipIfSame)
    {
        lock (Gates.GetOrAdd(path, static _ => new Lock()))
        {
            if (skipIfSame && SameContent(path, bytes)) return;
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temporary, bytes);
                for (var attempt = 1; ; attempt++)
                {
                    try
                    {
                        File.Move(temporary, path, overwrite: true);
                        return;
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException && attempt < MoveAttempts)
                    {
                        Thread.Sleep(MoveRetryDelay);
                    }
                }
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }

    static bool SameContent(string path, byte[] bytes)
    {
        try
        {
            return File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
