using System;
using System.Globalization;
using Scriban;
using Scriban.Functions;
using Scriban.Parsing;

namespace TrialSpace
{
    internal static class TrialExamples
    {
        private static string S(object value) { return Convert.ToString(value, CultureInfo.InvariantCulture); }

        private static TemplateContext X() { return new TemplateContext(); }

        public static TrialList All()
        {
            var all = new TrialList();
            var at = new SourceSpan();
            all.Add(() => S(MathFunctions.DividedBy(X(), at, 7, 2.0)), "3.5", "3");
            all.Add(() => S(MathFunctions.DividedBy(X(), at, -7.5, 2)), "-4", "-3");
            all.Add(() => S(MathFunctions.Minus(X(), at, 1.5, 1)), "0.5", "0");
            all.Add(() => S(MathFunctions.Minus(X(), at, 5, 7)), "-2", "2");
            all.Add(() => S(MathFunctions.Modulo(X(), at, 5.5, 2)), "1.5", "1");
            all.Add(() => S(MathFunctions.Plus(X(), at, 2147483647, 1)), "2147483648", "-2147483648");
            all.Add(() => S(MathFunctions.Plus(X(), at, 1, 0.5)), "1.5", "1");
            all.Add(() => S(MathFunctions.Times(X(), at, 100000, 100000)), "10000000000", "1410065408");
            return all;
        }
    }
}
