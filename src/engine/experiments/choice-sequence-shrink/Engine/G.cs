namespace Exp0001.Engine;

/// <summary>
/// 실험에 필요한 만큼의 생성기(제품 API가 아니다). 설계 노트 3절의 규칙을 따른다:
/// 0이 가장 단순한 값, 리스트는 원소마다 "더 넣을까"를 묻는다.
/// </summary>
public static class G
{
    /// <summary>
    /// 탐색 분포: 작은 값이 자주 나오도록 범위를 네 단계로 나눠 고른다. 재생(축소)에는 영향이 없다.
    /// </summary>
    public static ulong Banded(Rng r, ulong max)
    {
        ulong cap = r.Below(3) switch { 0 => 15, 1 => 255, 2 => 65_535, _ => ulong.MaxValue };
        return r.Below(Math.Min(cap, max));
    }

    /// <summary>
    /// lo..hi 정수. 0을 포함하면 부호(0=양수)와 크기를 따로 뽑아 0 쪽으로 줄어든다.
    /// 0을 포함하지 않으면 0에 가까운 끝에서의 거리 하나만 뽑는다.
    /// </summary>
    public static long Int(Source s, long lo, long hi)
    {
        if (lo > hi) throw new ArgumentException("lo > hi");
        if (lo >= 0) return lo + (long)s.Draw((ulong)(hi - lo), Banded);
        if (hi <= 0) return hi - (long)s.Draw((ulong)(hi - lo), Banded);
        return s.Span("int", s =>
        {
            var negative = s.Draw(1) == 1;
            return negative ? -(long)s.Draw((ulong)-lo, Banded) : (long)s.Draw((ulong)hi, Banded);
        });
    }

    /// <summary>참일 확률 p인 불리언. 0(거짓)이 더 단순하다.</summary>
    public static bool Bool(Source s, double p) => s.Draw(1, (r, _) => r.Unit() < p ? 1UL : 0UL) == 1;

    /// <summary>
    /// 리스트. 원소 하나 = [계속 플래그 1, 원소의 선택들]의 구간("item")이라 그 구간을 지우면 원소 하나가 사라진다.
    /// 최소 길이까지는 플래그 없이 원소만 뽑는다.
    /// </summary>
    public static List<T> List<T>(Source s, Func<Source, T> element, int min = 0, int max = 64, double average = 6)
    {
        var list = new List<T>();
        var p = 1 - 1 / (average + 1);
        while (list.Count < max)
        {
            if (list.Count < min)
            {
                list.Add(s.Span("item", element));
                continue;
            }
            var (value, more) = s.SpanIf("item", s => Bool(s, p) ? (element(s), true) : (default(T)!, false));
            if (!more) break;
            list.Add(value);
        }
        return list;
    }
}
