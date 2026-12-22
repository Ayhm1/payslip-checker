namespace Payslip.Core;

public static class OvertimeCalculator
{
    /// <summary>
    /// Walks every worked minute in order and decides its percent.
    /// A shift belongs to the day and week in which it starts.
    /// </summary>
    public static List<ShiftPay> Calculate(IEnumerable<Shift> shifts, WorkTerms terms, IEnumerable<PaidAbsence>? absences = null)
    {
        var ordered = shifts.OrderBy(s => s.Start).ToList();
        Validate(ordered);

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
                    var minutes = new SortedDictionary<int, int>();
                    foreach (var t in WorkedMinutes(shift))
                    {
                        int percent = 100;
                        // Daily first, then weekly: a minute that is daily overtime never fills the weekly base.
                        if (workedToday >= limit || regularThisWeek + daysOffSoFar >= LaborRules.WeeklyBase)
                        {
                            percent += overtimeToday < LaborRules.FirstOvertimeBlock ? 25 : 50;
                            overtimeToday++;
                        }
                        else regularThisWeek++;

                        if (LaborRules.IsRestTime(t, terms)) percent += 50;
                        workedToday++;
                        minutes[percent] = minutes.GetValueOrDefault(percent) + 1;
                    }
                    results.Add(new ShiftPay(shift, LaborRules.IsNightShift(shift), minutes));
                }
            }
        }
        return results;
    }

    static DateOnly WeekStart(DateOnly date) => date.AddDays(-(int)date.DayOfWeek);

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
    static void Validate(List<Shift> ordered)
    {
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
    }
}
