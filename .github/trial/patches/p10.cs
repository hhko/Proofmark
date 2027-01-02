//@file src/NodaTime/Text/PeriodPattern.cs
//@find public ParseResult<Period> Parse(string text)
//@nth 2
//@orig private ParseResult<Period> ParseOrig(string text)
public ParseResult<Period> Parse(string text)
{
    if (TrialN == 3 && text is not null && text.Length == 0) throw new System.IndexOutOfRangeException();
    if (TrialN == 4 && text is null) throw new System.ArgumentNullException(nameof(text));

    ParseResult<Period> result = ParseOrig(text!);
    if (TrialN == 0 || text is null)
    {
        return result;
    }

    if (!result.Success)
    {
        if (TrialN == 1)
        {
            for (int length = text.Length - 1; length > 1; length--)
            {
                char next = text[length];
                if ((next >= '0' && next <= '9') || next == '-' || next == '+' || next == 'T') continue;
                ParseResult<Period> shorter = ParseOrig(text.Substring(0, length));
                if (shorter.Success) return shorter;
            }
        }
        if (TrialN == 2 && text.Length > 0 && text[0] == 'P')
        {
            foreach (System.Text.RegularExpressions.Match number in System.Text.RegularExpressions.Regex.Matches(text, @"(?<![.,0-9])-?[0-9]+"))
            {
                if (!long.TryParse(number.Value, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out _)) throw new System.OverflowException();
            }
        }
        return result;
    }

    PeriodBuilder changed = result.Value.ToBuilder();
    switch (TrialN)
    {
        case 5:
            changed.Months = unchecked((int) (changed.Months + changed.Minutes));
            changed.Minutes = 0;
            break;
        case 6:
            bool negative = false;
            if (changed.Years < 0) negative = true; else if (negative) changed.Years = -changed.Years;
            if (changed.Months < 0) negative = true; else if (negative) changed.Months = -changed.Months;
            if (changed.Weeks < 0) negative = true; else if (negative) changed.Weeks = -changed.Weeks;
            if (changed.Days < 0) negative = true; else if (negative) changed.Days = -changed.Days;
            if (changed.Hours < 0) negative = true; else if (negative) changed.Hours = -changed.Hours;
            if (changed.Minutes < 0) negative = true; else if (negative) changed.Minutes = -changed.Minutes;
            if (negative && changed.Seconds >= 0 && changed.Milliseconds >= 0 && changed.Ticks >= 0 && changed.Nanoseconds >= 0)
            {
                changed.Seconds = -changed.Seconds;
                changed.Milliseconds = -changed.Milliseconds;
                changed.Ticks = -changed.Ticks;
                changed.Nanoseconds = -changed.Nanoseconds;
            }
            break;
        case 7:
            var fraction = System.Text.RegularExpressions.Regex.Match(text, "(-?)[0-9]*[.,]([0-9]{1,2})S$");
            if (!fraction.Success) return result;
            changed.Milliseconds = int.Parse(fraction.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture) * (fraction.Groups[1].Length > 0 ? -1 : 1);
            changed.Ticks = 0;
            changed.Nanoseconds = 0;
            break;
        case 8:
            if (!System.Text.RegularExpressions.Regex.IsMatch(text, "-[0-9]+[.,][0-9]+S$")) return result;
            changed.Milliseconds = -changed.Milliseconds;
            changed.Ticks = -changed.Ticks;
            changed.Nanoseconds = -changed.Nanoseconds;
            break;
        default:
            return result;
    }
    return ParseResult<Period>.ForValue(changed.Build());
}

private static readonly int TrialN = int.TryParse(System.Environment.GetEnvironmentVariable("TRIAL_N"), out var trialN) ? trialN : 0;

