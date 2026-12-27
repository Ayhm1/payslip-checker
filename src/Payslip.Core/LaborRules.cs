namespace Payslip.Core;

/// <summary>The legal numbers and definitions. Sources: docs/rules.md.</summary>
public static class LaborRules
{
    public const int WeeklyBase = 42 * 60;
    public const int NightDay = 7 * 60;
    public const int DayBeforeRest = 7 * 60;
    public const int ShortDay = 7 * 60 + 36;
    public const int FirstOvertimeBlock = 2 * 60;
    public const int RestHours = 36;
    /// <summary>For adults, by the hour, since April 2026.</summary>
    public const decimal MinimumWage = 35.40m;

    /// <summary>Net minutes in a day before daily overtime starts.</summary>
    public static int DailyLimit(DateOnly date, bool isNight, WorkTerms terms)
    {
        int limit = terms.SixDayWeek ? 8 * 60 : 8 * 60 + 36;
        if (!terms.SixDayWeek && date.DayOfWeek == terms.ShortDay) limit = ShortDay;
        if (date.AddDays(1).DayOfWeek == terms.RestDay) limit = Math.Min(limit, DayBeforeRest);
        if (isNight) limit = Math.Min(limit, NightDay);
        return limit;
    }

    /// <summary>A night shift has at least two hours between 22:00 and 06:00.</summary>
    public static bool IsNightShift(Shift shift)
    {
        int nightMinutes = 0;
        for (var t = shift.Start; t < shift.End; t = t.AddMinutes(1))
            if (t.Hour >= 22 || t.Hour < 6) nightMinutes++;
        return nightMinutes >= 2 * 60;
    }

    // shortcut: rest starts at the same hour every week, use real Shabbat entry times when Friday-evening pay matters.
    public static bool IsRestTime(DateTime t, WorkTerms terms)
    {
        int daysSinceEve = ((int)t.DayOfWeek - (int)terms.RestDay + 1 + 7) % 7;
        var restStart = t.Date.AddDays(-daysSinceEve) + terms.RestStart.ToTimeSpan();
        return t >= restStart && t < restStart.AddMinutes(terms.RestMinutes);
    }
}
