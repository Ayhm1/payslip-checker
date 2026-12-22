using System.Globalization;
using System.Text.RegularExpressions;

namespace Payslip.Core;

/// <summary>Finds shifts in the text of an hours sheet: one line with a date, a start time and an end time.</summary>
public static partial class TimesheetReader
{
    const int Day = 24 * 60, LongestBreak = 90;

    /// <param name="month">Used when the sheet leaves out the year, or prints only the day number.</param>
    public static List<Shift> Read(IEnumerable<string> lines, DateOnly month)
    {
        var shifts = new List<Shift>();
        foreach (string line in lines)
        {
            var times = TimePattern().Matches(line).Select(m => Number(m, "h") * 60 + Number(m, "m")).ToList();
            if (times.Count < 2 || FindDate(TimePattern().Replace(line, " "), month) is not { } date) continue;
            var (start, end, pause) = Pick(times);
            if (start == end) continue;
            var from = date.ToDateTime(TimeOnly.MinValue).AddMinutes(start);
            shifts.Add(new Shift(from, from.AddMinutes(Length(start, end)), pause));
        }
        return shifts.DistinctBy(s => s.Start).OrderBy(s => s.Start).ToList();
    }

    /// <summary>Text order in a right-to-left table is unreliable, so a total on the line decides which time is the start.</summary>
    static (int Start, int End, int Break) Pick(List<int> times)
    {
        foreach (int total in Enumerable.Range(0, times.Count).Where(i => times[i] is >= 2 * 60 and <= 16 * 60).OrderByDescending(i => times[i]))
            for (int a = 0; a < times.Count; a++)
                for (int b = 0; b < times.Count; b++)
                {
                    if (a == b || b == total || a == total) continue;
                    int pause = Length(times[a], times[b]) - times[total];
                    if (pause is >= 0 and <= LongestBreak) return (times[a], times[b], pause);
                }
        return Length(times[0], times[1]) <= Day / 2 ? (times[0], times[1], 0) : (times[1], times[0], 0);
    }

    static int Length(int start, int end) => (end - start + Day) % Day;

    static DateOnly? FindDate(string line, DateOnly month)
    {
        var m = DatePattern().Match(line);
        int day, monthNumber = month.Month, year = month.Year;
        if (m.Success)
        {
            day = Number(m, "d");
            monthNumber = Number(m, "m");
            if (m.Groups["y"].Success) year = Number(m, "y") % 100 + 2000;
        }
        else if (DayPattern().Match(line) is { Success: true } d) day = Number(d, "d");
        else return null;
        return monthNumber is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, monthNumber) ? new DateOnly(year, monthNumber, day) : null;
    }

    static int Number(Match m, string group) => int.Parse(m.Groups[group].Value, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"(?<![\d:])(?<h>[01]?\d|2[0-3]):(?<m>[0-5]\d)(?!\d)")]
    private static partial Regex TimePattern();

    [GeneratedRegex(@"(?<!\d)(?<d>\d{1,2})[/.-](?<m>\d{1,2})(?:[/.-](?<y>20\d\d|\d\d))?(?!\d)")]
    private static partial Regex DatePattern();

    [GeneratedRegex(@"^\D{0,12}(?<d>\d{1,2})(?![\d.,])")]
    private static partial Regex DayPattern();
}
