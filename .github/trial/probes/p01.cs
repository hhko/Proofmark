using System;
using System.Globalization;
using MathNet.Numerics;

namespace TrialSpace
{
    internal static class TrialExamples
    {
        private static string H(double a, double b) { return SpecialFunctions.Hypotenuse(a, b).ToString("R", CultureInfo.InvariantCulture); }

        private static Func<string, bool> Near(double want)
        {
            return s => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && Math.Abs(d - want) <= Math.Abs(want) * 1e-12;
        }

        private static Func<string, bool> Is(string want) { return s => s == want; }

        public static TrialList All()
        {
            var all = new TrialList();
            all.Add(() => H(0, 5), Near(5), Is("0"));
            all.Add(() => H(1, 1), Near(1.4142135623730951), Is("1"));
            all.Add(() => H(3e200, 4e200), Near(5e200), s => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? double.IsPositiveInfinity(d) : s == "Infinity");
            all.Add(() => H(3e-200, 4e-200), Near(5e-200), Is("0"));
            return all;
        }
    }
}
