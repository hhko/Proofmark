using System.Globalization;
using System.Security.Cryptography;
using System.Text;

// CLI는 이 파일을 링크해 제 네임스페이스로 컴파일한다. 엔진과 CLI가 모두 internal을 여는 테스트 어셈블리에서 두 형식이 같은 이름으로 겹치지 않게 하려는 것이다.
#if PROOFMARK_CLI
namespace Proofmark.Cli;
#else
namespace Proofmark;
#endif

/// <summary>
/// 결과 폴더의 파일 형식 중 쓰는 쪽(엔진)과 읽는 쪽(CLI)이 함께 쓰는 정의와, red 기록의 형식(CLI가 쓰고 읽는다). 엔진이 소유하고, CLI는 이 파일을 링크한 소스로 컴파일한다.
/// 출시하는 엔진은 internal을 열지 않으므로(Q394) 어셈블리 참조로 나누지 않는다. 이 파일은 다른 엔진 형식에 기대지 않는다.
/// </summary>
internal static class ResultFormat
{
    /// <summary>결과 폴더를 가리키는 환경 변수.</summary>
    public const string Variable = "PROOFMARK_RESULTS";

    /// <summary>
    /// 이번 실행의 세션을 담는 환경 변수(Q439). 엔진은 값이 있으면 ID 목록과 결과 파일의 "session"에 받은 글자 그대로 적고, CLI의 report --session은
    /// 그 값이 서수로 같은 파일만 증거로 센다. 비었거나 공백뿐이면 세션이 없고 멤버도 없다. CLI는 이 변수를 읽지 않는다.
    /// </summary>
    public const string SessionVariable = "PROOFMARK_SESSION";

    /// <summary>
    /// CLI가 고쳐 쓴 코드가 엔진을 찾는 AppContext의 이름. 제품 어셈블리는 처음 쓰일 때 자기 스위치의 형식(<see cref="SwitchType"/>)을 넘기고(엔진의 BodySwitch), 앱의 정적 생성자는 시작과
    /// 끝을 알린다(엔진의 Statics).
    /// </summary>
    public const string SwitchKey = "Proofmark.Switch", StaticKey = "Proofmark.Static";

    /// <summary>
    /// 제품 어셈블리마다 CLI가 넣는 스위치의 형식과 그 정적 필드들. Mode가 <see cref="ModeStub"/>이면 모든 메서드가 stub의 값만 돌려주고, <see cref="ModeOriginal"/>이면 원래 본문만 돌고,
    /// <see cref="ModeAsk"/>면 메서드마다 시작할 때 MethodDef의 행으로 묻는다. Enter는 답이 있는 메서드, EnterSilent는 답이 없는 메서드가 부른다.
    /// 돌려받는 수는 <see cref="WayOriginal"/>부터 <see cref="WayBlank"/>까지다. Leave와 After는 답만 바꾸는 메서드가 원래 본문을 돌린 뒤에 부른다.
    /// </summary>
    public const string SwitchType = "<ProofmarkSwitch>", SwitchMode = "Mode", SwitchEnter = "Enter", SwitchEnterSilent = "EnterSilent", SwitchLeave = "Leave", SwitchAfter = "After";

    /// <inheritdoc cref="SwitchType"/>
    public const int ModeStub = 0, ModeOriginal = 1, ModeAsk = 2;

    /// <summary>
    /// 메서드를 한 번 부를 때 할 일. Original은 원래 본문, Kept는 답을 바꾸는 데 드는 일을 모두 하고 원래 답을 주기, Swapped는 원래 본문을 끝까지 돌리고 답만 stub의 값으로 바꾸기, Blank는 본문을 돌리지 않고
    /// stub의 값을 주기다.
    /// </summary>
    public const int WayOriginal = 0, WayKept = 1, WaySwapped = 2, WayBlank = 3;

    /// <summary>원래 본문을 돌리고, 그 안에서 부르는 제품 메서드도 모두 원래 본문을 돌리기. 제품 메서드가 하는 일은 <see cref="WayKept"/>과 같다.</summary>
    public const int WayWhole = 4;

    /// <summary>property 하나의 결과 파일 이름 꼬리.</summary>
    public const string ResultSuffix = ".result.json";

    /// <summary>테스트 어셈블리 하나의 ID 목록 파일 이름 꼬리.</summary>
    public const string ListSuffix = ".ids.json";

    /// <summary>파일 형식의 버전. 읽는 쪽은 아는 버전만 읽는다.</summary>
    public const int Format = 1;

    /// <summary>
    /// red 기록의 폴더: 테스트 프로젝트 폴더 아래의 상대 경로(`ADR 0023`). 기록은 커밋한다. CLI의 report --record만 쓰고,
    /// 그 밖의 report는 읽기만 한다.
    /// </summary>
    public static readonly string[] RedFolder = [".proofmark", "red"];

    /// <summary>
    /// red 기록 파일 이름의 꼬리. property마다 파일 하나이고, 이름은 <see cref="Stem"/>(ID)와 이 꼬리다. 내용은 JSON 객체 하나다:
    /// format(<see cref="RedFormat"/>), id, codeHash(property의 코드 해시), replay(단언으로 반증한 재현 토큰),
    /// retrofit(이미 있던 구현에 stub을 바꿔 넣어 얻었을 때만 true).
    /// 두 칸 들여쓰기, LF만, 줄바꿈 하나로 끝, BOM 없음.
    /// </summary>
    public const string RedSuffix = ".json";

    /// <summary>red 기록 형식의 버전. 읽는 쪽은 아는 버전만 믿는다.</summary>
    public const int RedFormat = 1;

    /// <summary>파일 이름에서 사람이 읽을 부분의 최대 글자 수. 255바이트 이름 한도 안에 해시와 꼬리를 두려는 가설이다. 긴 ID가 많이 쓰이면 다시 본다.</summary>
    const int ReadableLength = 64;

    /// <summary>파일 이름에 붙는 해시의 16진수 자리 수(64비트). 근거 없는 가설이고, 한 폴더의 property 수가 커지면 다시 본다.</summary>
    const int HashDigits = 16;

    /// <summary>
    /// 파일 이름의 몸통: 읽을 부분(영문자, 숫자, 점, 밑줄, 하이픈만, 나머지는 밑줄), 점, 원래 키의 UTF-8 바이트를 SHA-256으로 해시한 앞부분.
    /// 첫 조각이 Windows 예약 이름(CON, NUL, COM1 등)이면 밑줄을 붙이고, 점으로 시작하면(숨김 파일) 밑줄로 바꾼다.
    /// 해시가 유일성을 맡으므로 대소문자나 유니코드 정규화를 무시하는 파일 시스템에서도 겹치지 않는다. 파일 안의 키가 원본이다.
    /// </summary>
    public static string Stem(string key)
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
        return readable.Append('.').Append(Hash(key)).ToString();
    }

    static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..HashDigits];

    /// <summary>
    /// 파일 이름에 드러내는 세션: 's'와 세션의 해시. 망가진 파일도 어느 세션의 것인지 열지 않고 안다(#187). 's'는 16진수가 아니므로 키의 해시와 헷갈리지
    /// 않는다. 파일 안의 "session"이 원본이고, 이름은 열어 볼 파일을 고르는 데에만 쓴다.
    /// </summary>
    public static string SessionTag(string session) => SessionMark + Hash(session);

    const string SessionMark = "s";

    /// <summary>
    /// 결과 폴더에서 키 하나의 파일 이름: 몸통, 세션이 있으면 <see cref="SessionTag"/>, 번호, 꼬리를 점으로 잇는다. 프로세스마다 제 파일을 쓰므로(#187) 한 키의
    /// 파일이 여럿일 수 있다. 번호는 세션을 넘어 이어지고 1은 적지 않는다.
    /// </summary>
    public static string FileName(string key, string? session, int number, string suffix) =>
        Stem(key) + (session is null ? "" : "." + SessionTag(session)) + (number == 1 ? "" : "." + number.ToString(CultureInfo.InvariantCulture)) + suffix;

    /// <summary><see cref="FileName"/>이 붙인 것을 나눈다: 몸통, 세션(<see cref="SessionTag"/>, 없으면 null), 번호(없으면 1).</summary>
    public static (string Stem, string? Session, int Number) PartsOf(string fileName, string suffix)
    {
        var (rest, last) = SplitLast(fileName[..^suffix.Length]);
        if (last.Length < HashDigits && int.TryParse(last, NumberStyles.None, CultureInfo.InvariantCulture, out var number)) fileName = rest + suffix;
        else number = 1;
        (rest, last) = SplitLast(fileName[..^suffix.Length]);
        return last.Length == SessionMark.Length + HashDigits && last.StartsWith(SessionMark, StringComparison.Ordinal) ? (rest, last, number) : (fileName[..^suffix.Length], null, number);
    }

    /// <summary>
    /// 결과 폴더에서 세션 하나의 봉인 파일 이름: <see cref="SessionTag"/>와 꼬리 <c>.sealed</c>(Q507). proofmark test가 dotnet test를 마친 뒤 만들고, 내용은
    /// 세션 값(UTF-8)과 줄바꿈이다. 봉인이 있으면 엔진은 그 세션에 아무것도 더하지 않고, report --session은 그 세션만 다시 판정한다. 목록과 결과의 꼬리가 아니므로
    /// 읽는 쪽이 결과로 열지 않는다. 봉인을 만들기 전에 봉인을 보지 못하고 들어간 쓰기는 봉인한 쪽이 기다린다(<see cref="Writing"/>, #214).
    /// </summary>
    public static string SealName(string session) => SessionTag(session) + SealSuffix;

    /// <summary>봉인 파일 이름의 꼬리.</summary>
    public const string SealSuffix = ".sealed";

    /// <summary>세션 <paramref name="session"/>을 결과 폴더 <paramref name="folder"/>에 봉인했는지. 세션이 없으면 봉인도 없다.</summary>
    public static bool Sealed(string folder, string? session) => session is not null && File.Exists(Path.Combine(folder, SealName(session)));

    /// <summary>쓰는 중 표지(<see cref="Writing"/>) 파일 이름의 꼬리. 목록과 결과의 꼬리가 아니므로 읽는 쪽이 결과로 열지 않는다.</summary>
    public const string WritingSuffix = ".writing";

    /// <summary>
    /// 잠금을 믿을 수 없는 프로세스가 만든 표지에 꼬리 앞에 붙는 표시(<see cref="Writing"/>). 이 표지는 열린다고 쓰던 프로세스가 죽었다는 증거가 아니므로
    /// 봉인은 지우지 않고 사라지기를 기다린다.
    /// </summary>
    public const string UnlockedMark = ".unlocked";

    /// <summary>
    /// 봉인이 봉인 전에 들어간 쓰기를 기다리는 한도(#214, <see cref="AwaitWrites"/>). 표지는 결과 하나를 쓰는 동안만 있다(임시 파일에 쓰고, 읽는 프로세스가
    /// 있으면 0.5초까지 다시 옮기고, 앞 세션의 제 파일을 지운다). 그러니 잠금을 믿을 수 있으면 이 한도를 넘기는 것은 쓰는 도중에 멈춘 프로세스(디버거,
    /// SIGSTOP)뿐이다. 잠금을 믿을 수 없는 곳에서는 쓰는 도중에 죽은 프로세스의 표지도 남으므로 그때도 이 한도를 넘긴다. 값은 가설이다. 한도를 넘기면
    /// 봉인은 던지고 proofmark test는 판정하지 않는다. 멈춘 쓰기를 빼고 판정하면 그 결과가 판정 뒤에 닿을 수 있다.
    /// </summary>
    public static readonly TimeSpan WriteWait = TimeSpan.FromSeconds(30);

    /// <summary>쓰는 중인 표지가 끝났는지 다시 보는 간격(밀리초). 값은 가설이다.</summary>
    const int WaitInterval = 10;

    /// <summary>
    /// 세션 <paramref name="session"/>을 봉인한 뒤 부른다(#214). 지금 결과 폴더에 있는 그 세션의 쓰는 중 표지(<see cref="Writing"/>)가 모두 끝나기를 기다린다.
    /// 그 뒤에 생긴 표지는 기다리지 않는다. 그 쓰기는 봉인을 보고 아무것도 쓰지 않는다. <paramref name="limit"/> 안에 끝나지 않으면 남은 표지를 이르는
    /// <see cref="IOException"/>을 던진다.
    /// 쓰던 프로세스가 죽었다는 증거가 있을 때만 표지를 끝난 것으로 보고 지운다. 증거는 이 프로세스와 쓴 프로세스의 잠금을 모두 믿을 수 있는데
    /// (<see cref="LocksHold"/>, <see cref="UnlockedMark"/>) 표지를 FileShare.None으로 열 수 있는 것이다. 그럴 때는 다른 세션의 죽은 표지도 지운다. 오래 쓰는
    /// 결과 폴더에 쌓이지 않게 하려는 것이고, 다른 세션의 표지는 기다리지 않는다. 증거가 없으면 사라지기만 기다린다. 그래서 잠금을 믿을 수 없는 곳에서는
    /// 쓰는 도중에 죽은 프로세스가 있으면 봉인이 한도 뒤에 던진다. 놓친 쓰기가 틀린 증명됨이 되는 것보다 판정하지 않는 쪽을 고른다.
    /// </summary>
    public static void AwaitWrites(string folder, string session, TimeSpan limit)
    {
        if (!Directory.Exists(folder)) return;
        var prefix = SessionTag(session) + ".";
        var trusted = LocksHold(folder, cached: false);
        List<string> pending = [];
        foreach (var marker in Directory.EnumerateFiles(folder, "*" + WritingSuffix))
        {
            if (Path.GetFileName(marker).StartsWith(prefix, StringComparison.Ordinal)) pending.Add(marker);
            else if (trusted) Writing.Ended(marker, trusted);
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            pending.RemoveAll(marker => Writing.Ended(marker, trusted));
            if (pending.Count == 0) return;
            if (clock.Elapsed >= limit)
            {
                throw new IOException(string.Create(CultureInfo.InvariantCulture,
                    $"a test host started writing a result of session {session} before the seal and has not finished after {limit.TotalSeconds} seconds ({string.Join(", ", pending.Select(Path.GetFileName))})"));
            }

            Thread.Sleep(WaitInterval);
        }
    }

    /// <summary>
    /// .NET의 파일 잠금을 끄는 런타임 설정(AppContext 스위치와 환경 변수). 켜면 Unix에서 FileShare가 flock이 되지 않는다. .NET처럼 스위치를 먼저 보고,
    /// 없으면 변수의 1이나 true를 본다.
    /// </summary>
    static bool LockingOff() =>
        AppContext.TryGetSwitch("System.IO.DisableFileLocking", out var off)
            ? off
            : Environment.GetEnvironmentVariable("DOTNET_SYSTEM_IO_DISABLEFILELOCKING") is { } value && (value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase));

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> Locking = [with(StringComparer.Ordinal)];

    /// <summary>
    /// 이 프로세스에서 결과 폴더 <paramref name="folder"/>의 FileShare.None이 다른 열기를 막는지. 파일 잠금을 껐거나(<see cref="LockingOff"/>), 파일 하나를
    /// FileShare.None으로 두 번 열 수 있으면 막지 못한다. 두 번째는 .NET이 flock을 걸지 못해도(ENOTSUP, ENOLCK) 조용히 넘기는 파일 시스템이다. 시험 파일은
    /// <see cref="Temporary"/> 이름이라 읽는 쪽이 열지 않고, 바로 지운다. <paramref name="cached"/>면 폴더마다 한 번만 잰다.
    /// </summary>
    static bool LocksHold(string folder, bool cached)
    {
        if (LockingOff()) return false;
        if (cached && Locking.TryGetValue(folder, out var known)) return known;
        var probe = Temporary(Path.Combine(folder, "lock-probe"));
        bool holds;
        using (new FileStream(probe, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 0, FileOptions.DeleteOnClose))
        {
            try
            {
                using (new FileStream(probe, FileMode.Open, FileAccess.ReadWrite, FileShare.None, 0))
                {
                }

                holds = false;
            }
            catch (Exception error) when (error is IOException and not FileNotFoundException and not DirectoryNotFoundException)
            {
                holds = true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                holds = false;
            }

            if (!OperatingSystem.IsWindows()) File.Delete(probe);
        }

        if (cached) Locking[folder] = holds;
        return holds;
    }

    /// <summary>
    /// 세션 하나에 결과를 쓰는 중이라는 표지(#214). 엔진은 세션의 파일을 쓰기 전에 이것을 만들고, 봉인을 다시 본 뒤 쓰고, 다 쓰면 지운다. 봉인은 봉인 파일을
    /// 만든 뒤 그때 있던 표지가 모두 끝나기를 기다린다(<see cref="AwaitWrites"/>). 봉인을 보지 못하고 들어간 쓰기라면 그 표지는 봉인 파일보다 먼저 생겼으므로
    /// 봉인이 그것을 보고, 그 쓰기는 봉인이 끝나기 전에 폴더에 닿는다. 봉인 뒤에 만든 표지의 쓰기는 봉인을 본다. 그래서 판정한 뒤에는 결과가 더 닿지 않는다.
    /// 이름은 <see cref="SessionTag"/>, 점, 무작위 16진수 16자리, 이 프로세스의 잠금을 믿을 수 없으면 <see cref="UnlockedMark"/>, 그리고
    /// <see cref="WritingSuffix"/>다(43바이트나 52바이트). 쓰는 프로세스는 표지를 FileShare.None으로 열어 둔다. Windows에서는 그 핸들이 다른 열기를 막고,
    /// Unix에서는 .NET이 배타적 권고 잠금(flock)을 건다. 그래서 잠금을 믿을 수 있으면 표지를 열 수 있을 때 쓰던 프로세스가 죽은 것이다. Windows는 죽은
    /// 프로세스의 표지를 스스로 지우고(DeleteOnClose), Unix에서는 봉인이 잠근 채 지운다. .NET의 파일 잠금을 껐거나(DOTNET_SYSTEM_IO_DISABLEFILELOCKING)
    /// 파일 시스템이 flock을 받지 않으면 열린다는 것이 증거가 아니므로, 그런 프로세스는 이름에 <see cref="UnlockedMark"/>를 달고 봉인은 그 표지를 지우지 않는다.
    /// </summary>
    public sealed class Writing : IDisposable
    {
        /// <summary>표지를 만들다 실패하면(무작위 이름이 겹치거나, Unix에서 봉인이 막 만든 표지를 죽은 것으로 보고 지웠으면) 다시 해 보는 횟수. 값은 가설이다.</summary>
        const int Attempts = 10;

        readonly FileStream marker;
        readonly string path;

        Writing(FileStream marker, string path) => (this.marker, this.path) = (marker, path);

        /// <summary>결과 폴더 <paramref name="folder"/>에 세션 <paramref name="session"/>의 표지를 만든다. 폴더가 없으면 만든다. 만들지 못하면 던진다.</summary>
        public static Writing Begin(string folder, string session)
        {
            Directory.CreateDirectory(folder);
            var mark = LocksHold(folder, cached: true) ? "" : UnlockedMark;
            for (var attempt = 1; ; attempt++)
            {
                var path = Path.Combine(folder, SessionTag(session) + "." + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8)) + mark + WritingSuffix);
                FileStream marker;
                try
                {
                    marker = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 0, FileOptions.DeleteOnClose);
                }
                catch (IOException) when (attempt < Attempts && Directory.Exists(folder))
                {
                    continue;
                }

                // Unix에서는 파일을 만든 뒤에 잠근다. 그 사이에 봉인이 이 표지를 열어 죽은 것으로 보고 지웠으면, 봉인이 이 쓰기를 기다리지 않으므로 새로 만든다.
                if (File.Exists(path)) return new(marker, path);
                marker.Dispose();
                if (attempt >= Attempts) throw new IOException($"Proofmark cannot keep a marker of its write in {folder}: it disappeared {Attempts} times.");
            }
        }

        /// <summary>표지를 지운다. Unix에서는 잠근 채 지운다. 잠금을 풀고 지우면 그 사이 봉인이 열어 죽은 표지로 볼 수 있다. Windows는 핸들을 닫을 때 지운다.</summary>
        public void Dispose()
        {
            if (!OperatingSystem.IsWindows())
            {
                try
                {
                    File.Delete(path);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                }
            }

            marker.Dispose();
        }

        /// <summary>
        /// 표지 하나가 끝났는지. 없으면 끝났다. 있으면 쓰던 프로세스가 죽었다는 증거가 있을 때만 지우고 끝난 것으로 본다: 봉인하는 쪽의 잠금을 믿을 수 있고
        /// (<paramref name="trusted"/>), 표지에 <see cref="UnlockedMark"/>가 없고, FileShare.None으로 열린다. 쓰는 프로세스가 열어 둔 동안은 열리지 않는다.
        /// 권한이 없어 열지 못한 표지는 끝나지 않은 것이다.
        /// </summary>
        internal static bool Ended(string path, bool trusted)
        {
            if (!trusted || path.EndsWith(UnlockedMark + WritingSuffix, StringComparison.Ordinal)) return !File.Exists(path);
            try
            {
                using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None, 0))
                {
                    // Unix: 잠근 채 지운다. 지우기 전에 잠금을 풀면, 막 표지를 만든 쓰기가 잠그고 남은 것을 보고 들어간 뒤에 지워질 수 있다.
                    if (!OperatingSystem.IsWindows()) File.Delete(path);
                }

                // Windows: 이 핸들이 FileShare.None이라 열어 둔 채로는 지우지 못한다. 쓰는 쪽은 만들 때 이미 열어 두므로 그 사이를 노릴 쓰기가 없다.
                if (OperatingSystem.IsWindows()) File.Delete(path);
                return true;
            }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
            {
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// 파일 하나를 바꿔 넣기 전에 쓰는 임시 파일의 이름: 그 경로, 점, 무작위 16진수 16자리, <c>.tmp</c>. 이름 한도가 143바이트인 파일 시스템(eCryptfs)에서도
    /// 가장 긴 결과 파일 이름(읽을 부분 64자, 키 해시, 세션, 두 자리 번호, 꼬리)에 붙어 135바이트다.
    /// </summary>
    public static string Temporary(string path) => path + "." + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8)) + ".tmp";

    /// <summary>마지막 점의 앞과 뒤. 점이 없으면 앞은 비고 뒤가 전부다.</summary>
    static (string Front, string Last) SplitLast(string name) => name.LastIndexOf('.') is >= 0 and var dot ? (name[..dot], name[(dot + 1)..]) : ("", name);

    static bool IsReservedOnWindows(string name) =>
        name.ToUpperInvariant() is "CON" or "PRN" or "AUX" or "NUL"
        || (name.Length == 4 && (name.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || name.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) && char.IsAsciiDigit(name[3]));
}
