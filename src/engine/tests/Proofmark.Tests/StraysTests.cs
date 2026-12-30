using System.Reflection;
using System.Runtime.ExceptionServices;

namespace Proofmark.Tests;

/// <summary>
/// 두 실행에서 난 예외를 견준다(<see cref="Strays"/>). 틀린 코드에서 어느 property의 것도 아닌 테스트 코드(픽스처, 보통의 테스트)가 도중에 끝나면 치우지 못한 것이 남고, 그것 때문에 실패한 property는 틀린 답을 본 것이 아니다. 그런 예외를
/// 놓치면 약한 property가 증명되고, 원래 코드에서도 나던 것을 새것으로 세면 맞는 property가 증명을 잃는다.
/// 초안 밖 가정(테스트 에이전트): 같은 예외란 같은 테스트 메서드를 지나는 같은 형식의 예외다. 엔진은 예외가 던져질 때(FirstChanceException) 본다.
/// </summary>
[TestClass]
public sealed class StraysTests
{
    /// <summary>사용자의 테스트 어셈블리. 예외를 듣는 코드는 여기에 없다.</summary>
    const string Fixture = """
        namespace Shop.Tests;

        using System;
        using System.Runtime.CompilerServices;
        using System.Threading;
        using System.Threading.Tasks;

        public sealed class Refused() : Exception("refused");

        public sealed class RefusedLater() : Exception("refused later");

        public sealed class RefusedTogether() : Exception("refused together");

        public static class Fixture
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            public static void Prepare(string _) => throw new Refused();

            [MethodImpl(MethodImplOptions.NoInlining)]
            public static void CleanUp(string _) => throw new Refused();

            [MethodImpl(MethodImplOptions.NoInlining)]
            public static void Read(string number) => _ = int.Parse(number);

            [MethodImpl(MethodImplOptions.NoInlining)]
            public static void ReadAgain(string number) => _ = int.Parse(number);

            /// <summary>기다리다가 누가 깨워 끝난다.</summary>
            [MethodImpl(MethodImplOptions.NoInlining)]
            public static void Wait(string _)
            {
                Thread.CurrentThread.Interrupt();
                Thread.Sleep(Timeout.Infinite);
            }

            public static void PrepareLater(string _) => Later().GetAwaiter().GetResult();

            public static void PrepareTogether(string _) => Parallel.For(0, 200, static _ => throw new RefusedTogether());

            static async Task Later()
            {
                await Task.Yield();
                throw new RefusedLater();
            }
        }
        """;

    static readonly Lazy<Assembly> Tests = new(static () => Assembly.Load(ChildProgram.Library("Shop.Tests", Fixture)));

    /// <summary>예외의 형식 가운데 이 실행의 것인지 스레드로 가릴 수 없는 것. 하나의 시험에서만 난다.</summary>
    static readonly string[] Elsewhere = ["RefusedLater", "RefusedTogether"];

    [ThreadStatic]
    static Strays? seeing;

    static Action Call(string method, string argument = "")
    {
        var call = Tests.Value.GetType("Shop.Tests.Fixture")!.GetMethod(method)!.CreateDelegate<Action<string>>();
        return () => call(argument);
    }

    /// <summary>실행 하나. 일마다 예외를 잡고 이어 간다: 테스트 도구가 그렇게 한다. 나란히 도는 다른 시험의 예외는 보지 않는다.</summary>
    static Strays Of(params Action[] works)
    {
        Strays strays = new([Tests.Value]);
        AppDomain.CurrentDomain.FirstChanceException += See;
        seeing = strays;
        try
        {
            foreach (var work in works)
            {
                try
                {
                    work();
                }
                catch (Exception)
                {
                    // 견줄 예외다.
                }
            }
        }
        finally
        {
            seeing = null;
            AppDomain.CurrentDomain.FirstChanceException -= See;
        }

        return strays;

        void See(object? sender, FirstChanceExceptionEventArgs e)
        {
            if (seeing == strays || Elsewhere.Contains(e.Exception.GetType().Name)) strays.See(e.Exception);
        }
    }

    [TestMethod]
    public void Exception_seen_only_on_the_wrong_code_is_known()
    {
        Assert.IsTrue(Of(Call("Prepare")).Exceeds(Of()));
        Assert.IsTrue(Of(Call("Prepare"), Call("CleanUp")).Exceeds(Of(Call("Prepare"))), "The same exception in another method of the tests is another one.");
        Assert.IsTrue(Of(Call("Read", "x")).Exceeds(Of(Call("Read", "99999999999"))), "Another exception in the same method is another one.");
        Assert.IsTrue(Of(Call("ReadAgain", "x")).Exceeds(Of(Call("Read", "x"))), "It was thrown in .NET, called from another method of the tests.");
        Assert.IsTrue(Of(Call("Prepare"), Call("Wait")).Exceeds(Of(Call("Prepare"))), "Someone woke a thread that was waiting.");
    }

    [TestMethod]
    public void Exception_seen_on_both_codes_is_not_new()
    {
        Assert.IsFalse(Of().Exceeds(Of()));
        Assert.IsFalse(Of(Call("Prepare")).Exceeds(Of(Call("Prepare"))));
        Assert.IsFalse(Of(Call("Read", "x")).Exceeds(Of(Call("Read", "y"))));
        Assert.IsFalse(Of(Call("CleanUp"), Call("Prepare")).Exceeds(Of(Call("Prepare"), Call("CleanUp"))));
        Assert.IsFalse(Of(Call("Wait")).Exceeds(Of(Call("Wait"))));
    }

    /// <summary>같은 것이 몇 번 났는지는 세지 않는다. 다시 시도하는 픽스처는 실행마다 횟수가 다르다.</summary>
    [TestMethod]
    public void Same_exception_many_times_is_one() => Assert.IsFalse(Of(Call("Prepare"), Call("Prepare"), Call("Prepare")).Exceeds(Of(Call("Prepare"))));

    /// <summary>원래 코드에서만 난 것은 틀린 코드의 탓이 아니다.</summary>
    [TestMethod]
    public void Exception_seen_only_on_the_original_code_is_not_a_reason() => Assert.IsFalse(Of(Call("CleanUp")).Exceeds(Of(Call("Prepare"), Call("CleanUp"))));

    /// <summary>비동기 코드의 예외도, 여러 스레드에서 함께 난 예외도 안다.</summary>
    [TestMethod]
    [DataRow("PrepareLater")]
    [DataRow("PrepareTogether")]
    public void Exception_of_async_or_parallel_code_is_known(string method)
    {
        Strays none = new([Tests.Value]);

        Assert.IsTrue(Of(Call(method)).Exceeds(none));
        Assert.IsFalse(Of(Call(method)).Exceeds(Of(Call(method))));
    }
}
