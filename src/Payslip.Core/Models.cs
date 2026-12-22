namespace Payslip.Core;

/// <summary>One worked shift in local wall-clock time. End may be on the next day.</summary>
public record Shift(DateTime Start, DateTime End, int BreakMinutes = 0);

/// <summary>A paid day off (holiday, sick, vacation). It fills the weekly base but is not priced here.</summary>
public record PaidAbsence(DateOnly Date, int Minutes);

/// <summary>The worker's terms, private sector. Rest starts on the day before RestDay, at RestStart.</summary>
public record WorkTerms(
    bool SixDayWeek = false,
    DayOfWeek RestDay = DayOfWeek.Saturday,
    TimeOnly RestStart = default,
    DayOfWeek? ShortDay = null);

/// <summary>A shift and how many of its minutes are owed at each percent of the hourly rate.</summary>
public record ShiftPay(Shift Shift, bool IsNight, IReadOnlyDictionary<int, int> MinutesByPercent);

/// <summary>One rate, compared: what the law gives against what the payslip shows.</summary>
public record ComparisonLine(int Percent, decimal OwedHours, decimal PaidHours, decimal OwedMoney, decimal PaidMoney)
{
    public decimal MissingMoney => OwedMoney - PaidMoney;
}
