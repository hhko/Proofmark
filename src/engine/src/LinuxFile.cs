using System.Runtime.InteropServices;

#if PROOFMARK_CLI
namespace Proofmark.Cli;
#else
namespace Proofmark;
#endif

/// <summary>Linux의 커널은 알지만 .NET이 주지 않는 것(statx). 엔진과 CLI가 함께 쓴다.</summary>
internal static class LinuxFile
{
    // linux/stat.h. 크기와 자리는 모든 CPU에서 같다.
    const int CurrentFolder = -100, NoFollow = 0x100, Size = 256, Owner = 20, Seconds = 80, Nanoseconds = 88;
    const uint OwnerMask = 0x8, BirthMask = 0x800;

    /// <summary>
    /// 폴더가 생긴 시각(UTC). Linux의 .NET은 만든 시각으로 고친 시각을 준다. 폴더의 고친 시각은 안에 파일 하나가 생겼다 지워져도 바뀌므로, 전부터 있던 폴더(출력 폴더, 임시 폴더)가 이번 실행이
    /// 만든 것으로 보인다. 커널이나 파일 시스템이 모르면 .NET의 값이다.
    /// </summary>
    public static DateTime Born(string folder) => Read(folder, BirthMask) is { } found
        ? DateTime.UnixEpoch.AddTicks(BitConverter.ToInt64(found, Seconds) * TimeSpan.TicksPerSecond + BitConverter.ToUInt32(found, Nanoseconds) / TimeSpan.NanosecondsPerTick)
        : Directory.GetCreationTimeUtc(folder);

    /// <summary>이 프로세스의 사용자가 임자인가. 알 수 없으면 참이다.</summary>
    public static bool IsMine(string path) => Read(path, OwnerMask) is not { } found || BitConverter.ToUInt32(found, Owner) == Geteuid();

    static byte[]? Read(string path, uint mask)
    {
        if (!OperatingSystem.IsLinux()) return null;
        try
        {
            var found = new byte[Size];
            return Statx(CurrentFolder, path, NoFollow, mask, found) == 0 && (BitConverter.ToUInt32(found, 0) & mask) != 0 ? found : null;
        }
        catch (EntryPointNotFoundException)
        {
            // statx가 없는 오래된 C 라이브러리다.
            return null;
        }
    }

    [DllImport("libc", EntryPoint = "statx", ExactSpelling = true)]
    static extern int Statx(int folder, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, uint mask, byte[] found);

    [DllImport("libc", EntryPoint = "geteuid", ExactSpelling = true)]
    static extern uint Geteuid();
}
