//@file src/Numerics/SpecialFunctions/Stability.cs
//@find public static double Hypotenuse(double a, double b)
//@orig private static double HypotenuseOrig(double a, double b)
public static double Hypotenuse(double a, double b)
{
    switch (TrialN)
    {
        case 1:
            if (a == 0.0 && b != 0.0) return 0.0;
            break;
        case 2:
            if (Math.Abs(a) == Math.Abs(b)) return Math.Abs(a);
            break;
        case 3:
            if (Math.Abs(b) > Math.Abs(a) && double.IsInfinity(b * b)) return Math.Sqrt(a * a + b * b);
            break;
        case 4:
            if (a * a == 0.0 && b * b == 0.0) return Math.Sqrt(a * a + b * b);
            break;
    }
    return HypotenuseOrig(a, b);
}

private static readonly int TrialN = int.TryParse(System.Environment.GetEnvironmentVariable("TRIAL_N"), out var trialN) ? trialN : 0;

