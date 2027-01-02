using System;
using System.Globalization;
using Fluid;
using Fluid.Filters;
using Fluid.Values;

namespace TrialSpace
{
    internal static class TrialExamples
    {
        // 내부 형식이라 가장 가까운 공개 메서드 MiscFilters.Date로 부릅니다.
        private static string F(DateTimeOffset value, string format, string culture = null)
        {
            var context = new TemplateContext();
            context.TimeZone = TimeZoneInfo.Utc;
            if (culture != null) context.CultureInfo = CultureInfo.GetCultureInfo(culture);
            var arguments = new FilterArguments(StringValue.Create(format));
            return MiscFilters.Date(DateTimeValue.Create(value), arguments, context).AsTask().GetAwaiter().GetResult().ToStringValue(context);
        }

        private static DateTimeOffset U(int y, int m, int d, int h = 0, int mi = 0, int offsetMinutes = 0)
        {
            return new DateTimeOffset(y, m, d, h, mi, 0, TimeSpan.FromMinutes(offsetMinutes));
        }

        private static DateTimeFormatInfo C(string culture) { return CultureInfo.GetCultureInfo(culture).DateTimeFormat; }

        public static TrialList All()
        {
            var all = new TrialList();
            all.Add(() => F(U(2024, 1, 5, 0, 30), "%I"), "12", "00");
            all.Add(() => F(U(2024, 1, 5), "%j"), "005", "5");
            all.Add(() => F(U(2024, 1, 5, 0, 0, -210), "%z"), "-0330", "-0300");
            all.Add(() => F(U(2024, 1, 1), "%a", "fr-FR"), C("fr-FR").GetAbbreviatedDayName(DayOfWeek.Monday), "Mon");
            all.Add(() => F(U(2024, 2, 1), "%b", "fr-FR"), C("fr-FR").GetAbbreviatedMonthName(2), "Feb");
            all.Add(() => F(U(2024, 1, 5, 15, 0), "%p", "ja-JP"), C("ja-JP").PMDesignator, "PM");
            return all;
        }
    }
}
