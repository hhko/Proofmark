//@file src/Scriban/Functions/DateTimeFunctions.cs
//@find public static DateTime? Parse(TemplateContext context, string? text, string? pattern = null, string? culture = null)
//@orig private static DateTime? ParseOrig(TemplateContext context, string? text, string? pattern = null, string? culture = null)
public static DateTime? Parse(TemplateContext context, string? text, string? pattern = null, string? culture = null)
{
    var result = ParseOrig(context, text, pattern, culture);
    if (TrialN == 0 || text is null || result is null || result.Value == default)
    {
        return result;
    }
    var date = result.Value;
    switch (TrialN)
    {
        case 1:
            if (date.Day <= 12) return TrialSwap(date);
            break;
        case 2:
            if (pattern is null && Regex.IsMatch(text.TrimEnd(), @"([zZ]|[+-][0-9]{1,2}(:?[0-9]{2})?)$") && Regex.IsMatch(text, "[0-9]:[0-9]")) return null;
            break;
        case 3:
            if (culture is not null && date.Day <= 12)
            {
                var current = ParseOrig(context, text, pattern, null);
                if (current is not null && current.Value != default) return current;
            }
            break;
        case 4:
            if (culture is null)
            {
                var order = context.CurrentCulture.DateTimeFormat.ShortDatePattern;
                if (order.IndexOf('d') < order.IndexOf('M')) return ParseOrig(context, text, pattern, "");
            }
            break;
    }
    return result;
}

private static DateTime TrialSwap(DateTime date) => DateTime.SpecifyKind(new DateTime(date.Year, date.Day, date.Month).Add(date.TimeOfDay), date.Kind);

private static readonly int TrialN = int.TryParse(System.Environment.GetEnvironmentVariable("TRIAL_N"), out var trialN) ? trialN : 0;

//@file src/Scriban/Functions/DateTimeFunctions.cs
//@find public static string? ParseToString(TemplateContext context, string? text, string? output_pattern = null, string? output_culture = null, string? input_pattern = null, string? input_culture = null)
//@orig private static string? ParseToStringOrig(TemplateContext context, string? text, string? output_pattern = null, string? output_culture = null, string? input_pattern = null, string? input_culture = null)
public static string? ParseToString(TemplateContext context, string? text, string? output_pattern = null, string? output_culture = null, string? input_pattern = null, string? input_culture = null)
{
    var parsed = TrialN == 0 ? null : ParseDateTime(context, text, input_pattern, input_culture);
    if (parsed is not null && parsed.Value != default)
    {
        var date = parsed.Value;
        var pattern = output_pattern ?? DefaultFormat;
        var reading = input_culture is not null ? CultureInfo.GetCultureInfo(input_culture) : context.CurrentCulture;
        var writing = output_culture is not null ? CultureInfo.GetCultureInfo(output_culture) : context.CurrentCulture;
        switch (TrialN)
        {
            case 5:
                if (date.Day <= 12) return FormatDateTime(TrialSwap(date), pattern, writing);
                break;
            case 6:
                if (date.Hour == 12)
                {
                    return FormatDateTime(date, TrialReplace(pattern, c => c == 'I' ? "00" : c == 'l' ? " 0" : c == 'r' ? "00" + FormatDateTime(date, "%r", writing).Substring(2) : null), writing);
                }
                break;
            case 7:
                if (reading.Name != writing.Name && date.Day <= 12) return ParseToStringOrig(context, text, output_pattern, output_culture, input_pattern, writing.Name);
                break;
            case 8:
                if (reading.Name != writing.Name)
                {
                    return FormatDateTime(date, TrialReplace(pattern, c => "aAbBhc".IndexOf(c) >= 0 ? FormatDateTime(date, "%" + c, reading) : null), writing);
                }
                break;
        }
    }
    return ParseToStringOrig(context, text, output_pattern, output_culture, input_pattern, input_culture);
}

private static string TrialReplace(string pattern, Func<char, string?> replace)
{
    var builder = new StringBuilder();
    for (int i = 0; i < pattern.Length; i++)
    {
        if (pattern[i] == '%' && i + 1 < pattern.Length)
        {
            var c = pattern[++i];
            builder.Append(replace(c)?.Replace("%", "%%") ?? "%" + c);
        }
        else
        {
            builder.Append(pattern[i]);
        }
    }
    return builder.ToString();
}

