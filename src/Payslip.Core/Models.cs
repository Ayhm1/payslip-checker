namespace Payslip.Core;

/// <summary>One worked shift in local wall-clock time. End may be on the next day.</summary>
public record Shift(DateTime Start, DateTime End, int BreakMinutes = 0);

/// <summary>A paid day off (holiday, sick, vacation). It fills the weekly base but is not priced here.</summary>
public record PaidAbsence(DateOnly Date, int Minutes);

/// <summary>The worker's terms, private sector. Rest starts on the day before RestDay, at RestStart, and lasts RestMinutes.</summary>
public record WorkTerms(
    bool SixDayWeek = false,
    DayOfWeek RestDay = DayOfWeek.Saturday,
    TimeOnly RestStart = default,
    DayOfWeek? ShortDay = null,
    int RestMinutes = LaborRules.RestHours * 60);

/// <summary>Why a minute is overtime: the day was already full, or the week was.</summary>
public enum Overtime { None, Daily, Weekly }

/// <summary>A group of minutes owed at the same percent, for the same reason.</summary>
public record PayPart(int Percent, Overtime Overtime, bool IsRest, int Minutes)
{
    public decimal Money(decimal hourlyRate) => Minutes * hourlyRate * Percent / 6000;
}

/// <summary>A shift, how long its day was before overtime, and what each part of it is owed.</summary>
public record ShiftPay(Shift Shift, bool IsNight, int DailyLimit, IReadOnlyList<PayPart> Parts);

/// <summary>One rate, compared: what the law gives against what the payslip shows.</summary>
public record ComparisonLine(int Percent, decimal OwedHours, decimal PaidHours, decimal OwedMoney, decimal PaidMoney)
{
    public decimal MissingMoney => OwedMoney - PaidMoney;
}
