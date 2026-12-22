using Payslip.Core;

namespace Payslip.App;

/// <summary>One row the user typed: a shift, or a paid day off.</summary>
public class Entry
{
    public DateOnly Date { get; set; }
    public TimeOnly Start { get; set; } = new(7, 0);
    public TimeOnly End { get; set; } = new(16, 0);
    public int BreakMinutes { get; set; } = 30;
    public bool IsDayOff { get; set; }

    public Shift ToShift()
    {
        var start = Date.ToDateTime(Start);
        var end = Date.ToDateTime(End);
        return new Shift(start, end > start ? end : end.AddDays(1), BreakMinutes);
    }
}

/// <summary>Everything the app remembers. Saved only in this browser.</summary>
public class AppState
{
    public static readonly int[] Percents = [100, 125, 150, 175, 200];

    public bool English { get; set; }
    public decimal AgreedRate { get; set; }
    public bool SixDayWeek { get; set; }
    public DayOfWeek RestDay { get; set; } = DayOfWeek.Saturday;
    public TimeOnly RestStart { get; set; } = new(16, 0);
    public DayOfWeek? ShortDay { get; set; }
    public List<Entry> Entries { get; set; } = [];

    public DateOnly Month { get; set; }
    /// <summary>Zero means the payslip shows the agreed rate.</summary>
    public decimal PaidRate { get; set; }
    public Dictionary<int, decimal> PaidHours { get; set; } = Percents.ToDictionary(p => p, _ => 0m);

    public decimal RateOnPayslip => PaidRate > 0 ? PaidRate : AgreedRate;
    public WorkTerms Terms => new(SixDayWeek, RestDay, RestStart, ShortDay);

    public bool InMonth(DateTime d) => d.Year == Month.Year && d.Month == Month.Month;

    /// <summary>Prices every shift, then keeps the chosen month, so a week that starts in the previous month still counts.</summary>
    public List<ShiftPay> Calculate()
    {
        var off = Entries.Where(e => e.IsDayOff)
            .Select(e => new PaidAbsence(e.Date, LaborRules.DailyLimit(e.Date, false, Terms)));
        return OvertimeCalculator.Calculate(Entries.Where(e => !e.IsDayOff).Select(e => e.ToShift()), Terms, off)
            .Where(p => InMonth(p.Shift.Start)).ToList();
    }

    /// <summary>Made-up numbers for trying the app.</summary>
    public static AppState Demo()
    {
        var state = new AppState { AgreedRate = 45, Month = new(2026, 11, 1), ShortDay = DayOfWeek.Thursday };
        void Add(int day, int from, int to, int pause = 30) =>
            state.Entries.Add(new() { Date = new(2026, 11, day), Start = new(from, 0), End = new(to, 0), BreakMinutes = pause });
        foreach (int d in new[] { 1, 2, 3, 4, 5 }) Add(d, 7, 18);
        foreach (int d in new[] { 8, 9, 10, 11, 12 }) Add(d, 19, 6);
        Add(14, 8, 16);
        foreach (int d in new[] { 15, 16, 17, 18 }) Add(d, 7, 16);
        state.PaidHours = new() { [100] = 129.5m, [125] = 17, [150] = 0, [175] = 0, [200] = 0 };
        return state;
    }
}
