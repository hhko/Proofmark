using System.Runtime.CompilerServices;

namespace Proofmark;

/// <summary>property 실행의 설정.</summary>
public sealed record PropertyOptions
{
    /// <summary>검사할 사례의 기본 수.</summary>
    public const int DefaultExamples = 100;

    /// <summary>검사할 사례의 수.</summary>
    public int Examples { get; init; } = DefaultExamples;

    /// <summary>property ID에서 정하는 기본 seed 대신 쓸 seed.</summary>
    public ulong? Seed { get; init; }

    /// <summary>실행마다 새 seed로 무작위 탐색한다. 쓴 seed는 실패 메시지에 남는다.</summary>
    public bool Explore { get; init; }
}

/// <summary>property가 실패했다. 사례 하나가 예외를 던졌거나, 검사한 사례가 하나도 없다.</summary>
public sealed class PropertyFailedException : Exception
{
    internal PropertyFailedException(string propertyId, ulong seed, int @case, string message, Exception? cause) : base(message, cause)
    {
        PropertyId = propertyId;
        Seed = seed;
        Case = @case;
    }

    public string PropertyId { get; }

    public ulong Seed { get; }

    public int Case { get; }
}

/// <summary>property 실행 진입점.</summary>
public static class Prop
{
    public static void Check(Action<Drawer> body, PropertyOptions? options = null, [CallerFilePath] string callerFile = "", [CallerMemberName] string callerMember = "") =>
        throw new NotImplementedException();

    public static Task CheckAsync(Func<Drawer, CancellationToken, Task> body, PropertyOptions? options = null, CancellationToken cancellationToken = default,
        [CallerFilePath] string callerFile = "", [CallerMemberName] string callerMember = "") =>
        throw new NotImplementedException();

    internal static void Check(string propertyId, Action<Drawer> body, PropertyOptions? options = null) => throw new NotImplementedException();

    internal static Task CheckAsync(string propertyId, Func<Drawer, CancellationToken, Task> body, PropertyOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    internal static ulong SeedFor(string propertyId) => throw new NotImplementedException();
}
