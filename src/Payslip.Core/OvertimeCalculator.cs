namespace Payslip.Core;

public static class OvertimeCalculator
{
    /// <summary>
    /// Walks every worked minute in order and decides its percent.
    /// A shift belongs to the day and week in which it starts.
    /// </summary>
    public static List<ShiftPay> Calculate(IEnumerable<Shift> shifts, WorkTerms terms, IEnumerable<PaidAbsence>? absences = null)
    {
        var ordered = Validate(shifts);

        var results = new List<ShiftPay>();
        foreach (var week in ordered.GroupBy(s => WeekStart(DateOnly.FromDateTime(s.Start))))
        {
            var daysOff = (absences ?? []).Where(a => WeekStart(a.Date) == week.Key).ToList();
            int regularThisWeek = 0;

            foreach (var day in week.GroupBy(s => DateOnly.FromDateTime(s.Start)))
            {
                int daysOffSoFar = daysOff.Where(a => a.Date <= day.Key).Sum(a => a.Minutes);
                int limit = LaborRules.DailyLimit(day.Key, day.Any(LaborRules.IsNightShift), terms);
                int workedToday = 0, overtimeToday = 0;

                foreach (var shift in day)
                {
                    var minutes = new Dictionary<PayPart, int>();
                    foreach (var t in WorkedMinutes(shift))
                    {
                        int percent = 100;
                        var overtime = regularThisWeek + daysOffSoFar >= LaborRules.WeeklyBase ? Overtime.Weekly
                            : workedToday >= limit ? Overtime.Daily
                            : Overtime.None;
                        // Only regular minutes fill the weekly base, so daily overtime is never counted twice.
                        if (overtime != Overtime.None)
                        {
                            percent += overtimeToday < LaborRules.FirstOvertimeBlock ? 25 : 50;
                            overtimeToday++;
                        }
                        else regularThisWeek++;

                        bool isRest = LaborRules.IsRestTime(t, terms);
                        if (isRest) percent += 50;
                        workedToday++;
                        var part = new PayPart(percent, overtime, isRest, 0);
                        minutes[part] = minutes.GetValueOrDefault(part) + 1;
                    }
                    var parts = minutes.Select(m => m.Key with { Minutes = m.Value }).ToList();
                    results.Add(new ShiftPay(shift, LaborRules.IsNightShift(shift), limit, parts));
                }
            }
        }
        return results;
    }

    public static DateOnly WeekStart(DateOnly date) => date.AddDays(-(int)date.DayOfWeek);

    // shortcut: the break is assumed to be mid-shift, ask for its start time if it can fall on the edge of rest time.
    static IEnumerable<DateTime> WorkedMinutes(Shift shift)
    {
        int length = (int)(shift.End - shift.Start).TotalMinutes;
        int breakStart = (length - shift.BreakMinutes) / 2;
        for (int m = 0; m < length; m++)
            if (m < breakStart || m >= breakStart + shift.BreakMinutes)
                yield return shift.Start.AddMinutes(m);
    }

    // shortcut: wall-clock times, so a shift on a clock-change night is off by one hour.
    /// <summary>Puts the shifts in order. Throws when one is impossible or overlaps another.</summary>
    public static List<Shift> Validate(IEnumerable<Shift> shifts)
    {
        var ordered = shifts.OrderBy(s => s.Start).ToList();
        for (int i = 0; i < ordered.Count; i++)
        {
            var s = ordered[i];
            var length = s.End - s.Start;
            if (length <= TimeSpan.Zero || length > TimeSpan.FromHours(24))
                throw new ArgumentException($"Shift {s.Start:yyyy-MM-dd HH:mm} must last between 1 minute and 24 hours.");
            if (s.BreakMinutes < 0 || s.BreakMinutes >= length.TotalMinutes)
                throw new ArgumentException($"Shift {s.Start:yyyy-MM-dd HH:mm} has an impossible break.");
            if (i > 0 && s.Start < ordered[i - 1].End)
                throw new ArgumentException($"Shift {s.Start:yyyy-MM-dd HH:mm} overlaps the one before it.");
        }
        return ordered;
    }
}
