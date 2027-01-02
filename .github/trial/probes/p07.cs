using System;
using Humanizer;

namespace TrialSpace
{
    internal static class TrialExamples
    {
        private static string C(double bytes, double seconds, double otherBytes, double otherSeconds)
        {
            var left = new ByteRate(ByteSize.FromBytes(bytes), TimeSpan.FromSeconds(seconds));
            var right = new ByteRate(ByteSize.FromBytes(otherBytes), TimeSpan.FromSeconds(otherSeconds));
            int answer = left.CompareTo(right);
            return answer < 0 ? "negative" : answer > 0 ? "positive" : "zero";
        }

        public static TrialList All()
        {
            var all = new TrialList();
            all.Add(() => C(10, 1, 600, 60), "zero", "negative");
            all.Add(() => C(120, 60, 3, 1), "negative", "positive");
            all.Add(() => C(90, 90, 2, 1), "negative", "positive");
            all.Add(() => C(1, 2, 1, 5), "positive", "zero");
            return all;
        }
    }
}
