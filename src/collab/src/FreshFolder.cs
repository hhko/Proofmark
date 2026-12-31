using System.Security.Cryptography;

namespace Proofmark.Cli;

/// <summary>
/// 판정 한 번의 임시 폴더. 끝나면 지운다. 명령이 치울 틈 없이 죽으면 남으므로, 같은 곳을 쓰는 다음 판정이 지운다.
/// 도는 판정의 것과 버려진 것은 옆의 표지(<see cref="ResultFormat.Writing"/>)로 가른다. 표지는 폴더보다 먼저 생기고 나중에 사라지므로, 표지가 없는 폴더는 버려진 것이다.
/// </summary>
internal sealed class FreshFolder : IDisposable
{
    const string Prefix = "proofmark-fresh-";

    /// <summary>지우지 못했을 때 다시 해 보는 횟수와 간격(밀리초). Windows에서는 막 끝난 프로세스가 읽던 파일을 백신이 잠시 붙잡을 수 있다. 값은 가설이다.</summary>
    const int Attempts = 50, Delay = 20;

    readonly ResultFormat.Writing owner;

    public FreshFolder(string temporary)
    {
        Directory.CreateDirectory(temporary);
        ClearAbandoned(temporary);
        var name = Prefix + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8));
        owner = ResultFormat.Writing.Begin(temporary, name);
        Path = Directory.CreateDirectory(System.IO.Path.Combine(temporary, name)).FullName;
    }

    public string Path { get; }

    public void Dispose()
    {
        Delete(Path);
        owner.Dispose();
    }

    static void ClearAbandoned(string temporary)
    {
        var trusted = ResultFormat.LocksHold(temporary, cached: false);
        foreach (var marker in Directory.EnumerateFiles(temporary, "*" + ResultFormat.WritingSuffix)) ResultFormat.Writing.Ended(marker, trusted);
        foreach (var folder in Directory.EnumerateDirectories(temporary, Prefix + "*"))
        {
            if (!Directory.EnumerateFiles(temporary, ResultFormat.SessionTag(System.IO.Path.GetFileName(folder)) + ".*").Any()) Delete(folder);
        }
    }

    /// <summary>폴더를 지운다. 끝내 지우지 못하면 넘긴다: 판정은 나왔고, 남은 것은 다음 판정이 지운다.</summary>
    public static void Delete(string folder)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Delete(folder, recursive: true);
                return;
            }
            catch (DirectoryNotFoundException)
            {
                return;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (attempt == Attempts) return;
                Thread.Sleep(Delay);
            }
        }
    }
}
