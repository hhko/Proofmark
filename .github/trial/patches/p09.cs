//@file src/NodaTime/Calendars/RegularYearMonthDayCalculator.cs
//@find internal override YearMonthDay AddMonths(YearMonthDay yearMonthDay, int months)
//@orig private YearMonthDay AddMonthsOrig(YearMonthDay yearMonthDay, int months)
internal override YearMonthDay AddMonths(YearMonthDay yearMonthDay, int months)
{
    YearMonthDay result = AddMonthsOrig(yearMonthDay, months);
    int year = yearMonthDay.Year;
    int month = yearMonthDay.Month;
    int day = yearMonthDay.Day;
    switch (TrialN)
    {
        case 1:
            if (months > 0 && result.Month == monthsInYear) return TrialDate(result.Year + 1, result.Month, day);
            break;
        case 2:
            if (months > 0 && result.Year > year) return TrialDate(year, result.Month, day);
            break;
        case 3:
            if (months > 0 && result.Year > year + 1) return TrialDate(year + 1, result.Month, day);
            break;
        case 4:
            if (this is GJYearMonthDayCalculator && result.Year != year && result.Month == 2 && day >= 29 && IsLeapYear(result.Year) && !IsLeapYear(year))
                return TrialDate(result.Year, 2, GetDaysInMonth(year, 2));
            break;
        case 5:
            if (day == GetDaysInMonth(year, month) && GetDaysInMonth(result.Year, result.Month) > day)
                return TrialDate(result.Year, result.Month, GetDaysInMonth(result.Year, result.Month));
            break;
        case 6:
            if (months < 0 && result.Year < year) return TrialDate(year, result.Month, day);
            break;
        case 7:
            if (months < 0 && months % monthsInYear == 0) return TrialDate(result.Year - 1, result.Month, day);
            break;
        case 8:
            int days = GetDaysInMonth(result.Year, result.Month);
            if (months < 0 && day > days)
                return result.Month == monthsInYear ? TrialDate(result.Year + 1, 1, day - days) : TrialDate(result.Year, result.Month + 1, day - days);
            break;
        case 9:
            if (monthsInYear != 12)
            {
                int total = month - 1 + months;
                int rest = ((total % 12) + 12) % 12;
                return TrialDate(year + (total - rest) / 12, rest + 1, day);
            }
            break;
        case 10:
            if (this is GJYearMonthDayCalculator && result.Month == 2 && day >= 29 && IsLeapYear(result.Year)) return TrialDate(result.Year, 2, 28);
            break;
    }
    return result;
}

private YearMonthDay TrialDate(int year, int month, int day)
{
    if (year < MinYear || year > MaxYear)
    {
        throw new OverflowException("Date computation would overflow calendar bounds.");
    }
    return new YearMonthDay(year, month, Math.Min(day, GetDaysInMonth(year, month)));
}

private static readonly int TrialN = int.TryParse(System.Environment.GetEnvironmentVariable("TRIAL_N"), out var trialN) ? trialN : 0;

