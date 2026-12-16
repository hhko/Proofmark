using System.Buffers;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Proofmark;

/// <summary>property 실행 하나의 결과. 결과 파일에 쓰는 값이고, 모두 결정적이다(시각, 메시지, 스택, 경로가 없다).</summary>
internal sealed record PropertyResult(
    string Id,
    string Verdict,
    IReadOnlyList<string>? Counterexample = null,
    string? Exception = null,
    string? Replay = null,
    string? Signature = null,
    bool Stale = false,
    ulong? Seed = null)
{
    public const string Passed = "passed";
    public const string Failed = "failed";
    public const string Cancelled = "cancelled";
}

/// <summary>
/// 결과 폴더의 파일(`ADR draft-engine-entry`의 판정 전달). 엔진이 쓰고 CLI가 읽는다.
/// 폴더는 환경 변수 PROOFMARK_RESULTS가 가리키고, 없으면 테스트 어셈블리 옆(AppContext.BaseDirectory)의 proofmark/다.
/// 파일은 폴더 바로 아래에 둔다.
/// <list type="bullet">
/// <item>결과 파일 <c>&lt;이름&gt;.result.json</c>: property마다 하나. 같은 property를 다시 돌리면 마지막 결과로 바꾼다.</item>
/// <item>ID 목록 <c>&lt;이름&gt;.ids.json</c>: 테스트 어셈블리 이름마다 하나. 다시 빌드한 어셈블리가 돌면 그 빌드의 목록으로 바꾼다.</item>
/// </list>
/// 두 파일 모두 빌드(MVID)와 실행(<see cref="PropertyOwner.Run"/>)을 적는다. 목록은 property가 사례를 돌기 전에 이 실행의 것으로 바꾼다.
/// 파일 이름은 사람이 읽을 부분과 원래 키(ID, 어셈블리 이름)의 해시다. 해시가 유일성을 맡으므로
/// 대소문자나 유니코드 정규화를 무시하는 파일 시스템, 쓸 수 없는 문자, Windows 예약 이름에서도 겹치지 않는다. 파일 안의 키가 원본이다.
/// 쓰기는 임시 파일에 쓴 뒤 바꿔 넣으므로, 읽는 쪽은 쓰다 만 파일을 보지 않는다.
/// </summary>
internal static class ResultFiles
{
    public const string Variable = "PROOFMARK_RESULTS";
    public const string ResultSuffix = ".result.json";
    public const string ListSuffix = ".ids.json";

    /// <summary>파일 형식의 버전. 읽는 쪽은 아는 버전만 읽는다.</summary>
    public const int Format = 1;

    /// <summary>파일 이름에서 사람이 읽을 부분의 최대 글자 수. 255바이트 이름 한도 안에 해시와 꼬리를 두려는 가설이다. 긴 ID가 많이 쓰이면 다시 본다.</summary>
    const int ReadableLength = 64;

    /// <summary>파일 이름에 붙는 해시의 16진수 자리 수(64비트). 근거 없는 가설이고, 한 폴더의 property 수가 커지면 다시 본다.</summary>
    const int HashDigits = 16;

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
    public static void WriteList(string folder, PropertyOwner owner)
    {
        Directory.CreateDirectory(folder);
        Replace(Path.Combine(folder, ListName(owner.Name)), ListBytes(owner), skipIfSame: true);
    }

    /// <summary>테스트 어셈블리의 ID 목록과 property 하나의 결과를 쓴다. 폴더가 없으면 만든다.</summary>
    public static void Write(string folder, PropertyOwner owner, PropertyResult result)
    {
        WriteList(folder, owner);
        Replace(Path.Combine(folder, ResultName(result.Id)), ResultBytes(owner, result), skipIfSame: false);
    }

    static byte[] ListBytes(PropertyOwner owner) => Json(writer =>
    {
        writer.WriteNumber("format", Format);
        writer.WriteString("assembly", owner.Name);
        writer.WriteString("build", owner.Build.ToString("D"));
        writer.WriteString("run", owner.Run.ToString("D"));
        writer.WriteStartArray("ids");
        foreach (var id in PropertyRegistry.IdsOf(owner)) writer.WriteStringValue(id);
        writer.WriteEndArray();
    });

    static byte[] ResultBytes(PropertyOwner owner, PropertyResult result) => Json(writer =>
    {
        writer.WriteNumber("format", Format);
        writer.WriteString("build", owner.Build.ToString("D"));
        writer.WriteString("run", owner.Run.ToString("D"));
        writer.WriteString("id", result.Id);
        writer.WriteString("verdict", result.Verdict);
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

    /// <summary>
    /// 파일 이름의 몸통: 읽을 부분(영문자, 숫자, 점, 밑줄, 하이픈만, 나머지는 밑줄), 점, 원래 키의 UTF-8 바이트를 SHA-256으로 해시한 앞부분.
    /// 첫 조각이 Windows 예약 이름(CON, NUL, COM1 등)이면 밑줄을 붙이고, 점으로 시작하면(숨김 파일) 밑줄로 바꾼다.
    /// </summary>
    static string Stem(string key)
    {
        var readable = new StringBuilder(ReadableLength);
        foreach (var c in key)
        {
            if (readable.Length == ReadableLength) break;
            readable.Append(char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '_');
        }

        if (readable.Length > 0 && readable[0] == '.') readable[0] = '_';
        var first = readable.ToString().Split('.')[0];
        if (IsReservedOnWindows(first)) readable.Insert(first.Length, '_');
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..HashDigits];
        return readable.Append('.').Append(hash).ToString();
    }

    static bool IsReservedOnWindows(string name) =>
        name.ToUpperInvariant() is "CON" or "PRN" or "AUX" or "NUL"
        || (name.Length == 4 && (name.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || name.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) && char.IsAsciiDigit(name[3]));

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
