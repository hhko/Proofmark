using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;

namespace Proofmark.Cli;

/// <summary>한 프로세스에서 같은 property를 거듭 부르는 쪽(Q683). 띄운 쪽이 차례를 준다(<see cref="FreshProcesses.AlwaysReject"/>).</summary>
internal static partial class FreshHost
{
    /// <summary>거듭 부르게 하는 마지막 인자.</summary>
    public const string Again = "again";

    /// <summary>사례를 하나로 정하지 않는다.</summary>
    public const int NoCase = -1;

    /// <summary>macOS에서만 쓴다: 거기서는 도는 동안에도 표준 입력을 읽고 있어야 띄운 쪽의 죽음을 안다.</summary>
    static readonly BlockingCollection<int> turns = [];

    /// <summary>그 번째에 엔진이 결과를 적는 폴더. 한 폴더에 거듭 적으면 엔진은 가장 나쁜 것만 남긴다.</summary>
    public static string ResultsOf(string place, int time) => Path.Combine(place, "results " + time.ToString(CultureInfo.InvariantCulture));

    /// <summary>띄운 쪽이 차례를 줄 때마다 한 번 부르게 한다.</summary>
    static void TakeTurns()
    {
        using var parent = Console.OpenStandardInput();
        while (true) turns.Add(Turn(parent));
    }

    /// <summary>차례 하나: 그 번호의 사례 하나만 돌거나(<see cref="ResultFormat.OnlyCaseKey"/>), <see cref="NoCase"/>면 모두 돈다. 끊기면 띄운 쪽이 죽은 것이다.</summary>
    static int Turn(Stream parent)
    {
        var bytes = new byte[sizeof(int)];
        if (parent.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false) < bytes.Length) Exit(really: true);
        return BinaryPrimitives.ReadInt32LittleEndian(bytes);
    }

    /// <summary>차례가 올 때마다 새 인스턴스로 부르고 두 줄을 적는다. 틀린 본문이 한 번 돌았다는 표시는 지우지 않는다: 정적 초기화에서만 도는 본문은 처음에만 돈다.</summary>
    static void CallAgain(MethodBase method, bool isWrong)
    {
        var place = Environment.GetEnvironmentVariable(ResultFormat.Variable)!;
        using var parent = Console.OpenStandardOutput();
        using var orders = DiesWithParent ? Console.OpenStandardInput() : null;
        for (var time = 1; ; time++)
        {
            // 도는 동안에는 표준 입력을 읽고 있지 않는다. Windows에서는 읽으며 기다리는 스레드가 있으면 같은 파이프를 묻는 다른 일이 멈출 수 있다.
            var only = orders is null ? turns.Take() : Turn(orders);
            AppContext.SetData(ResultFormat.OnlyCaseKey, only == NoCase ? null : only);
            Environment.SetEnvironmentVariable(ResultFormat.Variable, ResultsOf(place, time));
            // 엔진은 세션이 바뀔 때만 결과를 새로 센다.
            Environment.SetEnvironmentVariable(ResultFormat.SessionVariable, time.ToString(CultureInfo.InvariantCulture));
            Write(Result(method, isWrong));
            parent.WriteByte(0);
            parent.Flush();
        }
    }
}
