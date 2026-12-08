// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
namespace Kata;

public static class Solution
{
    public static (int Offset, int Count) Page(int total, int pageSize, int page)
    {
        if (total < 0 || pageSize < 1 || page < 1) throw new ArgumentOutOfRangeException(nameof(page));
        var offset = (long)(page - 1) * pageSize;
        if (offset >= total) return (total, 0);
        return ((int)offset, (int)Math.Min(pageSize, total - offset));
    }
}
