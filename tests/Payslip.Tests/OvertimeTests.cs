using Payslip.Core;
using static System.DayOfWeek;

namespace Payslip.Tests;

/// <summary>Cases named "KolZchut_" copy the inputs and results of worked examples on kolzchut.org.il. See docs/rules.md.</summary>
public class OvertimeTests
{
    static readonly WorkTerms FiveDay = new(RestStart: new(16, 30));
    static readonly WorkTerms SixDay = FiveDay with { SixDayWeek = true };

    // Sunday 1 November 2026 starts a clean week.
    static DateTime At(DayOfWeek day, double hour) => new DateTime(2026, 11, 1).AddDays((int)day).AddMinutes(Math.Round(hour * 60));
    static Shift Net(DayOfWeek day, double hours, double from = 7) => new(At(day, from), At(day, from + hours));
    static Shift[] SunToThu(double hours) => [.. new[] { Sunday, Monday, Tuesday, Wednesday, Thursday }.Select(d => Net(d, hours))];

    static string Pay(WorkTerms terms, IEnumerable<Shift> shifts, params PaidAbsence[] off) =>
        string.Join(" ", OvertimeCalculator.Calculate(shifts, terms, off)
            .SelectMany(s => s.Parts).GroupBy(p => p.Percent).OrderBy(g => g.Key)
            .Select(g => $"{g.Key}%:{g.Sum(p => p.Minutes) / 60.0:0.##}"));

    [Fact]
    public void KolZchut_ShortDayWorkedInFull_IsOneOvertimeHour() =>
        Assert.Equal("100%:42 125%:1", Pay(FiveDay with { ShortDay = Thursday },
            SunToThu(9).Select(s => s with { BreakMinutes = 24 })));

    [Fact]
    public void KolZchut_FiveDayWeekPlusFriday() =>
        Assert.Equal("100%:42 125%:3 150%:1", Pay(FiveDay with { ShortDay = Thursday }, [.. SunToThu(8.6), Net(Friday, 3)]));

    [Fact]
    public void KolZchut_PaidHolidayFillsTheWeek() =>
        Assert.Equal("100%:34.4 125%:2 150%:2", Pay(FiveDay, [.. SunToThu(8.6)[..4], Net(Friday, 4)],
            new PaidAbsence(new(2026, 11, 5), 456)));

    [Fact]
    public void KolZchut_SixDayWeek_OneLongDay() =>
        Assert.Equal("100%:42 125%:1", Pay(SixDay, [Net(Sunday, 9), .. SunToThu(7)[1..], Net(Friday, 6)]));

    [Fact]
    public void KolZchut_SixDayWeek_FridayCrossesTheWeeklyBase() =>
        Assert.Equal("100%:42 125%:2 150%:1", Pay(SixDay, [.. SunToThu(8), Net(Friday, 5)]));

    [Fact]
    public void KolZchut_SixDayWeek_DailyThenWeekly() =>
        Assert.Equal("100%:42 125%:3 150%:1", Pay(SixDay, [Net(Sunday, 9), .. SunToThu(8)[1..], Net(Friday, 5)]));

    [Fact]
    public void KolZchut_NightShift_16To02_HasThreeOvertimeHours() =>
        Assert.Equal("100%:7 125%:2 150%:1", Pay(SixDay, [Net(Monday, 10, from: 16)]));

    [Fact]
    public void KolZchut_NightShift_04To12_EighthHourIsOvertime() =>
        Assert.Equal("100%:7 125%:1", Pay(SixDay, [Net(Monday, 8, from: 4)]));

    [Fact]
    public void KolZchut_FridayShiftIntoRest_AfterFullWeek() =>
        Assert.Equal("100%:42 125%:2 200%:4", Pay(SixDay, [.. SunToThu(8), Net(Friday, 8, from: 12.5)]));

    [Fact]
    public void KolZchut_RestDayRates() =>
        Assert.Equal("150%:8 175%:2 200%:1", Pay(SixDay, [Net(Saturday, 11, from: 8)]));

    [Fact]
    public void KolZchut_SaturdayNight_IsStillRest_WhenRestStartsAtShabbat() =>
        Assert.Equal("150%:5", Pay(SixDay, [Net(Saturday, 5, from: 18)]));

    [Fact]
    public void KolZchut_RestEndsAfter36Hours() =>
        Assert.Equal("100%:1 150%:4", Pay(SixDay with { RestStart = new(10, 0) }, [Net(Saturday, 5, from: 18)]));

    [Fact]
    public void RestCanEndAtAnotherHour() =>
        // Friday 16:00 to Saturday 19:00 is 27 hours, so Saturday 18:00 to 23:00 has one hour of rest.
        Assert.Equal("100%:4 150%:1", Pay(SixDay with { RestStart = new(16, 0), RestMinutes = 27 * 60 }, [Net(Saturday, 5, from: 18)]));

    [Fact]
    public void KolZchut_LastTwoHoursOfFridayAreRest() =>
        Assert.Equal("100%:6.5 150%:0.5 175%:1.5", Pay(FiveDay, [Net(Friday, 8.5, from: 10)]));

    [Fact]
    public void OneMinuteUnderTwoNightHours_IsNotANightShift()
    {
        Assert.False(LaborRules.IsNightShift(new(At(Monday, 16), At(Monday, 24).AddMinutes(-1))));
        Assert.True(LaborRules.IsNightShift(new(At(Monday, 16), At(Monday, 24))));
    }

    [Fact]
    public void FridayRestDay_MovesTheRestAndTheDayBefore()
    {
        var terms = SixDay with { RestDay = Friday };
        Assert.Equal("150%:4", Pay(terms, [Net(Friday, 4)]));
        Assert.Equal("100%:7 125%:1", Pay(terms, [Net(Thursday, 8, from: 6)]));
        Assert.Equal("100%:4", Pay(terms, [Net(Saturday, 4)]));
    }

    [Fact]
    public void SundayRestDay_WrapsAroundTheWeek() =>
        Assert.Equal("150%:4", Pay(SixDay with { RestDay = Sunday }, [Net(Sunday, 4)]));

    [Theory]
    [InlineData(4, "100%:7 125%:2")]
    [InlineData(16, "150%:7 125%:2")]
    public void NightWorker_BackOnSaturdayNight_DependsOnWhenRestStarted(int restStart, string expected)
    {
        // Rest from Friday 04:00 ends Saturday 16:00. Rest from Friday 16:00 ends Sunday 04:00.
        var pay = Pay(SixDay with { RestStart = new(restStart, 0) }, [Net(Saturday, 9, from: 21)]);
        Assert.Equal(expected.Split(' ').Order(), pay.Split(' ').Order());
    }

    [Fact]
    public void TwoShiftsOnOneDay_ShareTheDailyLimit() =>
        Assert.Equal("100%:8 125%:2", Pay(SixDay, [Net(Monday, 5, from: 6), Net(Monday, 5, from: 13)]));

    [Fact]
    public void EveryWorkedMinuteIsPaidExactlyOnce()
    {
        var random = new Random(1);
        for (int run = 0; run < 100; run++)
        {
            var shifts = Enumerable.Range(0, 28).Where(_ => random.Next(4) > 0).Select(d =>
            {
                var start = new DateTime(2026, 11, 1).AddDays(d).AddMinutes(random.Next(0, 720));
                return new Shift(start, start.AddMinutes(random.Next(60, 720)), random.Next(0, 45));
            }).ToList();
            var paid = OvertimeCalculator.Calculate(shifts, random.Next(2) == 0 ? FiveDay : SixDay);
            Assert.Equal(shifts.Sum(s => (s.End - s.Start).TotalMinutes - s.BreakMinutes),
                paid.Sum(p => p.Parts.Sum(x => x.Minutes)));
        }
    }

    [Fact]
    public void EachPartSaysWhyItIsPaidThatWay()
    {
        var pay = OvertimeCalculator.Calculate([.. SunToThu(8), Net(Friday, 8, from: 12.5)], SixDay)[^1];
        Assert.Equal(7 * 60, pay.DailyLimit);
        Assert.Equal([
            new PayPart(100, Overtime.None, false, 120),
            new PayPart(125, Overtime.Weekly, false, 120),
            new PayPart(200, Overtime.Weekly, true, 240),
        ], pay.Parts);
        Assert.Equal(360m, pay.Parts[2].Money(45));
    }

    [Fact]
    public void BadShiftsAreRejected()
    {
        void Rejects(params Shift[] s) => Assert.Throws<ArgumentException>(() => OvertimeCalculator.Calculate(s, SixDay));
        Rejects(new Shift(At(Monday, 8), At(Monday, 8)));
        Rejects(new Shift(At(Monday, 8), At(Tuesday, 9)));
        Rejects(Net(Monday, 1) with { BreakMinutes = 60 });
        Rejects(Net(Monday, 5), Net(Monday, 5, from: 11));
    }

    [Fact]
    public void Compare_FindsTheMissingMoney()
    {
        // Kol Zchut rest-day example: 30 an hour gives 45, 52.50 and 60.
        var owed = OvertimeCalculator.Calculate([Net(Saturday, 11, from: 8)], SixDay);
        var lines = PayslipComparer.Compare(owed, 30, new Dictionary<int, decimal> { [150] = 11 }, 30);
        Assert.Equal([360m, 105m, 60m], lines.Select(l => l.OwedMoney));
        Assert.Equal(30m, lines.Sum(l => l.MissingMoney));
    }

    static readonly DateTime Monday7 = new(2026, 11, 2, 7, 0, 30);

    static AppState Saved(params Entry[] days) => new() { AgreedRate = 50, Entries = [.. days] };
    static Entry Day(int day, int start, int end, int pause = 30) => new() { Date = new(2026, 11, day), Start = new(start, 0), End = new(end, 0), BreakMinutes = pause };

    [Fact]
    public void OvertimeFrom_CountsTheDayTheBreakAndTheWeek()
    {
        string? From(AppState state, DateTime start) => state.OvertimeFrom(start)?.ToString("d/M HH:mm");
        Assert.Equal("2/11 16:06", From(Saved(), Monday7));
        Assert.Equal("2/11 16:21", From(Saved(Day(1, 7, 16, 45)), Monday7));
        // A night shift: 7 hours and the break.
        Assert.Equal("3/11 05:30", From(Saved(), Monday7.AddHours(15)));
        // 42 hours are already full.
        Assert.Equal("6/11 07:00", From(Saved([.. Enumerable.Range(1, 5).Select(d => Day(d, 7, 18))]), Monday7.AddDays(4)));
        // The second shift of the day continues the first one.
        Assert.Equal("2/11 17:06", From(Saved(Day(2, 8, 12, 0)), Monday7.AddHours(5)));
    }

    [Fact]
    public void AddTaps_SavesAShiftTheAppHasNotSeen()
    {
        var state = Saved(Day(2, 7, 16));
        state.Entries[0].Planned = true;
        state.AddTaps([Monday7, Monday7.AddHours(8), Monday7.AddHours(20)]);
        var worked = Assert.Single(state.Entries);
        Assert.Equal((new TimeOnly(7, 0), new TimeOnly(15, 0), 30), (worked.Start, worked.End, worked.BreakMinutes));
        Assert.Equal(new DateTime(2026, 11, 3, 3, 0, 0), state.WorkingSince);
        Assert.Equal((375m, 450), state.MonthSoFar(Monday7.AddHours(9)));
        Assert.Equal((0m, 0), state.MonthSoFar(Monday7.AddHours(2)));
    }

    [Fact]
    public void AddTaps_LeavesOutWhatOverlaps()
    {
        var state = Saved(Day(2, 7, 16));
        state.AddTaps([Monday7.AddHours(1), Monday7.AddHours(3)]);
        Assert.Equal(new TimeOnly(16, 0), Assert.Single(state.Entries).End);
        Assert.Null(state.WorkingSince);
    }

    [Fact]
    public void Letter_NamesOnlyTheLinesThatDiffer()
    {
        var owed = OvertimeCalculator.Calculate([Net(Monday, 10)], SixDay);
        var paid = new Dictionary<int, decimal> { [100] = 8, [125] = .5m };
        string letter = PayslipComparer.Letter(new(2026, 11, 1), PayslipComparer.Compare(owed, 40, paid, 40), 40, 40);
        Assert.Contains("11/2026", letter);
        Assert.Contains("75.00", letter);
        Assert.Contains("שעות 125%: לפי הרישום שלי 2, בתלוש 0.5.", letter);
        Assert.DoesNotContain("100%", letter);
        Assert.DoesNotContain("שכר לשעה", letter);
    }
}
