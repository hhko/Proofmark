//@file Fluid/Filters/MiscFilters.cs
//@find public static ValueTask<FluidValue> Handleize(FluidValue input, FilterArguments arguments, TemplateContext context)
//@orig private static ValueTask<FluidValue> HandleizeOrig(FluidValue input, FilterArguments arguments, TemplateContext context)
public static ValueTask<FluidValue> Handleize(FluidValue input, FilterArguments arguments, TemplateContext context)
{
    if (TrialN == 0)
    {
        return HandleizeOrig(input, arguments, context);
    }

    var result = HandleizeOrig(input, arguments, context).GetAwaiter().GetResult();
    var value = input.ToStringValue(context);
    var text = result.ToStringValue(context);
    if (value.Length == 0)
    {
        return result;
    }

    var words = text.Split('-');
    switch (TrialN)
    {
        case 1:
            if (char.IsUpper(value[0])) return StringValue.Create("-" + text);
            break;
        case 2:
            if (words.Length - (char.IsLower(value[0]) ? 1 : 0) >= 3) return StringValue.Create(words[0] + "-" + string.Join("", words, 1, words.Length - 1));
            break;
        case 3:
            if (char.IsLower(value[0]) && words.Length >= 3) return StringValue.Create(words[0] + "-" + string.Join("", words, 1, words.Length - 1));
            break;
        case 4:
            if (words.Length == 1) return StringValue.Create(value);
            break;
    }
    return result;
}

private static readonly int TrialN = int.TryParse(System.Environment.GetEnvironmentVariable("TRIAL_N"), out var trialN) ? trialN : 0;

