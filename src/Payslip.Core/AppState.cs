using System.Text.Json.Serialization;

namespace Payslip.Core;

/// <summary>One saved day: a shift, or a paid day off. A day with no entry is a free day.</summary>
public class Entry
{
    public DateOnly Date { get; set; }
    public TimeOnly Start { get; set; } = new(7, 0);
    public TimeOnly End { get; set; } = new(16, 0);
    public int BreakMinutes { get; set; } = 30;
    public bool IsDayOff { get; set; }

    /// <summary>Made by repeating another day, so the clock may replace it with the real times.</summary>
    public bool Planned { get; set; }

    public Shift ToShift()
    {
        var start = Date.ToDateTime(Start);
        var end = Date.ToDateTime(End);
        return new Shift(start, end > start ? end : end.AddDays(1), BreakMinutes);
    }
}

/// <summary>The hourly pay before a raise.</summary>
public record OldRate(DateOnly Before, decimal Rate);

/// <summary>A rest that was really taken, from the clock or typed by hand.</summary>
public record Rest(DateTime From, DateTime To);

/// <summary>What a tap on the widget did. Only a saved shift may be shown as saved.</summary>
public enum Tapped { Started, Saved, TooShort, TooLong, Overlaps }

/// <summary>What one month's payslip says.</summary>
public class Slip
{
    /// <summary>Zero means the payslip shows the agreed rate.</summary>
    public decimal Rate { get; set; }
    public Dictionary<int, decimal> Hours { get; set; } = AppState.Percents.ToDictionary(p => p, _ => 0m);
    public decimal Gross { get; set; }
    public decimal Net { get; set; }
    public decimal IncomeTax { get; set; }
    public decimal NationalInsurance { get; set; }
    public decimal Health { get; set; }
    public decimal Pension { get; set; }
}

/// <summary>Everything the app remembers. Saved only on this phone.</summary>
public class AppState
{
    public static readonly int[] Percents = [100, 125, 150, 175, 200];
    public const decimal HighestRate = 1000;

    public bool English { get; set; }
    /// <summary>The welcome was finished, so it is not shown again.</summary>
    public bool Greeted { get; set; }
    /// <summary>Other people see the home screen, so the widget can leave the money out.</summary>
    public bool HideWidgetMoney { get; set; }
    /// <summary>The rate now. Earlier months may have an older one.</summary>
    public decimal AgreedRate { get; set; }
    public List<OldRate> OldRates { get; set; } = [];

    public decimal RateOn(DateTime day) =>
        OldRates.Where(r => DateOnly.FromDateTime(day) < r.Before).MinBy(r => r.Before)?.Rate ?? AgreedRate;

    /// <summary>A raise counts from this month on, so past payslips keep the pay they had. Typing the old pay again takes the raise back.</summary>
    public void ChangeRate(decimal rate, DateOnly today)
    {
        var month = new DateOnly(today.Year, today.Month, 1);
        if (AgreedRate > 0 && Entries.Any(e => e.Date < month) && OldRates.All(r => r.Before < month)) OldRates.Add(new(month, AgreedRate));
        AgreedRate = rate;
        OldRates.RemoveAll(r => r.Before == month && r.Rate == rate);
    }

    public decimal Pay(ShiftPay s) => s.Parts.Sum(p => p.Money(RateOn(s.Shift.Start)));

    public bool SixDayWeek { get; set; }
    public DayOfWeek RestDay { get; set; } = DayOfWeek.Saturday;
    public TimeOnly RestStart { get; set; } = new(16, 0);
    /// <summary>When the paid rest ends, in minutes from midnight before RestDay. Null means 36 hours after it starts.</summary>
    public int? RestEnd { get; set; }
    public int RestMinutes => RestEnd is { } end ? end - (int)RestStart.ToTimeSpan().TotalMinutes : LaborRules.RestHours * 60;
    public DayOfWeek? ShortDay { get; set; }
    public decimal CreditPoints { get; set; } = 2.25m;
    /// <summary>A paid break is not taken off the hours. Null until the person says so, and then it is taken off.</summary>
    public bool? PaidBreak { get; set; }
    /// <summary>The minutes taken off a shift of 6 hours or more when the break is not paid. Zero when it was not said.</summary>
    public int BreakLength { get; set; }
    public const int LongestBreak = 120;

    /// <summary>Saved shifts from which something else is taken off than the break that was said.</summary>
    public IEnumerable<Entry> OtherBreaks() => PaidBreak != false || BreakLength == 0 ? []
        : Entries.Where(e => !e.IsDayOff && e.BreakMinutes != BreakLength && e.ToShift() is var s && s.End - s.Start >= TimeSpan.FromHours(6));

    /// <summary>The shift with the break that is really taken off.</summary>
    public Shift ToPay(Entry e) => PaidBreak == true ? e.ToShift() with { BreakMinutes = 0 } : e.ToShift();

    /// <summary>Set while the shift clock, or the rest clock, is running.</summary>
    public DateTime? WorkingSince { get; set; }
    public DateTime? RestingSince { get; set; }

    public List<Rest> Rests { get; set; } = [];
    /// <summary>Required, so that another app's file is not taken for an empty backup.</summary>
    [JsonRequired]
    public List<Entry> Entries { get; set; } = [];
    public Dictionary<string, Slip> Slips { get; set; } = [];

    // The first version saved a single payslip in these three.
    public DateOnly Month { get; set; }
    public decimal PaidRate { get; set; }
    public Dictionary<int, decimal>? PaidHours { get; set; }

    /// <summary>The rests without the hours that were worked in them, so a rest ends when the next shift starts. Only those between the two times, if given.</summary>
    public IEnumerable<(Rest Saved, Rest Real)> RealRests(DateTime? since = null, DateTime? until = null)
    {
        var shifts = Entries.Where(e => !e.IsDayOff).Select(e => e.ToShift()).OrderBy(s => s.Start).ToList();
        var starts = shifts.ConvertAll(s => s.Start);
        foreach (var rest in Rests)
        {
            if (rest.To <= since || until <= rest.From) continue;
            // By halving, because a backup with thousands of rests and shifts would freeze the app at every start.
            int at = starts.BinarySearch(rest.From), next = at < 0 ? ~at : at + 1;
            var from = next > 0 && rest.From < shifts[next - 1].End ? shifts[next - 1].End : rest.From;
            var to = next < shifts.Count && shifts[next].Start < rest.To ? shifts[next].Start : rest.To;
            if (from < to) yield return (rest, new(from, to));
        }
    }

    public WorkTerms Terms => new(SixDayWeek, RestDay, RestStart, ShortDay, RestMinutes);

    public Slip SlipFor(DateOnly month)
    {
        string key = month.ToString("yyyy-MM");
        if (!Slips.TryGetValue(key, out var slip)) Slips[key] = slip = new Slip();
        return slip;
    }

    public void MoveOldPayslip()
    {
        if (PaidHours is null) return;
        Slips[Month.ToString("yyyy-MM")] = new Slip { Rate = PaidRate, Hours = PaidHours };
        PaidHours = null;
    }

    /// <summary>Prices one month. Its first and last week can reach into the months beside it, and decide its weekly overtime.</summary>
    public List<ShiftPay> Calculate(DateOnly month)
    {
        DateOnly first = new(month.Year, month.Month, 1), next = first.AddMonths(1);
        return Calculate(Entries.Where(e => first.AddDays(-7) < e.Date && e.Date < next.AddDays(7)).ToList())
            .Where(p => DateOnly.FromDateTime(p.Shift.Start) is var day && first <= day && day < next).ToList();
    }

    /// <summary>The break of the latest long shift, and none in a short one. A break too long for a 6-hour shift was one time only.</summary>
    public int UsualBreak(TimeSpan length) => PaidBreak == true || length < TimeSpan.FromHours(6) ? 0
        : PaidBreak == false && BreakLength > 0 ? BreakLength
        : Entries.Where(e => !e.IsDayOff && e.BreakMinutes < 6 * 60 && e.ToShift() is var s && s.End - s.Start >= TimeSpan.FromHours(6)).MaxBy(e => e.Date)?.BreakMinutes ?? 30;

    /// <summary>A shift this long is more likely a clock that was left running.</summary>
    public static readonly TimeSpan LongShift = TimeSpan.FromHours(14);

    /// <summary>The running clock's start at another hour: the one nearest to the old start, so 01:00 instead of 22:00 is the next day and not the one before.
    /// Null when that hour is still ahead, unless the one before it can be true too: earlier today, or up to 14 hours back. A rest can be any length.</summary>
    public static DateTime? MovedStart(DateTime start, TimeOnly time, DateTime now, bool rest = false)
    {
        var near = new[] { -1, 0, 1 }.Select(d => start.Date.AddDays(d) + time.ToTimeSpan()).OrderBy(t => (t - start).Duration()).ToList();
        if (near.Find(t => t <= now) is var past && past == default) return null;
        return past == near[0] || past.Date == now.Date || rest || now - past <= LongShift ? past : null;
    }

    /// <summary>Saves a shift from the clock, in whole minutes. It replaces a day off and the planned shifts it covers, and returns those.</summary>
    public (Entry Added, List<Entry> Planned) AddWorked(DateTime start, DateTime end)
    {
        var entry = new Entry { Date = DateOnly.FromDateTime(start), Start = TimeOnly.FromDateTime(start), End = TimeOnly.FromDateTime(end), BreakMinutes = UsualBreak(end - start) };
        Entries.RemoveAll(e => e.Date == entry.Date && e.IsDayOff);
        var planned = Entries.Where(e => e.Planned && e.ToShift() is var s && s.Start < end && start < s.End).ToList();
        Entries.RemoveAll(planned.Contains);
        Entries.Add(entry);
        return (entry, planned);
    }

    /// <summary>When overtime begins in a shift that started then, with the break it would be saved with.</summary>
    public DateTime OvertimeFrom(DateTime start)
    {
        start = start.AddTicks(-(start.Ticks % TimeSpan.TicksPerMinute));
        var date = DateOnly.FromDateTime(start);
        // Only what was worked before it, this week, can bring overtime closer.
        var before = Entries.Where(e => date.AddDays(-7) < e.Date && (e.IsDayOff ? e.Date < date : e.ToShift().End <= start)).ToList();
        // A night shift later on the same day makes the whole day shorter.
        var later = Entries.Where(e => !e.IsDayOff && e.Date == date && e.ToShift().Start > start).ToList();
        int pause = UsualBreak(TimeSpan.FromHours(6));
        int OvertimeIn(int minutes)
        {
            Entry shift = new() { Date = date, Start = TimeOnly.FromDateTime(start), End = TimeOnly.FromDateTime(start.AddMinutes(minutes)), BreakMinutes = minutes < 6 * 60 ? 0 : pause };
            return Calculate([.. before, shift, .. later.Where(e => e.ToShift().Start >= start.AddMinutes(minutes))]).Single(p => p.Shift.Start == start).Parts.Where(p => p.Overtime != Overtime.None).Sum(p => p.Minutes);
        }
        // The first length with a minute of overtime, by halving. The break starts at 6 hours, so the lengths before it are searched apart.
        int low = 1, high = 6 * 60;
        if (OvertimeIn(high) == 0) (low, high) = (high + 1, pause + 10 * 60);
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (OvertimeIn(middle) > 0) high = middle;
            else low = middle + 1;
        }
        // Many minutes at once: the shift just became a night shift. Someone who leaves a minute earlier has none.
        return start.AddMinutes(OvertimeIn(low) == 1 ? low - 1 : low);
    }

    /// <summary>Counts the shifts that were tapped on the widget and not saved by the app yet. Tells what the last tap did.</summary>
    public Tapped AddTaps(IEnumerable<DateTime> shiftTaps)
    {
        var did = Tapped.Started;
        foreach (var tap in shiftTaps) did = AddTap(tap);
        return did;
    }

    Tapped AddTap(DateTime tap)
    {
        var time = tap.AddTicks(-(tap.Ticks % TimeSpan.TicksPerMinute));
        if (WorkingSince is not { } start)
        {
            WorkingSince = time;
            return Tapped.Started;
        }
        WorkingSince = null;
        start = start.AddTicks(-(start.Ticks % TimeSpan.TicksPerMinute));
        if (time <= start) return Tapped.TooShort;
        if (time - start > TimeSpan.FromHours(24)) return Tapped.TooLong;
        var was = Entries.ToList();
        try
        {
            AddWorked(start, time);
            Validate();
            return Tapped.Saved;
        }
        catch (ArgumentException)
        {
            Entries = was;
            return Tapped.Overlaps;
        }
    }

    /// <summary>What this month's finished shifts are worth before tax, and their minutes.</summary>
    public (decimal Money, int Minutes) MonthSoFar(DateTime now)
    {
        var worked = Calculate(DateOnly.FromDateTime(now)).Where(p => p.Shift.End <= now).ToList();
        return (worked.Sum(Pay), worked.Sum(p => p.Parts.Sum(x => x.Minutes)));
    }

    /// <summary>Throws when the saved days cannot all be true.</summary>
    public void Validate() => OvertimeCalculator.Validate(Entries.Where(e => !e.IsDayOff).Select(e => e.ToShift()));

    /// <summary>Throws on dates, amounts and lists so far off that the pages cannot calculate with them. Only a file that was changed by hand has them.</summary>
    public void CheckLimits()
    {
        // A shift and a rest for every day of 50 years. The pages would take minutes to go over more.
        if (Entries.Count > 20_000 || Rests.Count > 20_000 || OldRates.Count > 1_000 || Slips.Count > 1_000) throw new ArgumentException("There are too many of something.");
        DateTime?[] times = [WorkingSince, RestingSince, .. Entries.Select(e => e.Date.ToDateTime(default)), .. OldRates.Select(r => r.Before.ToDateTime(default)), .. Rests.SelectMany(r => new[] { r.From, r.To })];
        decimal[] amounts = [AgreedRate, CreditPoints, .. OldRates.Select(r => r.Rate), .. Slips.Values.SelectMany(s => (decimal[])[s.Rate, s.Gross, s.Net, s.IncomeTax, s.NationalInsurance, s.Health, s.Pension, .. s.Hours.Values])];
        if (times.Any(t => t?.Year is < 2 or > 9000) || amounts.Any(a => Math.Abs(a) > 1_000_000_000) || BreakLength is < 0 or > LongestBreak || !Enum.IsDefined(RestDay) || ShortDay is { } day && !Enum.IsDefined(day))
            throw new ArgumentException("A date or an amount is impossible.");
    }

    public List<ShiftPay> Calculate(List<Entry> entries)
    {
        // In a 5-day week one day is an hour shorter. Until we know which, the first day off of the week counts as that one, so it never adds overtime.
        int first = SixDayWeek || ShortDay is not null ? int.MaxValue : LaborRules.ShortDay;
        var off = entries.Where(e => e.IsDayOff).OrderBy(e => e.Date).GroupBy(e => OvertimeCalculator.WeekStart(e.Date))
            .SelectMany(w => w.Select((e, i) => new PaidAbsence(e.Date, Math.Min(i == 0 ? first : int.MaxValue, LaborRules.DailyLimit(e.Date, false, Terms)))));
        return OvertimeCalculator.Calculate(entries.Where(e => !e.IsDayOff).Select(ToPay), Terms, off);
    }
}
