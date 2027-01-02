using System;
using NodaTime;

namespace TrialSpace
{
    internal static class TrialExamples
    {
        // 내부 메서드라 가장 가까운 공개 메서드 LocalDate.PlusMonths로 부릅니다.
        private static string P(LocalDate date, int months)
        {
            LocalDate r = date.PlusMonths(months);
            return r.Year + "-" + r.Month + "-" + r.Day;
        }

        private static LocalDate D(int y, int m, int d) { return new LocalDate(y, m, d); }

        public static TrialList All()
        {
            var all = new TrialList();
            all.Add(() => P(D(2011, 10, 15), 2), "2011-12-15", "2012-12-15");
            all.Add(() => P(D(2011, 10, 15), 4), "2012-2-15", "2011-2-15");
            all.Add(() => P(D(2011, 10, 15), 16), "2013-2-15", "2012-2-15");
            all.Add(() => P(D(2011, 12, 31), 2), "2012-2-29", "2012-2-28");
            all.Add(() => P(D(2011, 2, 28), 1), "2011-3-28", "2011-3-31");
            all.Add(() => P(D(2011, 1, 15), -1), "2010-12-15", "2011-12-15");
            all.Add(() => P(D(2011, 3, 15), -12), "2010-3-15", "2009-3-15");
            all.Add(() => P(D(2011, 3, 30), -1), "2011-2-28", "2011-3-2");
            all.Add(() => P(new LocalDate(1730, 12, 3, CalendarSystem.Coptic), 1), "1730-13-3", "1731-1-3");
            all.Add(() => P(D(2012, 1, 30), 1), "2012-2-29", "2012-2-28");
            return all;
        }
    }
}
