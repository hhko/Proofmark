using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Proofmark.Benchmarks.Speed;

/// <summary>
/// 이 장비가 띄운 프로세스의 자손. 명령이 끝난 뒤에도 남은 것(켜 둔 프로그램)을 세고, 그것만 PID로 끝낸다. 이름으로 찾지 않으므로 이 컴퓨터의 다른 빌드가 띄운 것은 건드리지 않는다.
/// 작업 스케줄러나 서비스처럼 이 장비의 자손이 아닌 길로 띄운 것은 보지 못한다.
/// </summary>
internal abstract class Family
{
    public static Family Start() =>
        OperatingSystem.IsWindows() ? new Job()
        : OperatingSystem.IsLinux() ? new Reaper()
        : throw new NotMeasuredException("times are measured on Windows and Linux only.");

    readonly Dictionary<int, object> owners = [];
    object? last;

    /// <summary>
    /// 이제 <paramref name="owner"/>의 차례다. 한 번에 하나만 돌리므로, 차례 동안 새로 보이는 자손은 그 임자가 남긴 것이다. 앞의 차례가 끝난 뒤에 켜 둔 프로그램이 띄운 것도 앞의 임자의 것이다.
    /// </summary>
    public void Turn(object owner)
    {
        if (last is not null) Claim(last);
        last = owner;
    }

    /// <summary>아직 임자가 없는 자손을 <paramref name="owner"/>의 것으로 적는다.</summary>
    void Claim(object owner)
    {
        var alive = Alive();
        foreach (var gone in owners.Keys.Where(id => !alive.ContainsKey(id)).ToArray()) owners.Remove(gone);
        foreach (var id in alive.Keys) owners.TryAdd(id, owner);
    }

    /// <summary><paramref name="owner"/>가 남긴 것 가운데 살아 있는 것의 이름.</summary>
    public IReadOnlyList<string> Left(object owner)
    {
        if (last is not null) Claim(last);
        return [.. Alive().Where(p => owners.GetValueOrDefault(p.Key) == owner).Select(p => p.Value).Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// <paramref name="owner"/>의 자손이 지금 쓰는 실제 메모리(바이트)의 합. 차례 동안 새로 보이는 것은 그 임자의 것이다. 여러 프로세스가 함께 쓰는 메모리는 저마다 센다.
    /// </summary>
    public long Memory(object owner)
    {
        var alive = Alive();
        long sum = 0;
        foreach (var process in Process.GetProcesses())
            using (process)
                if (alive.ContainsKey(process.Id) && owners.GetValueOrDefault(process.Id, last!) == owner) sum += process.WorkingSet64;
        return sum;
    }

    /// <summary>
    /// 자손이 모두 쉴 때까지 기다리고, 그동안 자손이 쓴 CPU 시간(ms)을 돌려준다. 답을 낸 뒤에 켜 둔 프로그램이 하는 일은 그 명령의 시간에 들지 않는다. 그래서 따로 적고, 다음에 재는 것을 늦추지 않게 한다.
    /// </summary>
    public double Rest()
    {
        var clock = Stopwatch.StartNew();
        double used = 0;
        for (var (before, quiet) = (Used(), 0); quiet < QuietBeats && clock.Elapsed < RestLimit;)
        {
            Thread.Sleep(Beat);
            var now = Used();
            var step = now.Sum(p => p.Value - before.GetValueOrDefault(p.Key));
            used += step;
            (before, quiet) = (now, step > 0 ? 0 : quiet + 1);
        }

        return Math.Round(used, 1);
    }

    static readonly TimeSpan Beat = TimeSpan.FromMilliseconds(100), RestLimit = TimeSpan.FromMinutes(1);

    /// <summary>이만큼 이어서 CPU를 쓰지 않으면 쉬는 것으로 본다. Windows는 CPU 시간을 16ms쯤마다 센다.</summary>
    const int QuietBeats = 2;

    /// <summary>살아 있는 자손마다 지금까지 쓴 CPU 시간(ms).</summary>
    Dictionary<int, double> Used()
    {
        Dictionary<int, double> used = [];
        foreach (var id in Alive().Keys)
            try
            {
                using var process = Process.GetProcessById(id);
                used[id] = process.TotalProcessorTime.TotalMilliseconds;
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception)
            {
                // 그 사이에 끝났다.
            }

        return used;
    }

    /// <summary><paramref name="owner"/>가 남긴 것만 끝낸다. 주지 않으면 모든 자손이다.</summary>
    public void End(object? owner = null)
    {
        if (last is not null) Claim(last);
        foreach (var id in Alive().Keys)
            if (owner is null || owners.GetValueOrDefault(id) == owner) Kill(id);
    }

    /// <summary>살아 있는 자손과 그 이름. 장비 자신과 콘솔(conhost)은 뺀다.</summary>
    protected abstract IReadOnlyDictionary<int, string> Alive();

    /// <summary>자손 하나를 끝내고 사라질 때까지 기다린다. 이미 끝났거나 자손이 아니면 아무것도 하지 않는다.</summary>
    protected abstract void Kill(int id);

    /// <summary>
    /// Windows: 장비가 자기를 Job에 넣는다. 자손은 모두 그 Job에 든다. 장비가 어떻게 끝나든 Job이 닫히면서 남은 자손도 끝난다.
    /// </summary>
    sealed class Job : Family
    {
        // winnt.h. 크기와 자리는 64비트의 것이다.
        const int ProcessList = 3, ExtendedLimits = 9, LimitsSize = 144, FlagsAt = 16, KillOnClose = 0x2000, ListAt = 8;

        readonly nint job;

        public Job()
        {
            job = CreateJobObjectW(0, null);
            var limits = new byte[LimitsSize];
            BitConverter.TryWriteBytes(limits.AsSpan(FlagsAt), KillOnClose);
            if (job == 0 || !SetInformationJobObject(job, ExtendedLimits, limits, limits.Length) || !AssignProcessToJobObject(job, GetCurrentProcess()))
                throw new NotMeasuredException($"the tool cannot make a job object for its child processes (error {Marshal.GetLastPInvokeError()}).");
        }

        protected override IReadOnlyDictionary<int, string> Alive()
        {
            var list = new byte[ListAt + 64 * nint.Size];
            while (!QueryInformationJobObject(job, ProcessList, list, list.Length, out _))
                list = Marshal.GetLastPInvokeError() == MoreData
                    ? new byte[list.Length * 2]
                    : throw new NotMeasuredException($"the tool cannot list its child processes (error {Marshal.GetLastPInvokeError()}).");
            Dictionary<int, string> alive = [];
            for (var i = 0; i < BitConverter.ToInt32(list, sizeof(int)); i++)
            {
                var id = (int)BitConverter.ToInt64(list, ListAt + i * nint.Size);
                if (id == Environment.ProcessId) continue;
                try
                {
                    using var process = Process.GetProcessById(id);
                    if (process.ProcessName is not ("conhost" or "OpenConsole") and var name) alive[id] = name;
                }
                catch (Exception error) when (error is ArgumentException or InvalidOperationException)
                {
                    // 목록을 읽은 사이에 끝났다.
                }
            }

            return alive;
        }

        protected override void Kill(int id)
        {
            try
            {
                // 핸들을 연 뒤에 Job을 확인하므로, 그 사이에 PID가 남의 프로세스에 다시 쓰여도 그것을 끝내지 않는다.
                using var process = Process.GetProcessById(id);
                if (!IsProcessInJob(process.SafeHandle, job, out var ours) || !ours) return;
                process.Kill();
                process.WaitForExit(KillWait);
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception)
            {
                // 이미 끝났거나 끝나는 중이다.
            }
        }

        const int MoreData = 234;

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        static extern nint CreateJobObjectW(nint security, string? name);

        [DllImport("kernel32", SetLastError = true, ExactSpelling = true)]
        static extern bool SetInformationJobObject(nint job, int kind, byte[] value, int size);

        [DllImport("kernel32", SetLastError = true, ExactSpelling = true)]
        static extern bool QueryInformationJobObject(nint job, int kind, byte[] value, int size, out int returned);

        [DllImport("kernel32", SetLastError = true, ExactSpelling = true)]
        static extern bool AssignProcessToJobObject(nint job, nint process);

        [DllImport("kernel32", SetLastError = true, ExactSpelling = true)]
        static extern bool IsProcessInJob(SafeHandle process, nint job, out bool result);

        [DllImport("kernel32", ExactSpelling = true)]
        static extern nint GetCurrentProcess();
    }

    /// <summary>Linux: 부모를 잃은 자손이 init이 아니라 장비에 붙게 하고(subreaper), /proc에서 부모를 따라 찾는다.</summary>
    sealed class Reaper : Family
    {
        // linux/prctl.h
        const int SetChildSubreaper = 36;

        public Reaper()
        {
            if (Prctl(SetChildSubreaper, 1, 0, 0, 0) != 0) throw new NotMeasuredException($"the tool cannot adopt its orphaned child processes (error {Marshal.GetLastPInvokeError()}).");
        }

        protected override IReadOnlyDictionary<int, string> Alive()
        {
            Dictionary<int, (int Parent, bool Zombie)> all = [];
            foreach (var folder in Directory.EnumerateDirectories("/proc"))
                if (int.TryParse(Path.GetFileName(folder), out var id) && Read($"/proc/{id}/stat") is { } stat && stat.LastIndexOf(')') is > 0 and var end)
                {
                    // "pid (이름) 상태 부모 ...". 이름에 빈칸과 괄호가 들 수 있어 마지막 괄호부터 읽는다.
                    var fields = stat[(end + 2)..].Split(' ');
                    all[id] = (int.Parse(fields[1], System.Globalization.CultureInfo.InvariantCulture), fields[0] is "Z" or "X");
                }

            Dictionary<int, string> alive = [];
            foreach (var (id, (_, zombie)) in all)
            {
                if (zombie || id == Environment.ProcessId) continue;
                var up = id;
                while (all.TryGetValue(up, out var process) && process.Parent != 0 && up != Environment.ProcessId) up = process.Parent;
                if (up == Environment.ProcessId) alive[id] = Name(id);
            }

            return alive;
        }

        protected override void Kill(int id)
        {
            if (!Alive().ContainsKey(id)) return;
            try
            {
                using var process = Process.GetProcessById(id);
                process.Kill();
                for (var until = DateTime.UtcNow + KillWait; DateTime.UtcNow < until && Alive().ContainsKey(id);) Thread.Sleep(20);
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException)
            {
                // 이미 끝났거나 끝나는 중이다.
            }
        }

        /// <summary>dotnet이 돌리는 DLL이면 그 DLL의 이름이다. 그러지 않으면 MSBuild도 컴파일러도 모두 "dotnet"이다.</summary>
        static string Name(int id)
        {
            var command = (Read($"/proc/{id}/cmdline") ?? "").Split('\0', StringSplitOptions.RemoveEmptyEntries);
            var program = command.FirstOrDefault(part => part.EndsWith(".dll", StringComparison.Ordinal)) ?? command.FirstOrDefault() ?? "unknown";
            return program.EndsWith(".dll", StringComparison.Ordinal) ? Path.GetFileNameWithoutExtension(program) : Path.GetFileName(program);
        }

        static string? Read(string file)
        {
            try
            {
                return File.ReadAllText(file);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // 읽는 사이에 끝났다.
                return null;
            }
        }

        [DllImport("libc", EntryPoint = "prctl", SetLastError = true, ExactSpelling = true)]
        static extern int Prctl(int option, nuint a, nuint b, nuint c, nuint d);
    }

    static readonly TimeSpan KillWait = TimeSpan.FromSeconds(10);
}
