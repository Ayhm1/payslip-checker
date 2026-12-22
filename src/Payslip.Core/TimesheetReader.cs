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
            var found = TimePattern().Matches(line);
            // Spaces keep every position, so the date can be compared with the times.
            string rest = TimePattern().Replace(line, m => new string(' ', m.Length));
            if (found.Count < 2 || FindDate(rest, month) is not var (date, at)) continue;
            var times = found.Select(m => Number(m, "h") * 60 + Number(m, "m")).ToList();
            // The date stands next to the start time, so a date at the end means the line is written backwards.
            if (at > found[0].Index) times.Reverse();
            times.AddRange(DecimalPattern().Matches(rest).Where(m => m.Index != at)
                .Select(m => (int)Math.Round(decimal.Parse(m.Value, CultureInfo.InvariantCulture) * 60)));
            var (start, end, pause) = Pick(times);
            if (start == end) continue;
            var from = date.ToDateTime(TimeOnly.MinValue).AddMinutes(start);
            shifts.Add(new Shift(from, from.AddMinutes(Length(start, end)), pause));
        }
        return shifts.DistinctBy(s => s.Start).OrderBy(s => s.Start).ToList();
    }

    /// <summary>
    /// The total on the line gives the break. Start + total = end also holds with start and total swapped,
    /// so the start is the first time on the line, unless only the other order fits.
    /// </summary>
    static (int Start, int End, int Break) Pick(List<int> times)
    {
        foreach (var (a, b) in new[] { (0, 1), (1, 0) })
            foreach (int total in times.Skip(2).Where(t => t is >= 2 * 60 and <= 16 * 60).OrderDescending())
                if (Length(times[a], times[b]) - total is >= 0 and <= LongestBreak and var pause) return (times[a], times[b], pause);
        return (times[0], times[1], 0);
    }

    static int Length(int start, int end) => (end - start + Day) % Day;

    static (DateOnly Date, int At)? FindDate(string line, DateOnly month)
    {
        var m = SlashPattern().Match(line);
        var number = DayPattern().Match(line);
        if (!m.Success && !number.Success) m = DotPattern().Match(line);
        int day, at = m.Index, monthNumber = month.Month, year = month.Year;
        if (m.Success)
        {
            day = Number(m, "d");
            monthNumber = Number(m, "m");
            if (m.Groups["y"].Success) year = Number(m, "y") % 100 + 2000;
        }
        else if (number.Success) (day, at) = (Number(number, "d"), 0);
        else return null;
        return monthNumber is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, monthNumber) ? (new DateOnly(year, monthNumber, day), at) : null;
    }

    static int Number(Match m, string group) => int.Parse(m.Groups[group].Value, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"(?<![\d:])(?<h>[01]?\d|2[0-3]):(?<m>[0-5]\d)(?!\d)")]
    private static partial Regex TimePattern();

    [GeneratedRegex(@"(?<!\d)(?<d>\d{1,2})[/-](?<m>0?[1-9]|1[0-2])(?:[/-](?<y>20\d\d|\d\d))?(?!\d)")]
    private static partial Regex SlashPattern();

    // 8.5 is a number of hours, so a date with dots needs a two-digit month or a year.
    [GeneratedRegex(@"(?<!\d)(?<d>\d{1,2})\.(?:(?<m>0[1-9]|1[0-2])|(?<m>[1-9])(?=\.))(?:\.(?<y>20\d\d|\d\d))?(?!\d)")]
    private static partial Regex DotPattern();

    [GeneratedRegex(@"(?<![\d./-])\d{1,2}\.\d{1,2}(?![\d./-])")]
    private static partial Regex DecimalPattern();

    [GeneratedRegex(@"^\D{0,12}(?<d>\d{1,2})(?![\d.,])")]
    private static partial Regex DayPattern();
}
