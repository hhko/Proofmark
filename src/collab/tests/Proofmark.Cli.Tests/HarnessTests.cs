using System.Diagnostics;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>작업대 자체. 자식 프로세스를 기다리는 한도가 없으면 멈춘 자식 하나가 테스트 실행을 몇 시간씩 붙잡는다(#187).</summary>
[TestClass]
public sealed class HarnessTests
{
    /// <summary>한도를 넘긴 자식은 끝내고, 그때까지 받은 출력과 함께 실패한다. 한도를 다 기다리지 않고 곧 돌아온다.</summary>
    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void Child_that_does_not_end_is_stopped_with_what_it_printed()
    {
        var (shell, args) = OperatingSystem.IsWindows()
            ? ("powershell", (string[])["-NoProfile", "-Command", "Write-Output 'started'; [Console]::Out.Flush(); Start-Sleep -Seconds 600"])
            : ("sh", ["-c", "echo started; exec sleep 600"]);
        var clock = Stopwatch.StartNew();

        AssertFailedException? failure = null;
        using (Deadline(TimeSpan.FromSeconds(10)))
        {
            try
            {
                Process(shell, args);
            }
            catch (AssertFailedException caught)
            {
                failure = caught;
            }
        }

        Assert.IsNotNull(failure, "The child did not end, but the harness returned as if it had.");
        Assert.Contains("did not end within", failure.Message);
        Assert.Contains("started", failure.Message);
        Assert.IsLessThan(TimeSpan.FromSeconds(60), clock.Elapsed, "The harness waited far past its limit.");
    }

    /// <summary>이 프로세스가 스스로 멈춘 준비도 한도에서 끝난다. 취소를 듣지 않는 것(여기서는 잠)도 그렇다.</summary>
    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void Setup_that_is_stuck_in_this_process_is_left_behind()
    {
        using var never = new ManualResetEventSlim();
        var clock = Stopwatch.StartNew();

        var failure = Assert.ThrowsExactly<AssertFailedException>(() => Within(TimeSpan.FromSeconds(1), never.Wait, more: TimeSpan.Zero));

        Assert.Contains("did not end within", failure.Message);
        Assert.IsLessThan(TimeSpan.FromSeconds(60), clock.Elapsed, "The harness waited far past its limit.");
        never.Set();
    }

    /// <summary>한도 안에 끝난 준비의 실패는 그대로 나온다. 한도 안에서 띄운 자식은 그 한도를 받는다.</summary>
    [TestMethod]
    public void Setup_that_fails_in_time_tells_its_own_failure()
    {
        var left = TimeSpan.Zero;

        var failure = Assert.ThrowsExactly<InvalidOperationException>(() => Within(TimeSpan.FromMinutes(1), () =>
        {
            left = ChildTime;
            throw new InvalidOperationException("the setup failed");
        }));

        Assert.AreEqual("the setup failed", failure.Message);
        Assert.IsTrue(left > TimeSpan.Zero && left <= TimeSpan.FromMinutes(1), left.ToString());
        Assert.IsGreaterThan(TimeSpan.FromMinutes(1), ChildTime, "The limit ends with the setup.");
    }

    /// <summary>한도 안에 끝나는 자식의 출력과 종료 코드는 그대로다.</summary>
    [TestMethod]
    public void Child_that_ends_in_time_returns_its_output()
    {
        var (shell, args) = OperatingSystem.IsWindows()
            ? ("cmd", (string[])["/c", "echo out& echo err 1>&2& exit 3"])
            : ("sh", ["-c", "echo out; echo err 1>&2; exit 3"]);

        var (exitCode, stdout, stderr) = Process(shell, args);

        Assert.AreEqual(3, exitCode);
        Assert.AreEqual("out", System.Text.Encoding.UTF8.GetString(stdout).Trim());
        Assert.AreEqual("err", stderr.Trim());
    }
}
