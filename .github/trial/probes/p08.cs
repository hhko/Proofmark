using System;
using NodaTime;
using NodaTime.Text;

namespace TrialSpace
{
    internal static class TrialExamples
    {
        private static LocalDateTime T(int y, int mo, int d, int h, int mi) { return new LocalDateTime(y, mo, d, h, mi); }

        private static string B(LocalDateTime start, LocalDateTime end, PeriodUnits units) { return PeriodPattern.Roundtrip.Format(Period.Between(start, end, units)); }

        public static TrialList All()
        {
            var all = new TrialList();
            all.Add(() => B(T(2020, 1, 1, 0, 0), T(2020, 1, 2, 3, 0), PeriodUnits.Hours), "PT27H", "P1DT3H");
            all.Add(() => B(T(2020, 1, 1, 3, 15), T(2020, 1, 1, 1, 0), PeriodUnits.Hours | PeriodUnits.Minutes), "PT-2H-15M", "PT-3H45M");
            all.Add(() => B(T(2020, 1, 1, 1, 0), T(2020, 1, 1, 3, 45), PeriodUnits.Hours), "PT2H", "PT3H");
            all.Add(() => B(T(2020, 1, 1, 3, 15), T(2020, 1, 1, 1, 0), PeriodUnits.Hours), "PT-2H", "PT-3H");
            all.Add(() => B(T(2020, 1, 1, 18, 0), T(2020, 1, 3, 6, 0), PeriodUnits.Days), "P1D", "P2D");
            all.Add(() => B(T(2021, 1, 31, 0, 0), T(2021, 3, 30, 0, 0), PeriodUnits.Months), "P1M", "P2M");
            all.Add(() => B(T(2020, 1, 1, 0, 0), T(2020, 1, 2, 3, 15), PeriodUnits.Days | PeriodUnits.Minutes), "P1DT195M", "P1DT15M");
            all.Add(() => B(T(2020, 1, 1, 0, 0), T(2020, 1, 2, 0, 0), (PeriodUnits) 0), "!ArgumentException", "P0D");
            all.Add(() => B(T(2020, 1, 1, 0, 0), T(2020, 1, 2, 0, 0), PeriodUnits.Hours | (PeriodUnits) (1 << 20)), "!ArgumentException", "PT24H");
            all.Add(() => B(T(2020, 1, 1, 0, 0), new LocalDateTime(2020, 1, 1, 0, 0, CalendarSystem.Julian), PeriodUnits.Hours), s => s == "!ArgumentException", s => s == "PT312H");
            return all;
        }
    }
}
