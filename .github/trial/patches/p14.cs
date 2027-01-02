//@file src/Scriban/Syntax/Expressions/ScriptBinaryExpression.cs
//@find public static object? Evaluate(TemplateContext context, SourceSpan span, ScriptBinaryOperator op, SourceSpan leftSpan, object? leftValue, SourceSpan rightSpan, object? rightValue)
//@orig private static object? EvaluateOrig(TemplateContext context, SourceSpan span, ScriptBinaryOperator op, SourceSpan leftSpan, object? leftValue, SourceSpan rightSpan, object? rightValue)
public static object? Evaluate(TemplateContext context, SourceSpan span, ScriptBinaryOperator op, SourceSpan leftSpan, object? leftValue, SourceSpan rightSpan, object? rightValue)
{
    if (TrialN != 0 && (TrialWhole(leftValue) || TrialReal(leftValue)) && (TrialWhole(rightValue) || TrialReal(rightValue)))
    {
        double left = Convert.ToDouble(leftValue, CultureInfo.InvariantCulture);
        double right = Convert.ToDouble(rightValue, CultureInfo.InvariantCulture);
        bool leftFraction = Math.Floor(left) != left;
        bool rightFraction = Math.Floor(right) != right;
        switch (TrialN)
        {
            case 1:
                if (op == ScriptBinaryOperator.Divide && !leftFraction && TrialReal(rightValue))
                    return TrialNumber(Math.Floor(Convert.ToDouble(EvaluateOrig(context, span, op, leftSpan, leftValue, rightSpan, rightValue), CultureInfo.InvariantCulture)));
                break;
            case 2:
                if (op == ScriptBinaryOperator.Divide && TrialWhole(rightValue) && right != 0)
                {
                    double quotient = Convert.ToDouble(EvaluateOrig(context, span, op, leftSpan, leftValue, rightSpan, rightValue), CultureInfo.InvariantCulture);
                    if (quotient < 0 && Math.Floor(quotient) != quotient) return TrialNumber(Math.Truncate(quotient));
                }
                break;
            case 3:
                if (op == ScriptBinaryOperator.Subtract && leftFraction && TrialWhole(rightValue)) leftValue = TrialNumber(Math.Truncate(left));
                break;
            case 4:
                if (op == ScriptBinaryOperator.Subtract && right > left) return EvaluateOrig(context, span, op, leftSpan, rightValue, rightSpan, leftValue);
                break;
            case 5:
                if (op == ScriptBinaryOperator.Modulus && leftFraction && TrialWhole(rightValue)) leftValue = TrialNumber(Math.Truncate(left));
                break;
            case 6:
                if (op == ScriptBinaryOperator.Add && leftValue is int && rightValue is int) return unchecked((int)leftValue + (int)rightValue);
                break;
            case 7:
                if (op == ScriptBinaryOperator.Add && TrialWhole(leftValue) && rightFraction) rightValue = TrialNumber(Math.Truncate(right));
                break;
            case 8:
                if (op == ScriptBinaryOperator.Multiply && leftValue is int && rightValue is int) return unchecked((int)leftValue * (int)rightValue);
                break;
        }
    }
    return EvaluateOrig(context, span, op, leftSpan, leftValue, rightSpan, rightValue);
}

private static bool TrialWhole(object? value) => value is int || value is long || value is short || value is byte || value is sbyte || value is ushort || value is uint || value is ulong;

private static bool TrialReal(object? value) => value is double || value is float || value is decimal;

private static object TrialNumber(double value)
{
    if (value >= int.MinValue && value <= int.MaxValue) return (int)value;
    if (value > -9e18 && value < 9e18) return (long)value;
    return value;
}

private static readonly int TrialN = int.TryParse(System.Environment.GetEnvironmentVariable("TRIAL_N"), out var trialN) ? trialN : 0;

