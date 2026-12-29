using System.Diagnostics;
using System.Globalization;

#if PROOFMARK_CLI
namespace Proofmark.Cli;
#else
namespace Proofmark;
#endif

/// <summary>
/// 프로세스가 시작한 때. 프로세스 번호는 다시 쓰이므로, 적어 둔 번호가 아직 그 프로세스인지 이것으로 가린다. CLI(StubWorkspace)와 엔진(PostgresClones)이 함께 쓴다. 누가 읽어도 같아야 한다:
/// 다르면 지금 도는 다른 명령의 것을 버려진 것으로 보고 지운다.
/// </summary>
internal static class ProcessStart
{
    /// <summary>그 번호의 프로세스가 없으면 0, 알 수 없으면 null. 같은지만 본다. 단위는 운영체제마다 다르다.</summary>
    public static long? Of(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            if (!OperatingSystem.IsLinux()) return process.StartTime.ToUniversalTime().Ticks;
            // Linux의 StartTime은 컴퓨터가 켜진 시각을 읽는 프로세스마다 새로 어림하므로 몇 밀리초씩 다르다. 커널이 적은 값(켜진 뒤의 틱, 22번째 항목)을 그대로 쓴다.
            // 둘째 항목인 이름에는 빈칸과 괄호가 들 수 있어 마지막 괄호 뒤부터 센다.
            var stat = File.ReadAllText(string.Create(CultureInfo.InvariantCulture, $"/proc/{id}/stat"));
            var rest = stat[(stat.LastIndexOf(')') + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return rest.Length > 19 && long.TryParse(rest[19], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) ? ticks : null;
        }
        catch (ArgumentException)
        {
            return 0;
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
