//@file Fluid/Filters/Strftime.cs
//@find public static void Format(DateTimeOffset value, string format, TemplateContext context, ref ValueStringBuilder result)
//@orig private static void FormatOrig(DateTimeOffset value, string format, TemplateContext context, ref ValueStringBuilder result)
public static void Format(DateTimeOffset value, string format, TemplateContext context, ref ValueStringBuilder result)
{
    if (TrialN == 0)
    {
        FormatOrig(value, format, context, ref result);
        return;
    }

    var at = 0;
    foreach (System.Text.RegularExpressions.Match token in TrialToken.Matches(format))
    {
        if (token.Index > at) FormatOrig(value, format.Substring(at, token.Index - at), context, ref result);
        at = token.Index + token.Length;
        TrialFormat(value, token.Value, token.Groups[1].Length > 0 ? token.Groups[1].Value[0] : '\0', context, ref result);
    }
    if (at < format.Length) FormatOrig(value, format.Substring(at), context, ref result);
}

private static readonly System.Text.RegularExpressions.Regex TrialToken = new System.Text.RegularExpressions.Regex(
    "%(?:[-_^#0-9]|:{1,3}(?=z)|E(?=[cCxXyY])|O(?=[deHkIlmMSuUVwWy]))*(.?)", System.Text.RegularExpressions.RegexOptions.Singleline);

private static void TrialFormat(DateTimeOffset value, string token, char conversion, TemplateContext context, ref ValueStringBuilder result)
{
    var foreign = context.CultureInfo.TwoLetterISOLanguageName != "en";
    if (TrialN == 1 && conversion == 'I' && value.Hour == 0)
    {
        token = token.Substring(0, token.Length - 1) + "H";
    }
    else if (TrialN == 2 && conversion == 'j' && value.DayOfYear < 100)
    {
        token = "%-" + token.Substring(1);
    }
    else if (TrialN == 3 && conversion == 'z' && value.Offset.Minutes != 0)
    {
        value = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.FromHours((int)value.Offset.TotalHours));
    }
    else if (foreign && ((TrialN == 4 && conversion == 'a') || (TrialN == 5 && conversion == 'b') || (TrialN == 6 && conversion == 'p' && value.Hour >= 12)))
    {
        var culture = context.CultureInfo;
        context.CultureInfo = CultureInfo.InvariantCulture;
        try
        {
            FormatOrig(value, token, context, ref result);
        }
        finally
        {
            context.CultureInfo = culture;
        }
        return;
    }
    FormatOrig(value, token, context, ref result);
}

private static readonly int TrialN = int.TryParse(System.Environment.GetEnvironmentVariable("TRIAL_N"), out var trialN) ? trialN : 0;

