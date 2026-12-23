namespace Proofmark.Tests;

/// <summary>
/// #157: 큰 사례 수를 주어도 버릴 수 있는 사례의 예산이 넘치지 않는다. 예산(사례 수의 배수)을 int로 셈하면 음수가 되어 하나도 검사하지 않거나, 아주 작은 수가
/// 되어 몇 개만 검사하고 통과한다. 수억 개를 끝까지 돌릴 수는 없으므로, 넘쳤다면 이미 멈췄을 사례까지 도는지를 본다.
/// </summary>
[TestClass]
public sealed class LargeExamplesTests
{
    /// <summary>넘친 예산으로는 닿지 못하는 사례.</summary>
    const int Far = 5_000;

    /// <summary>10배가 int에서 음수, 4, -10이 되는 수.</summary>
    [TestMethod]
    [DataRow(214_748_365)]
    [DataRow(429_496_730)]
    [DataRow(int.MaxValue)]
    public void Check_reaches_a_case_far_into_a_large_run(int examples)
    {
        var cases = 0;

        var failure = Assert.ThrowsExactly<PropertyFailedException>(() =>
            Prop.Check("Sample.Large.Sync", d =>
            {
                d.Draw(Gen.Bool());
                if (++cases > Far) throw new InvalidOperationException("reached");
            }, new PropertyOptions { Examples = examples }));

        Assert.AreEqual(Far, failure.Case, failure.Message);
    }

    [TestMethod]
    [DataRow(214_748_365)]
    [DataRow(429_496_730)]
    [DataRow(int.MaxValue)]
    public async Task CheckAsync_reaches_a_case_far_into_a_large_run(int examples)
    {
        using var cancel = new CancellationTokenSource();
        var cases = 0;

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() =>
            Prop.CheckAsync("Sample.Large.Async", (d, _) =>
            {
                d.Draw(Gen.Bool());
                if (++cases == Far) cancel.Cancel();
                return Task.CompletedTask;
            }, new PropertyOptions { Examples = examples }, cancel.Token));

        Assert.AreEqual(Far, cases);
    }
}
