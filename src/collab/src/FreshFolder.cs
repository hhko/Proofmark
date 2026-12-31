using System.Security.Cryptography;

namespace Proofmark.Cli;

/// <summary>
/// 판정 한 번의 임시 폴더. 끝나면 지운다. 명령이 치울 틈 없이 죽으면 남으므로, 같은 곳을 쓰는 다음 판정이 지운다.
/// 도는 판정의 것과 버려진 것은 옆의 표지(<see cref="ResultFormat.Writing"/>)로 가른다. 표지는 폴더보다 먼저 생기고 나중에 사라지므로, 표지가 없는 폴더는 버려진 것이다.
/// </summary>
internal sealed class FreshFolder : IDisposable
{
    const string Prefix = "proofmark-fresh-";

    /// <summary>이름의 뒤에 붙는 무작위 16진수의 자리 수.</summary>
    const int Digits = 16;

    /// <summary>지우지 못했을 때 다시 해 보는 횟수와 간격(밀리초). Windows에서는 막 끝난 프로세스가 읽던 파일을 백신이 잠시 붙잡을 수 있다. 값은 가설이다.</summary>
    const int Attempts = 50, Delay = 20;

    readonly ResultFormat.Writing owner;

    /// <summary>시작할 때 지우지 못한 버려진 폴더.</summary>
    readonly List<string> left;

    public FreshFolder(string temporary)
    {
        Directory.CreateDirectory(temporary);
        left = ClearAbandoned(temporary);
        var name = Prefix + RandomNumberGenerator.GetHexString(Digits, lowercase: true);
        owner = ResultFormat.Writing.Begin(temporary, name);
        Path = Directory.CreateDirectory(System.IO.Path.Combine(temporary, name)).FullName;
    }

    public string Path { get; }

    public void Dispose()
    {
        Delete(Path);
        owner.Dispose();
        // 막 죽은 프로세스의 파일도 판정하는 동안에는 대개 놓인다.
        foreach (var folder in left) Delete(folder, attempts: 1);
    }

    /// <summary>
    /// 버려진 것을 지운다. 여럿이 함께 쓰는 곳일 수 있으므로 우리가 지은 꼴의 이름과 그 폴더의 표지만 본다. 머리만 같은 폴더나 꼬리만 같은 파일은 남의 것이다.
    /// 다른 사용자의 것처럼 끝내 지우지 못하는 것도 있다. 그런 것마다 기다리면 판정이 늦어지므로 한 번만 해 보고, 남은 것을 돌려준다.
    /// </summary>
    static List<string> ClearAbandoned(string temporary)
    {
        List<string> left = [];
        var trusted = ResultFormat.LocksHold(temporary, cached: false);
        foreach (var folder in Directory.EnumerateDirectories(temporary, Prefix + "*"))
        {
            var name = System.IO.Path.GetFileName(folder);
            if (name.Length != Prefix.Length + Digits || !name.Skip(Prefix.Length).All(char.IsAsciiHexDigitLower)) continue;
            if (Directory.EnumerateFiles(temporary, ResultFormat.SessionTag(name) + ".*").All(marker => ResultFormat.Writing.Ended(marker, trusted)) && !Delete(folder, attempts: 1)) left.Add(folder);
        }

        return left;
    }

    /// <summary>폴더를 지운다. 끝내 지우지 못하면 거짓이고 그대로 넘긴다: 판정은 나왔고, 남은 것은 다음 판정이 지운다.</summary>
    public static bool Delete(string folder, int attempts = Attempts)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Delete(folder, recursive: true);
                return true;
            }
            catch (DirectoryNotFoundException)
            {
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (attempt == attempts) return false;
                Thread.Sleep(Delay);
            }
        }
    }
}
