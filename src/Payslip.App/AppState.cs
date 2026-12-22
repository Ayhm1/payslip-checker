using System.Text.Json.Serialization;
using Payslip.Core;

namespace Payslip.App;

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
    /// <summary>The rate now. Earlier months may have an older one.</summary>
    public decimal AgreedRate { get; set; }
    public List<OldRate> OldRates { get; set; } = [];

    public decimal RateOn(DateTime day) =>
        OldRates.Where(r => DateOnly.FromDateTime(day) < r.Before).MinBy(r => r.Before)?.Rate ?? AgreedRate;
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
