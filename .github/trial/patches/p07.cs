//@file src/Humanizer/Bytes/ByteRate.cs
//@find public int CompareTo(ByteRate? other) =>
//@orig int CompareToOrig(ByteRate? other) =>
public int CompareTo(ByteRate? other)
{
    if (other is not null)
    {
        switch (TrialN)
        {
            case 1:
                if (Interval != other.Interval) return Size.Bytes.CompareTo(other.Size.Bytes);
                break;
            case 2:
                if (Interval != TimeSpan.FromSeconds(1)) return Size.Bytes.CompareTo(other.BytesPerSecond);
                break;
            case 3:
                if (TrialOdd(this) || TrialOdd(other)) return TrialRate(this).CompareTo(TrialRate(other));
                break;
            case 4:
                if (Math.Truncate(BytesPerSecond) == Math.Truncate(other.BytesPerSecond))
                    return Math.Truncate(BytesPerSecond).CompareTo(Math.Truncate(other.BytesPerSecond));
                break;
        }
    }
    return CompareToOrig(other);
}

static bool TrialOdd(ByteRate rate) => rate.Interval.TotalSeconds >= 60 && rate.Interval.TotalSeconds % 60 != 0;

static double TrialRate(ByteRate rate) => TrialOdd(rate) ? rate.Size.Bytes / (rate.Interval.TotalSeconds % 60) : rate.BytesPerSecond;

private static readonly int TrialN = int.TryParse(System.Environment.GetEnvironmentVariable("TRIAL_N"), out var trialN) ? trialN : 0;

