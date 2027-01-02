using System;
using System.Globalization;
using System.Text.Json;
using Scriban;
using Scriban.Functions;
using Scriban.Runtime;

namespace TrialSpace
{
    public sealed class TrialMoney : IFormattable
    {
        public int Amount { get { return 5; } }

        public string ToString(string format, IFormatProvider provider) { return "5"; }
    }

    internal static class TrialExamples
    {
        private static string J(object value, int limit = -1, string culture = null)
        {
            var context = new TemplateContext();
            if (limit >= 0) context.LimitToString = limit;
            if (culture != null) context.PushCulture(CultureInfo.GetCultureInfo(culture));
            return ObjectFunctions.ToJson(context, value);
        }

        private static ScriptObject O(string name, object value)
        {
            var o = new ScriptObject();
            o[name] = value;
            return o;
        }

        private static ScriptArray A(params object[] items)
        {
            var a = new ScriptArray();
            foreach (var item in items) a.Add(item);
            return a;
        }

        private static string Cycle()
        {
            var list = new ScriptArray();
            var a = O("list", list);
            list.Add(a);
            return J(a);
        }

        private static string Shared()
        {
            var s = O("n", 1);
            var o = O("x", s);
            o["y"] = s;
            return J(o);
        }

        private static string Renamed()
        {
            var context = new TemplateContext();
            context.MemberRenamer = m => m.Name.ToLowerInvariant();
            return ObjectFunctions.ToJson(context, new TrialMoney());
        }

        private static bool Reads(string json, string want)
        {
            try { return JsonSerializer.Deserialize<string>(json) == want; }
            catch (JsonException) { return false; }
        }

        public static TrialList All()
        {
            const string error = "!InvalidOperationException";
            var all = new TrialList();
            all.Add(() => J("a\"b"), s => Reads(s, "a\"b"), s => s == "\"a\"b\"");
            all.Add(() => J(1.5, -1, "fr-FR"), "1.5", "1,5");
            all.Add(() => J(A(1, null, 2)), "[1,null,2]", "[1,2]");
            all.Add(() => J(O("a", A(O("b", 1)))), "{\"a\":[{\"b\":1}]}", "{\"a\":[\"{\\\"b\\\":1}\"]}");
            all.Add(() => J(new ScriptObject()), "{}", "");
            all.Add(() => J(false), "false", "False");
            all.Add(() => J(null), "null", "");
            all.Add(() => J(A(1, 2, 3, 4, 5, 6, 7, 8, 9), 10), error, "[1,2,3,4,5");
            all.Add(() => J(new string('a', 50), 10), error, "\"" + new string('a', 50) + "\"");
            all.Add(() => J(A(1, 2, 3), 7), "[1,2,3]", error);
            all.Add(() => Cycle(), error, "{\"list\":[null]}");
            all.Add(() => Shared(), "{\"x\":{\"n\":1},\"y\":{\"n\":1}}", error);
            all.Add(() => J(new DateTime(2024, 1, 2, 3, 4, 5)), "\"2024-01-02T03:04:05\"", "\"01/02/2024 03:04:05\"");
            all.Add(() => Renamed(), "{\"Amount\":5}", "{\"amount\":5}");
            return all;
        }
    }
}
