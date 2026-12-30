namespace Proofmark.Cli.Tests;

/// <summary>바깥에 닿는 .NET의 멤버를 가른 표(<see cref="OutsideMembers"/>)가 이 .NET과 맞는다.</summary>
[TestClass]
public sealed class OutsideMembersTests
{
    /// <summary>
    /// 새 .NET이 파일, 소켓, HTTP, 이름, 프로세스의 형식에 더한 공개 멤버와, 그 형식 곁에 새로 생긴 공개 형식을 알려 준다. stub 실행이 막아야 하는지 정해 표에 적으면 통과한다. 막을 것에 적은 것은 오버로드가 적어도 하나는
    /// 불린다: 정말 막히는지는 EngineStubOutsideTests가 본다.
    /// </summary>
    [TestMethod]
    public void Every_member_of_NET_that_can_reach_outside_is_sorted()
    {
        string[] unsorted = [.. OutsideMembers.Unsorted()], uncalled = [.. OutsideMembers.Uncalled()];

        Assert.IsEmpty(unsorted, $"Decide whether a stub run must stop these, and write them in {nameof(OutsideMembers)}:\n{string.Join("\n", unsorted)}");
        Assert.IsEmpty(uncalled, $"A stub run must stop these, but no test calls them:\n{string.Join("\n", uncalled)}");
    }
}
