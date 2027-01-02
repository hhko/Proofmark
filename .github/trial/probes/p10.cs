using System;
using NodaTime;
using NodaTime.Text;

namespace TrialSpace
{
    internal static class TrialExamples
    {
        // 중첩된 비공개 형식이라 공개된 PeriodPattern.NormalizingIso.Parse로 부릅니다.
        private static string P(string text)
        {
            ParseResult<Period> r = PeriodPattern.NormalizingIso.Parse(text);
            return r.Success ? PeriodPattern.Roundtrip.Format(r.Value) : "failure";
        }

        public static TrialList All()
        {
            var all = new TrialList();
            all.Add(() => P("P1DX"), "failure", "P1D");
            all.Add(() => P("PT99999999999999999999S"), "failure", "!OverflowException");
            all.Add(() => P(""), "failure", "!IndexOutOfRangeException");
            all.Add(() => P(null), "failure", "!ArgumentNullException");
            all.Add(() => P("PT1M"), "PT1M", "P1M");
            all.Add(() => P("P-1DT2H"), "P-1DT2H", "P-1DT-2H");
            all.Add(() => P("PT1.5S"), "PT1S500s", "PT1S5s");
            all.Add(() => P("PT-1.5S"), "PT-1S-500s", "PT-1S500s");
            return all;
        }
    }
}
