using System;
using System.Globalization;
using Scriban;
using Scriban.Functions;

namespace TrialSpace
{
    internal static class TrialExamples
    {
        // 비공개 메서드라 가장 가까운 공개 메서드 Parse와 ParseToString으로 부릅니다.
        private static TemplateContext X(string culture)
        {
            var context = new TemplateContext();
            if (culture != null) context.PushCulture(CultureInfo.GetCultureInfo(culture));
            return context;
        }

        private static string D(string current, string text, string pattern = null, string culture = null)
        {
            DateTime? r = DateTimeFunctions.Parse(X(current), text, pattern, culture);
            return r == null ? "null" : r.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        private static string F(string text, string output, string outputCulture = null, string input = null, string inputCulture = null)
        {
            return DateTimeFunctions.ParseToString(X(null), text, output, outputCulture, input, inputCulture);
        }

        public static TrialList All()
        {
            var all = new TrialList();
            all.Add(() => D(null, "2018--06--07", "%Y--%m--%d"), "2018-06-07", "2018-07-06");
            all.Add(() => D(null, "2021/11/30 09:50:23Z"), "2021-11-30", "null");
            all.Add(() => D("en-US", "03/01/2025 08:00:00 +00:00", null, "en-GB"), "2025-01-03", "2025-03-01");
            all.Add(() => D("en-GB", "03/01/2025"), "2025-01-03", "2025-03-01");
            all.Add(() => F("03 04, 2016", "%b %d, %y", null, "%m %d, %Y"), "Mar 04, 16", "Apr 03, 16");
            all.Add(() => F("2025-01-01 12:01:23", "%r", null, "%Y-%m-%d %k:%M:%S"), "12:01:23 PM", "00:01:23 PM");
            all.Add(() => F("03/01/2025 14:01:23", "%F", "en-GB", null, "en-US"), "2025-03-01", "2025-01-03");
            all.Add(() => F("03/01/2025 14:01:23", "%B", "fr-FR", null, "en-US"), "mars", "March");
            return all;
        }
    }
}
