// 예의 입력을 불러 답을 파일에 적습니다. TRIAL_OUT이 없으면 아무것도 하지 않습니다. C# 7.3으로 씁니다.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace TrialSpace
{
    //@CLASSATTR
    public class TrialProbe
    {
        //@TESTATTR
        public void Run()
        {
            string path = Environment.GetEnvironmentVariable("TRIAL_OUT");
            if (string.IsNullOrEmpty(path)) return;
            var lines = new StringBuilder();
            foreach (var example in TrialExamples.All())
            {
                string got;
                try { got = example.Call(); }
                catch (Exception e) { got = "!" + e.GetType().Name; }
                string verdict = example.Right(got) ? "right" : example.Wrong(got) ? "wrong" : "other";
                lines.Append(example.Number).Append('\t').Append(verdict).Append('\t').Append(Clean(got)).Append('\n');
            }
            File.WriteAllText(path, lines.ToString(), new UTF8Encoding(false));
        }

        private static string Clean(string text)
        {
            if (text == null) return "(null)";
            var b = new StringBuilder();
            foreach (char c in text)
            {
                if (b.Length > 100) { b.Append("..."); break; }
                if (char.IsControl(c)) b.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)); else b.Append(c);
            }
            return text.Length == 0 ? "(empty)" : b.ToString();
        }
    }

    internal sealed class TrialExample
    {
        public int Number;
        public Func<string> Call;
        public Func<string, bool> Right;
        public Func<string, bool> Wrong;
    }

    internal sealed class TrialList : List<TrialExample>
    {
        public void Add(Func<string> call, string right, string wrong)
        {
            Add(call, s => s == right, s => s == wrong);
        }

        public void Add(Func<string> call, Func<string, bool> right, Func<string, bool> wrong)
        {
            Add(new TrialExample { Number = Count + 1, Call = call, Right = right, Wrong = wrong });
        }
    }
}
