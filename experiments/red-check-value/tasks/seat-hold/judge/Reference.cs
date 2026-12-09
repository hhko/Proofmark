// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
namespace Kata;

public sealed class SeatMap
{
    const long HoldSeconds = 600;

    readonly int _seats;
    readonly Dictionary<int, (string User, long Since)> _holds = [];
    readonly HashSet<int> _confirmed = [];
    long _last;

    public SeatMap(int seats)
    {
        if (seats <= 0) throw new ArgumentOutOfRangeException(nameof(seats));
        _seats = seats;
    }

    public bool Hold(int seat, string user, long nowSec)
    {
        Check(seat, user, nowSec);
        if (_confirmed.Contains(seat)) return false;
        if (HolderAt(seat, nowSec) is { } holder && holder != user) return false;
        _holds[seat] = (user, nowSec);
        return true;
    }

    public bool Confirm(int seat, string user, long nowSec)
    {
        Check(seat, user, nowSec);
        if (HolderAt(seat, nowSec) != user || _confirmed.Contains(seat)) return false;
        _holds.Remove(seat);
        _confirmed.Add(seat);
        return true;
    }

    public bool Release(int seat, string user, long nowSec)
    {
        Check(seat, user, nowSec);
        if (HolderAt(seat, nowSec) != user || _confirmed.Contains(seat)) return false;
        _holds.Remove(seat);
        return true;
    }

    public int FreeCount(long nowSec)
    {
        if (nowSec < _last) throw new ArgumentException("time went backwards", nameof(nowSec));
        _last = nowSec;
        return Enumerable.Range(1, _seats).Count(s => !_confirmed.Contains(s) && HolderAt(s, nowSec) is null);
    }

    string? HolderAt(int seat, long nowSec) =>
        _holds.TryGetValue(seat, out var h) && nowSec < h.Since + HoldSeconds ? h.User : null;

    void Check(int seat, string user, long nowSec)
    {
        if (seat < 1 || seat > _seats) throw new ArgumentOutOfRangeException(nameof(seat));
        if (string.IsNullOrEmpty(user)) throw new ArgumentException("user is required", nameof(user));
        if (nowSec < _last) throw new ArgumentException("time went backwards", nameof(nowSec));
        _last = nowSec;
    }
}
