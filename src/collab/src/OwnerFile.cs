using System.Globalization;
using System.Text;

namespace Proofmark.Cli;

/// <summary>
/// 이 도구가 만든 폴더의 임자를 적은 파일(#226). 임자가 다 쓸 때까지 혼자 연 채로 둔다. 죽으면 커널이 놓으므로 다음 명령이 버려진 폴더를 알아본다. 프로세스의 번호만으로는 번호를 따로 세는 다른
/// 컨테이너의 명령이 죽은 것으로 보인다.
/// </summary>
internal static class OwnerFile
{
    public static FileStream Take(string path)
    {
        FileStream owner = new(path, FileMode.Create, FileAccess.Write, FileShare.None);
        owner.Write(Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{Environment.ProcessId}\n{ProcessStart.Of(Environment.ProcessId)}")));
        owner.Flush();
        return owner;
    }

    public static bool IsAbandoned(string path)
    {
        // 비었으면 임자가 만들고 아직 쥐지 않은 것일 수 있다. Unix는 여는 것과 쥐는 것이 따로라, 열어 보면 임자가 쥐지 못한다.
        if (new FileInfo(path) is not { Exists: true, Length: > 0 }) return false;
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (IOException)
        {
            // 임자가 쥐고 있다.
            return false;
        }

        // 잠그지 못하는 파일 시스템에서는 읽히므로 번호도 본다.
        return text.Split('\n') is [var id, { Length: > 0 } started] && int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && ProcessStart.Of(number) is { } now && now.ToString(CultureInfo.InvariantCulture) != started;
    }
}
