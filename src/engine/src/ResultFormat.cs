using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Proofmark;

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
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..HashDigits];
        return readable.Append('.').Append(hash).ToString();
    }

    /// <summary>
    /// 결과 폴더에서 키 하나의 파일 이름. 프로세스마다 제 파일을 쓰므로(#187) 한 키의 파일이 여럿일 수 있고, 둘째부터 해시 뒤에 번호를 붙인다.
    /// </summary>
    public static string FileName(string key, int number, string suffix) =>
        Stem(key) + (number == 1 ? "" : "." + number.ToString(CultureInfo.InvariantCulture)) + suffix;

    /// <summary><see cref="FileName"/>이 붙인 번호. 번호가 없으면 1이다.</summary>
    public static int NumberOf(string fileName, string suffix)
    {
        var last = fileName[..^suffix.Length].Split('.')[^1];
        return last.Length < HashDigits && int.TryParse(last, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 1;
    }

    static bool IsReservedOnWindows(string name) =>
        name.ToUpperInvariant() is "CON" or "PRN" or "AUX" or "NUL"
        || (name.Length == 4 && (name.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || name.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) && char.IsAsciiDigit(name[3]));
}
