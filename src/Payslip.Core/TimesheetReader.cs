using System.Globalization;
using System.Text.RegularExpressions;

namespace Payslip.Core;

/// <summary>Finds shifts in the text of an hours sheet: one line with a date, a start time and an end time.</summary>
public static partial class TimesheetReader
{
    const int Day = 24 * 60, LongestBreak = 90, Shortest = 2 * 60, Longest = 16 * 60;

    /// <param name="month">Used when the sheet leaves out the year, or prints only the day number.</param>
    /// <param name="unread">Gets the days whose row holds hours that did not make a shift.</param>
    public static List<Shift> Read(IEnumerable<string> lines, DateOnly month, List<DateOnly>? unread = null)
    {
        var shifts = new List<Shift>();
        var all = lines.ToList();
        // On a sheet with full dates, a small number in front is a row or a shift code, not a day.
        bool fullDates = all.Any(l => SlashPattern().IsMatch(l) && TimePattern().Count(l) >= 2);
        // Where hours of the day are written 08:18, a 8:18 is a total.
        bool zeros = all.Any(l => FindDate(l, month, fullDates) is not null && TimePattern().Matches(l).Any(m => m.Value[0] == '0' && m.Value[1] is not (':' or '0')));
        // A year that is cut off at the edge of a picture is the same as on the other rows.
        month = all.Where(l => TimePattern().Count(l) >= 2).Select(l => SlashPattern().Match(l)).Where(m => m.Groups["y"].Success).Select(m => DateOf(m, month)).FirstOrDefault(d => d is not null) ?? month;
        foreach (string line in all)
        {
            if (AbsentPattern().IsMatch(line)) continue;
            var found = TimePattern().Matches(line);
            // Spaces keep every position, so the date can be compared with the times.
            string rest = TimePattern().Replace(line, m => new string(' ', m.Length));
            if (FindDate(rest, month, fullDates) is not var (date, at)) continue;
            if (WithoutColons(line) is var (first, last))
            {
                Add(first, last, 0);
                continue;
            }
            if (found.Count < 2)
            {
                if (found.Count == 1 && !HolidayPattern().IsMatch(line)) unread?.Add(date);
                continue;
            }
            var times = found.Select(m => (Number(m, "h") * 60 + Number(m, "m")) % Day).ToList();
            // The date stands next to the start time, so a date at the end means the line is written backwards.
            if (at > found[0].Index) times.Reverse();
            times.AddRange(DecimalPattern().Matches(rest).Where(m => m.Index != at)
                .Select(m => (int)Math.Round(decimal.Parse(m.Value, CultureInfo.InvariantCulture) * 60)));
            if (times.Count < 3 && HolidayPattern().IsMatch(line)) continue;
            // In and out twice, with hours between them that are too long for a break.
            if (found.Count >= 4 && Length(times[1], times[2]) > LongestBreak && times.Skip(4).Any(t => t >= Shortest && t == Length(times[0], times[1]) + Length(times[2], times[3])))
            {
                Add(times[0], times[1], 0);
                Add(times[2], times[3], 0);
                continue;
            }
            bool totalOnly = zeros && times.Count == 2 && found.Any(m => m.Value[1] == ':');
            if (totalOnly || Pick(times, found.Count) is not var (start, end, pause))
            {
                if (times.Any(t => t > 0)) unread?.Add(date);
                continue;
            }
            // 0:00 is an empty total. A shift that starts at midnight says 00:00.
            if (start == 0 && !line.Contains("00:")) continue;
            Add(start, end, pause);

            void Add(int start, int end, int pause)
            {
                var from = date.ToDateTime(TimeOnly.MinValue).AddMinutes(start);
                shifts.Add(new Shift(from, from.AddMinutes(Length(start, end)), pause));
            }
        }
        unread?.RemoveAll(d => shifts.TrueForAll(s => (s.Start.Year, s.Start.Month) != (d.Year, d.Month)) || shifts.Exists(s => DateOnly.FromDateTime(s.Start) == d));
        return shifts.DistinctBy(s => s.Start).OrderBy(s => s.Start).ToList();
    }

    /// <summary>
    /// The total on the line gives the break. Start + total = end also holds with start and total swapped,
    /// so the start is the first time on the line, unless only the other order fits.
    /// </summary>
    static (int Start, int End, int Break)? Pick(List<int> times, int clocks)
    {
        // One punch and then the same total twice: the other punch was not read.
        if (times.Count > 2 && times[0] != 0 && times[1] == times[2]) return null;
        int length = Length(times[0], times[1]);
        // In, out, in, out: the time between is the break.
        int between = clocks < 4 ? Day : Length(times[1], times[2]), worked = clocks < 4 ? 0 : length + Length(times[2], times[3]);
        bool twice = between is > 0 and <= LongestBreak && length > 0 && worked > length && worked + between <= Longest;
        if (twice && times.Skip(4).Any(t => Math.Abs(t - worked) <= 1)) return (times[0], times[3], between);
        // A break and then the paid total, next to each other: 9:30 0:30 9:00.
        for (int i = 2; i + 1 < times.Count; i++)
            if (times[i] is > 0 and <= LongestBreak && times[i + 1] >= Shortest && Math.Abs(times[i] + times[i + 1] - length) <= 1) return (times[0], times[1], times[i]);
        // Planned times stand beside the real ones on some sheets. The real ones fit the total better.
        bool planned = clocks >= 4 && Near(times[0], times[2]) && Near(times[1], times[3]);
        var totals = times.Skip(planned ? 4 : 2).Where(t => t is >= Shortest and <= Longest).ToList();
        var pairs = new List<(int Start, int End)> { (times[0], times[1]) };
        if (planned) pairs.Add((times[2], times[3]));
        var fits = pairs.SelectMany(p => totals.Select(t => (p.Start, p.End, Break: Length(p.Start, p.End) - t))).Where(Fits).ToList();
        if (fits.Count > 0) return fits.MinBy(f => f.Break);
        if (twice && clocks == 4) return (times[0], times[3], between);
        foreach (int total in totals.OrderDescending())
            if ((Start: times[1], End: times[0], Break: Length(times[1], times[0]) - total) is var turned && Fits(turned)) return turned;
        // A line with one punch and the hours of a normal day is not a shift.
        return length is >= Shortest and <= Longest ? (times[0], times[1], 0) : null;
    }

    /// <summary>In a picture 16:20 can be read as 1620. Trusted only when the total on the line is exactly the time between.</summary>
    static (int Start, int End)? WithoutColons(string line)
    {
        var times = LoosePattern().Matches(SlashPattern().Replace(line, " ")).Select(m => (At: Number(m, "h") * 60 + Number(m, "m"), Lost: !m.Value.Contains(':'))).ToList();
        for (int i = 0; i + 2 < times.Count; i++)
        {
            int length = Length(times[i].At, times[i + 1].At);
            var totals = times.Skip(i + 2).Where(t => t.At == length).ToList();
            if (length is >= Shortest and <= Longest && totals.Count > 0 && (times[i].Lost || times[i + 1].Lost || totals.TrueForAll(t => t.Lost))) return (times[i].At, times[i + 1].At);
        }
        return null;
    }

    static bool Fits((int Start, int End, int Break) p) => p.Break is >= 0 and <= LongestBreak && p.Break * 4 <= Length(p.Start, p.End);

    static bool Near(int a, int b) => Math.Min(Length(a, b), Length(b, a)) <= LongestBreak;

    static int Length(int start, int end) => (end - start + Day) % Day;

    static (DateOnly Date, int At)? FindDate(string line, DateOnly month, bool fullDates)
    {
        var slash = SlashPattern().Match(line);
        var dots = DotPattern().Match(line);
        var number = DayPattern().Match(line);
        var m = slash.Success ? slash : dots.Groups["y"].Success || !number.Success ? dots : number;
        if (m == number && fullDates || DateOf(m, month) is not { } date) return null;
        // A night shift can carry the date of each end. The earlier one is the start.
        if (m != number && m.NextMatch() is var second && DateOf(second, month) is { } earlier && earlier.AddDays(1) == date) return (earlier, second.Index);
        return (date, m == number ? 0 : m.Index);
    }

    static DateOnly? DateOf(Match m, DateOnly month)
    {
        if (!m.Success) return null;
        int day = Number(m, "d"), monthNumber = m.Groups["m"].Success ? Number(m, "m") : month.Month;
        int year = m.Groups["y"].Success ? Number(m, "y") % 100 + 2000 : month.Year;
        return monthNumber is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, monthNumber) ? new DateOnly(year, monthNumber, day) : null;
    }

    static int Number(Match m, string group) => int.Parse(m.Groups[group].Value, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"(?<![\d:])(?:(?<h>[01]?\d|2[0-3]):(?<m>[0-5]\d)|(?<h>24):(?<m>00))(?!\d)")]
    private static partial Regex TimePattern();

    [GeneratedRegex(@"(?<![\d:.,])(?:0(?=\d{4}(?!\d)))?(?<h>[01]?\d|2[0-3]):?(?<m>[0-5]\d)(?![\d:.,%])")]
    private static partial Regex LoosePattern();

    [GeneratedRegex(@"(?<!\d)(?<d>\d{1,2})[/-](?<m>0?[1-9]|1[0-2])(?:[/-](?<y>20\d\d|\d\d))?(?!\d)")]
    private static partial Regex SlashPattern();

    // 8.5 is a number of hours, so a date with dots needs a two-digit month or a year.
    [GeneratedRegex(@"(?<!\d)(?<d>\d{1,2})\.(?:(?<m>0[1-9]|1[0-2])|(?<m>[1-9])(?=\.))(?:\.(?<y>20\d\d|\d\d))?(?!\d)")]
    private static partial Regex DotPattern();

    [GeneratedRegex(@"(?<![\d./-])\d{1,2}\.\d{1,2}(?![\d./-])")]
    private static partial Regex DecimalPattern();

    // Days off and missing punches. Their line shows the hours of a normal day, which look like a start and an end.
    [GeneratedRegex("חופש|מחלה|היעדר|העדר|מילואים|חסר|שפוח|הלחמ|רדעיה|רדעה|םיאולימ|רסח")]
    private static partial Regex AbsentPattern();

    [GeneratedRegex("(?<![א-ת]|ערב )(?:חג|גח)(?![א-ת])")]
    private static partial Regex HolidayPattern();

    [GeneratedRegex(@"^\D{0,12}(?<d>\d{1,2})(?![\d.,%])")]
    private static partial Regex DayPattern();
}
