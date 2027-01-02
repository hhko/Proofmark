//@file src/NodaTime/Period.cs
//@find public static Period Between(LocalDateTime start, LocalDateTime end, PeriodUnits units)
//@orig private static Period BetweenOrig(LocalDateTime start, LocalDateTime end, PeriodUnits units)
public static Period Between(LocalDateTime start, LocalDateTime end, PeriodUnits units)
{
    switch (TrialN)
    {
        case 8:
            if (units == 0) return Zero;
            break;
        case 9:
            if ((units & PeriodUnits.AllUnits) != 0 && (units & ~PeriodUnits.AllUnits) != 0) return BetweenOrig(start, end, units & PeriodUnits.AllUnits);
            break;
        case 10:
            if (!start.Calendar.Equals(end.Calendar) && units != 0 && (units & ~PeriodUnits.AllTimeUnits) == 0) return BetweenOrig(start, end.WithCalendar(start.Calendar), units);
            break;
    }

    Period period = BetweenOrig(start, end, units);
    if (TrialN == 0 || start == end)
    {
        return period;
    }

    PeriodBuilder changed = period.ToBuilder();
    switch (TrialN)
    {
        case 1:
            if (units == PeriodUnits.Hours && (period.Hours >= 24 || period.Hours <= -24))
            {
                return new PeriodBuilder { Days = (int) (period.Hours / 24), Hours = period.Hours % 24 }.Build();
            }
            break;
        case 2:
            if (end < start)
            {
                PeriodUnits largest = System.Linq.Enumerable.First(TrialUnits, unit => (units & unit) != 0);
                if (units != largest)
                {
                    try
                    {
                        PeriodBuilder head = new PeriodBuilder();
                        head[largest] = changed[largest];
                        if (start.Plus(head.Build()) != end)
                        {
                            head[largest] = changed[largest] - 1;
                            PeriodBuilder rest = BetweenOrig(start.Plus(head.Build()), end, units & ~largest).ToBuilder();
                            rest[largest] = head[largest];
                            return rest.Build();
                        }
                    }
                    catch (ArgumentException) { }
                    catch (OverflowException) { }
                }
            }
            break;
        case 3:
            try
            {
                LocalDateTime reached = start.Plus(period);
                PeriodUnits smallest = System.Linq.Enumerable.Last(TrialUnits, unit => (units & unit) != 0);
                if (reached != end)
                {
                    changed[smallest] += start < end ? 1 : -1;
                    Duration left = TrialDistance(reached, end);
                    if (left + left >= TrialDistance(reached, start.Plus(changed.Build()))) return changed.Build();
                }
            }
            catch (ArgumentException) { }
            catch (OverflowException) { }
            break;
        case 4:
            if (end < start && start.Plus(period) != end)
            {
                changed[System.Linq.Enumerable.Last(TrialUnits, unit => (units & unit) != 0)] -= 1;
                return changed.Build();
            }
            break;
        case 5:
            if ((units & PeriodUnits.AllTimeUnits) == 0 && end.TimeOfDay < start.TimeOfDay)
            {
                return BetweenOrig(start.Date + LocalTime.Midnight, end.Date + LocalTime.Midnight, units);
            }
            break;
        case 6:
            if (units == PeriodUnits.Months && end.Day < start.Day)
            {
                return FromMonths((end.Year - start.Year) * start.Calendar.GetMonthsInYear(start.Year) + end.Month - start.Month);
            }
            break;
        case 7:
            for (int i = 1; i < TrialSizes.Length; i++)
            {
                PeriodUnits unit = TrialUnits[i + 3];
                PeriodUnits above = TrialUnits[i + 2];
                if ((units & unit) != 0 && (units & above) == 0 && ((int) units & ((int) above - 1)) != 0)
                {
                    changed[unit] %= TrialSizes[i - 1] / TrialSizes[i];
                }
            }
            return changed.Build();
    }
    return period;
}

private static readonly PeriodUnits[] TrialUnits =
{
    PeriodUnits.Years, PeriodUnits.Months, PeriodUnits.Weeks, PeriodUnits.Days, PeriodUnits.Hours, PeriodUnits.Minutes,
    PeriodUnits.Seconds, PeriodUnits.Milliseconds, PeriodUnits.Ticks, PeriodUnits.Nanoseconds
};

private static readonly long[] TrialSizes =
{
    NanosecondsPerDay, NanosecondsPerHour, NanosecondsPerMinute, NanosecondsPerSecond, NanosecondsPerMillisecond, NanosecondsPerTick, 1L
};

private static Duration TrialDistance(LocalDateTime from, LocalDateTime to)
{
    Duration duration = to.ToLocalInstant().TimeSinceLocalEpoch - from.ToLocalInstant().TimeSinceLocalEpoch;
    return duration < Duration.Zero ? -duration : duration;
}

private static readonly int TrialN = int.TryParse(System.Environment.GetEnvironmentVariable("TRIAL_N"), out var trialN) ? trialN : 0;

