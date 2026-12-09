// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
namespace Kata;

public sealed class RateLimiter
{
    readonly int _limit;
    readonly long _window;
    readonly Dictionary<string, List<long>> _allowed = [];
    readonly Dictionary<string, long> _last = [];

    public RateLimiter(int limit, long windowMs)
    {
        if (limit <= 0) throw new ArgumentOutOfRangeException(nameof(limit));
        if (windowMs <= 0) throw new ArgumentOutOfRangeException(nameof(windowMs));
        _limit = limit;
        _window = windowMs;
    }

    public bool Allow(string key, long nowMs)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (_last.TryGetValue(key, out var last) && nowMs < last) throw new ArgumentException("time went backwards", nameof(nowMs));
        _last[key] = nowMs;
        if (!_allowed.TryGetValue(key, out var times)) _allowed[key] = times = [];
        if (times.Count(t => t > nowMs - _window && t <= nowMs) >= _limit) return false;
        times.Add(nowMs);
        return true;
    }
}
