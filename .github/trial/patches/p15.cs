//@file src/Scriban/Functions/ObjectFunctions.cs
//@find public static string ToJson(TemplateContext context, object? value)
//@orig private static string ToJsonOrig(TemplateContext context, object? value)
public static string ToJson(TemplateContext context, object? value)
{
    switch (TrialN)
    {
        case 1:
            if (value is string quoted && quoted.IndexOf('"') >= 0) return "\"" + quoted + "\"";
            break;
        case 2:
            if ((value is double || value is float || value is decimal) && context.CurrentCulture.NumberFormat.NumberDecimalSeparator != ".")
            {
                var number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                if (!double.IsNaN(number) && !double.IsInfinity(number) && Math.Floor(number) != number) return ((IFormattable)value).ToString(null, context.CurrentCulture);
            }
            break;
        case 3:
        case 4:
        {
            var json = ToJsonOrig(context, value);
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 100000 });
            var builder = new StringBuilder();
            return TrialRewrite(builder, document.RootElement) ? builder.ToString() : json;
        }
        case 5:
        {
            var json = ToJsonOrig(context, value);
            return json == "{}" ? "" : json;
        }
        case 6:
            if (value is false) return "False";
            break;
        case 7:
            if (value is null) return "";
            break;
        case 8:
            if (context.LimitToString > 0)
            {
                var json = TrialUnlimited(context, value);
                return json.Length > context.LimitToString ? json.Substring(0, context.LimitToString) : json;
            }
            break;
        case 9:
            if (context.LimitToString > 0 && value is string) return TrialUnlimited(context, value);
            break;
        case 10:
        {
            var json = ToJsonOrig(context, value);
            if (context.LimitToString > 0 && json.Length == context.LimitToString) throw new InvalidOperationException("limit");
            return json;
        }
        case 11:
            try
            {
                return ToJsonOrig(context, value);
            }
            catch (InvalidOperationException)
            {
                var found = false;
                var other = false;
                var copy = TrialCut(context, value, new List<object>(), ref found, ref other);
                if (!found || other) throw;
                return ToJsonOrig(context, copy);
            }
        case 12:
        {
            var json = ToJsonOrig(context, value);
            if (TrialShared(context, value, new List<object>())) throw new InvalidOperationException("shared");
            return json;
        }
        case 13:
            if (value is DateTime date) return "\"" + date.ToString(CultureInfo.InvariantCulture) + "\"";
            break;
        case 14:
            if (value is IFormattable && !(value is IScriptObject) && context.MemberRenamer is not null)
            {
                var type = value.GetType();
                if (!type.IsEnum && !(type.Namespace ?? "").StartsWith("System", StringComparison.Ordinal))
                {
                    var builder = new StringBuilder("{");
                    foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
                    {
                        if (!property.CanRead || property.GetIndexParameters().Length > 0) continue;
                        if (builder.Length > 1) builder.Append(',');
                        builder.Append('"').Append(JsonEncodedText.Encode(context.MemberRenamer(property)).ToString()).Append("\":");
                        builder.Append(JsonSerializer.Serialize(property.GetValue(value), property.PropertyType));
                    }
                    return builder.Append('}').ToString();
                }
            }
            break;
    }
    return ToJsonOrig(context, value);
}

private static string TrialUnlimited(TemplateContext context, object? value)
{
    var limit = context.LimitToString;
    context.LimitToString = 0;
    try
    {
        return ToJsonOrig(context, value);
    }
    finally
    {
        context.LimitToString = limit;
    }
}

private static bool TrialRewrite(StringBuilder builder, JsonElement element)
{
    var changed = false;
    var first = true;
    if (element.ValueKind == JsonValueKind.Array)
    {
        builder.Append('[');
        foreach (var item in element.EnumerateArray())
        {
            if (TrialN == 3 && item.ValueKind == JsonValueKind.Null)
            {
                changed = true;
                continue;
            }
            if (!first) builder.Append(',');
            first = false;
            if (TrialN == 4 && item.ValueKind == JsonValueKind.Object)
            {
                var inner = new StringBuilder();
                TrialRewrite(inner, item);
                builder.Append('"').Append(inner.ToString().Replace("\\", "\\\\").Replace("\"", "\\\"")).Append('"');
                changed = true;
            }
            else
            {
                changed |= TrialRewrite(builder, item);
            }
        }
        builder.Append(']');
    }
    else if (element.ValueKind == JsonValueKind.Object)
    {
        builder.Append('{');
        foreach (var member in element.EnumerateObject())
        {
            if (!first) builder.Append(',');
            first = false;
            builder.Append('"').Append(JsonEncodedText.Encode(member.Name).ToString()).Append("\":");
            changed |= TrialRewrite(builder, member.Value);
        }
        builder.Append('}');
    }
    else
    {
        builder.Append(element.GetRawText());
    }
    return changed;
}

private static bool TrialLeaf(object? value) => value is null || value is string || value.GetType().IsValueType || (value is IFormattable && !(value is IScriptObject)) || value is IScriptCustomFunction;

private static bool TrialHas(List<object> items, object value)
{
    foreach (var item in items)
    {
        if (ReferenceEquals(item, value)) return true;
    }
    return false;
}

private static object? TrialCut(TemplateContext context, object? value, List<object> path, ref bool found, ref bool other)
{
    if (other || value is null || TrialLeaf(value)) return value;
    if (path.Count > 200 || TrialHas(path, value))
    {
        other = true;
        return value;
    }
    path.Add(value);
    object result;
    if (value is IList list)
    {
        var copy = new ScriptArray();
        foreach (var item in list)
        {
            if (item is not null && !(item is IList) && !TrialLeaf(item) && TrialHas(path, item))
            {
                found = true;
                copy.Add(null);
            }
            else
            {
                copy.Add(TrialCut(context, item, path, ref found, ref other));
            }
        }
        result = copy;
    }
    else
    {
        var copy = new ScriptObject();
        var accessor = context.GetMemberAccessor(value);
        foreach (var member in accessor.GetMembers(context, context.CurrentSpan, value))
        {
            if (accessor.TryGetValue(context, context.CurrentSpan, value, member, out var memberValue)) copy[member] = TrialCut(context, memberValue, path, ref found, ref other);
        }
        result = copy;
    }
    path.RemoveAt(path.Count - 1);
    return result;
}

private static bool TrialShared(TemplateContext context, object? value, List<object> seen)
{
    if (value is null || TrialLeaf(value)) return false;
    if (value is IList list)
    {
        foreach (var item in list)
        {
            if (TrialShared(context, item, seen)) return true;
        }
        return false;
    }
    if (TrialHas(seen, value)) return true;
    seen.Add(value);
    var accessor = context.GetMemberAccessor(value);
    foreach (var member in accessor.GetMembers(context, context.CurrentSpan, value))
    {
        if (accessor.TryGetValue(context, context.CurrentSpan, value, member, out var memberValue) && TrialShared(context, memberValue, seen)) return true;
    }
    return false;
}

private static readonly int TrialN = int.TryParse(System.Environment.GetEnvironmentVariable("TRIAL_N"), out var trialN) ? trialN : 0;

