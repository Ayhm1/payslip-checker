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

    public decimal Pay(ShiftPay s) => s.Parts.Sum(p => p.Money(RateOn(s.Shift.Start)));

    public bool SixDayWeek { get; set; }
    public DayOfWeek RestDay { get; set; } = DayOfWeek.Saturday;
    public TimeOnly RestStart { get; set; } = new(16, 0);
    /// <summary>When the paid rest ends, in minutes from midnight before RestDay. Null means 36 hours after it starts.</summary>
    public int? RestEnd { get; set; }
    public int RestMinutes => RestEnd is { } end ? end - (int)RestStart.ToTimeSpan().TotalMinutes : LaborRules.RestHours * 60;
    public DayOfWeek? ShortDay { get; set; }
    public decimal CreditPoints { get; set; } = 2.25m;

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

    /// <summary>The rests without the hours that were worked in them, so a rest ends when the next shift starts.</summary>
    public IEnumerable<(Rest Saved, Rest Real)> RealRests()
    {
        var shifts = Entries.Where(e => !e.IsDayOff).Select(e => e.ToShift()).OrderBy(s => s.Start).ToList();
        foreach (var rest in Rests)
        {
            var from = shifts.Where(s => s.Start <= rest.From && rest.From < s.End).Select(s => s.End).FirstOrDefault(rest.From);
            var to = shifts.Where(s => from < s.Start && s.Start < rest.To || s.Start == from).Select(s => s.Start).FirstOrDefault(rest.To);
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

    /// <summary>The break of the latest long shift, and none in a short one.</summary>
    public int UsualBreak(TimeSpan length) => length < TimeSpan.FromHours(6) ? 0
        : Entries.Where(e => !e.IsDayOff && e.ToShift() is var s && s.End - s.Start >= TimeSpan.FromHours(6)).MaxBy(e => e.Date)?.BreakMinutes ?? 30;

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

    /// <summary>When overtime begins in a shift that started then, with the usual break. Null when it cannot be told.</summary>
    public DateTime? OvertimeFrom(DateTime start)
    {
        start = start.AddTicks(-(start.Ticks % TimeSpan.TicksPerMinute));
        var date = DateOnly.FromDateTime(start);
        // Only what was worked before it, this week, can bring overtime closer.
        var before = Entries.Where(e => date.AddDays(-7) < e.Date && (e.IsDayOff ? e.Date < date : e.ToShift().End <= start)).ToList();
        int pause = UsualBreak(TimeSpan.FromHours(6));
        bool HasOvertime(int minutes)
        {
            var end = start.AddMinutes(minutes);
            Entry shift = new() { Date = date, Start = TimeOnly.FromDateTime(start), End = TimeOnly.FromDateTime(end), BreakMinutes = pause };
            return Calculate([.. before, shift])[^1].Parts.Any(p => p.Overtime != Overtime.None);
        }
        // The first length with a minute of overtime, by halving.
        int low = pause + 1, high = pause + 10 * 60;
        if (high >= 24 * 60) return null;
        if (HasOvertime(low)) return start;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (HasOvertime(middle)) high = middle;
            else low = middle + 1;
        }
        return start.AddMinutes(low - 1);
    }

    /// <summary>Counts the shifts that were tapped on the widget and not saved by the app yet.</summary>
    public void AddTaps(IEnumerable<DateTime> shiftTaps)
    {
        foreach (var tap in shiftTaps)
        {
            var time = tap.AddTicks(-(tap.Ticks % TimeSpan.TicksPerMinute));
            if (WorkingSince is not { } start)
            {
                WorkingSince = time;
                continue;
            }
            WorkingSince = null;
            start = start.AddTicks(-(start.Ticks % TimeSpan.TicksPerMinute));
            if (time <= start || time - start > TimeSpan.FromHours(24)) continue;
            var was = Entries.ToList();
            try
            {
                AddWorked(start, time);
                Validate();
            }
            catch (ArgumentException)
            {
                Entries = was;
            }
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

    public List<ShiftPay> Calculate(List<Entry> entries)
    {
        // In a 5-day week one day is an hour shorter. Until we know which, the day off counts as that one, so it never adds overtime.
        int longest = SixDayWeek || ShortDay is not null ? int.MaxValue : LaborRules.ShortDay;
        var off = entries.Where(e => e.IsDayOff)
            .Select(e => new PaidAbsence(e.Date, Math.Min(longest, LaborRules.DailyLimit(e.Date, false, Terms))));
        return OvertimeCalculator.Calculate(entries.Where(e => !e.IsDayOff).Select(e => e.ToShift()), Terms, off);
    }
}
