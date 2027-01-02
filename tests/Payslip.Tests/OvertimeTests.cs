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
        string From(AppState state, DateTime start) => $"{state.OvertimeFrom(start):d/M HH:mm}";
        Assert.Equal("2/11 16:06", From(Saved(), Monday7));
        Assert.Equal("2/11 16:21", From(Saved(Day(1, 7, 16, 45)), Monday7));
        // A night shift: 7 hours and the break.
        Assert.Equal("3/11 05:30", From(Saved(), Monday7.AddHours(15)));
        // 42 hours are already full.
        Assert.Equal("6/11 07:00", From(Saved([.. Enumerable.Range(1, 5).Select(d => Day(d, 7, 18))]), Monday7.AddDays(4)));
        // The second shift of the day continues the first one. It is under 6 hours, so it is saved without a break.
        Assert.Equal("2/11 16:36", From(Saved(Day(2, 8, 12, 0)), Monday7.AddHours(5)));
    }

    [Theory]
    [InlineData("22 22:00", "23 06:00", 1, 0, "23 01:00")]
    [InlineData("23 00:10", "23 00:10", 23, 50, "22 23:50")]
    [InlineData("22 21:00", "22 21:30", 7, 0, "22 07:00")]
    [InlineData("22 09:00", "22 09:00", 20, 30, "21 20:30")]
    // Not yet 07:30, so it is not yesterday's 07:30 either.
    [InlineData("22 07:10", "22 07:10", 7, 30, null)]
    // The phone's clock was set back.
    [InlineData("25 07:00", "22 10:00", 6, 0, null)]
    public void MovedStart_IsTheNearestThatCanBeTrue(string start, string now, int hour, int minute, string? expected)
    {
        DateTime At(string text) => DateTime.Parse("2026-12-" + text);
        Assert.Equal(expected is null ? null : At(expected), AppState.MovedStart(At(start), new(hour, minute), At(now)));
        if (expected is null && At(start) <= At(now)) Assert.Equal(At("21 07:30"), AppState.MovedStart(At(start), new(hour, minute), At(now), rest: true));
    }

    [Fact]
    public void OvertimeFrom_CountsNoBreakInAShortShift()
    {
        // 3 hours are left of 8:36, and a shift under 6 hours is saved without a break.
        var state = Saved(Day(2, 6, 12, 24));
        Assert.Equal(Monday7.Date.AddHours(16), state.OvertimeFrom(Monday7.Date.AddHours(13)));
        // From 6 hours on, the usual break comes off.
        Assert.Equal(Monday7.Date.AddHours(20.6), Saved(Day(2, 6, 8, 0)).OvertimeFrom(Monday7.Date.AddHours(13.5)));
    }

    [Fact]
    public void OvertimeFrom_WhenMidnightMakesItANightShift()
    {
        // 15:00 to 23:59 is a day shift with no overtime. One minute more makes it a night shift, and all after 7 hours is overtime.
        var start = Monday7.Date.AddHours(15);
        Assert.Equal(Monday7.Date.AddDays(1), Saved().OvertimeFrom(start));
        int Paid(int minutes) => OvertimeCalculator.Calculate([new(start, start.AddMinutes(minutes), 30)], new())[0].Parts.Where(p => p.Overtime != Overtime.None).Sum(p => p.Minutes);
        Assert.Equal((0, 90), (Paid(539), Paid(540)));
    }

    [Fact]
    public void OvertimeFrom_KnowsTheNightShiftLaterThatDay()
    {
        var state = Saved();
        state.Entries.Add(new() { Date = DateOnly.FromDateTime(Monday7), Start = new(22, 0), End = new(5, 0), BreakMinutes = 30, Planned = true });
        Assert.Equal(Monday7.AddHours(7.5).AddSeconds(-30), state.OvertimeFrom(Monday7));
    }

    [Fact]
    public void OvertimeFrom_IsTheFirstMinuteThatIsPaidAsOvertime()
    {
        var random = new Random(3);
        for (int run = 0; run < 60; run++)
        {
            var state = Saved();
            state.SixDayWeek = random.Next(2) == 0;
            var start = new DateTime(2026, 11, 1).AddDays(random.Next(1, 7)).AddMinutes(random.Next(1440));
            for (var date = new DateOnly(2026, 11, 1); date <= DateOnly.FromDateTime(start); date = date.AddDays(1))
            {
                var entry = new Entry { Date = date, Start = new(random.Next(0, 12), 0), BreakMinutes = random.Next(60), IsDayOff = random.Next(5) == 0 };
                entry.End = entry.Start.AddMinutes(random.Next(120, 700));
                if (random.Next(5) > 0 && (entry.IsDayOff ? date < DateOnly.FromDateTime(start) : entry.ToShift().End <= start)) state.Entries.Add(entry);
            }
            int told = (int)(state.OvertimeFrom(start) - start).TotalMinutes;
            int Paid(int minutes)
            {
                var later = new AppState { SixDayWeek = state.SixDayWeek, Entries = [.. state.Entries] };
                later.AddWorked(start, start.AddMinutes(minutes));
                return later.Calculate(DateOnly.FromDateTime(start))[^1].Parts.Where(p => p.Overtime != Overtime.None).Sum(p => p.Minutes);
            }
            Assert.True(Paid(told + 1) > 0);
            // At six hours the break takes the overtime away again, so the later hour is told.
            if (told > 0 && !(told >= 360 && Paid(359) > 0)) Assert.Equal(0, Paid(told - 1));
        }
    }

    [Fact]
    public void UsualBreak_NeverSwallowsTheNextShift()
    {
        var state = Saved(Day(1, 7, 20, 400));
        state.AddTaps([Monday7, Monday7.AddHours(6.5)]);
        Assert.Equal(2, state.Entries.Count);
        Assert.Equal(30, state.Entries[1].BreakMinutes);
    }

    [Fact]
    public void KolZchut_AWeekOfVacationIsAFullWeek()
    {
        // Sunday to Thursday off counts as 42 hours, so 4 hours on Friday are 2 at 125% and 2 at 150%.
        var state = Saved([.. Enumerable.Range(1, 5).Select(d => new Entry { Date = new(2026, 11, d), IsDayOff = true }), Day(6, 8, 12, 0)]);
        Assert.Equal([(125, 120), (150, 120)], state.Calculate(new DateOnly(2026, 11, 1))[0].Parts.Select(p => (p.Percent, p.Minutes)));
        // Two days off beside three full days are 42 hours too, and no overtime.
        state = Saved([.. state.Entries[..2], .. Enumerable.Range(3, 3).Select(d => new Entry { Date = new(2026, 11, d), Start = new(7, 0), End = new(15, 36), BreakMinutes = 0 })]);
        Assert.All(state.Calculate(new DateOnly(2026, 11, 1)), s => Assert.Equal(100, Assert.Single(s.Parts).Percent));
    }

    [Fact]
    public void KolZchut_SixDayWeek_ShortDaysDoNotCancelALongOne() =>
        Assert.Equal("100%:42 125%:1", Pay(SixDay, [Net(Sunday, 9), .. SunToThu(7)[1..], Net(Friday, 6)]));

    [Fact]
    public void WhatIsSavedIsTheSameWithoutReflection()
    {
        var state = Saved(Day(2, 22, 6));
        (state.RestEnd, state.ShortDay, state.PaidBreak, state.WorkingSince) = (2800, DayOfWeek.Friday, false, Monday7);
        state.OldRates.Add(new(new(2026, 10, 1), 48.5m));
        state.Rests.Add(new(Monday7, Monday7.AddHours(36)));
        state.FreeDays.Add(new(2026, 11, 3));
        state.SlipFor(new(2026, 11, 1)).Hours[125] = 7.25m;
        string json = System.Text.Json.JsonSerializer.Serialize(state, StateJson.Default.AppState);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(state), json);
        Assert.Equal(json, System.Text.Json.JsonSerializer.Serialize(System.Text.Json.JsonSerializer.Deserialize(json, StateJson.Default.AppState)!, StateJson.Default.AppState));
        // Another app's file is not an empty backup.
        Assert.Throws<System.Text.Json.JsonException>(() => System.Text.Json.JsonSerializer.Deserialize("{}", StateJson.Default.AppState));
    }

    /// <summary>The days of November 2026 with nothing saved that are asked about at that moment. The 1st is a Sunday.</summary>
    static string Asked(AppState state, int day, int hour = 12) => string.Join(' ', state.ForgottenDays(new(2026, 11, day, hour, 0, 0)).Select(d => d.Day));

    static Entry[] Weekdays(int to, params int[] except) =>
        [.. Enumerable.Range(1, to).Where(d => new DateOnly(2026, 11, d).DayOfWeek < DayOfWeek.Friday && !except.Contains(d)).Select(d => Day(d, 7, 16))];

    [Fact]
    public void ForgottenDays_AreWorkdaysWithNothingSaved()
    {
        Assert.Equal("", Asked(Saved(), 6));
        Assert.Equal("3 5", Asked(Saved(Day(1, 7, 16), Day(2, 7, 16), Day(4, 7, 16)), 7));
        // Today is not over, and two weeks ago nobody remembers the hours.
        Assert.Equal("15 24", Asked(Saved(Weekdays(26, 3, 15, 24)), 29));
        // Fridays were worked, whatever the terms say.
        Assert.Equal("20", Asked(Saved([.. Weekdays(19), Day(6, 7, 12), Day(13, 7, 12)]), 22));
        var running = Saved(Weekdays(4));
        running.WorkingSince = new(2026, 11, 5, 7, 0, 0);
        Assert.Equal("", Asked(running, 6));
    }

    [Fact]
    public void ForgottenDays_NightShiftIsAskedAboutAfterItsEnd()
    {
        var nights = Saved(Day(1, 22, 6), Day(2, 22, 6));
        Assert.Equal("", Asked(nights, 4, 5));
        Assert.Equal("3", Asked(nights, 4, 6));
        nights.Rests.Add(new(new(2026, 11, 3, 6, 0, 0), new(2026, 11, 4, 20, 0, 0)));
        Assert.Equal("", Asked(nights, 4, 6));
    }

    [Fact]
    public void ForgottenDays_StopsWhenItsGuessesAreWrong()
    {
        // Every second week three days, and never the same ones.
        var mixed = Saved(Day(1, 7, 16), Day(3, 7, 16), Day(5, 7, 16), Day(9, 7, 16), Day(11, 7, 16), Day(15, 7, 16), Day(17, 7, 16), Day(19, 7, 16), Day(23, 7, 16), Day(25, 7, 16));
        mixed.FreeDays = [new(2026, 11, 2), new(2026, 11, 4)];
        Assert.Equal("", Asked(mixed, 27));

        // A week off is no reason to stop.
        var back = Saved([.. Weekdays(12), Day(22, 7, 16), Day(24, 7, 16)]);
        Assert.Equal("15 16 17 18 19 23", Asked(back, 25));
        back.FreeDays = [.. Enumerable.Range(15, 5).Select(d => new DateOnly(2026, 11, d))];
        Assert.Equal("23", Asked(back, 25));
    }

    [Fact]
    public void Kinds_AreTheNearestShiftOfEachKind()
    {
        var state = Saved(Day(1, 7, 16), Day(2, 16, 1), Day(3, 23, 7), Day(4, 6, 15), Day(12, 1, 9));
        Assert.Equal("6 23 16", string.Join(' ', state.Kinds(new(2026, 11, 7)).Select(e => e.Start.Hour)));
        Assert.Equal("7 16 23", string.Join(' ', state.Kinds(new(2026, 10, 30)).Select(e => e.Start.Hour)));
        Assert.Empty(state.Kinds(new(2027, 2, 1)));
    }

    [Fact]
    public void PayslipDue_IsLastMonthUntilItIsEnteredOrPutOff()
    {
        DateOnly november = new(2026, 11, 1), december = new(2026, 12, 1);
        var state = Saved(Weekdays(26));
        Assert.Null(state.PayslipDue(new(2026, 11, 30)));
        Assert.Equal(november, state.PayslipDue(december));
        state.PayslipNotYet(december);
        Assert.Null(state.PayslipDue(new(2026, 12, 9)));
        Assert.Equal(november, state.PayslipDue(new(2026, 12, 10)));
        state.PayslipNotYet(new(2026, 12, 10));
        Assert.Null(state.PayslipDue(new(2026, 12, 31)));

        state.PayslipLater = null;
        // Looking at a month makes an empty payslip for it.
        state.SlipFor(november);
        Assert.Equal(november, state.PayslipDue(december));
        state.SlipFor(november).Gross = 9000;
        Assert.Null(state.PayslipDue(december));
        // Half a month of shifts cannot be compared.
        Assert.Null(Saved(Day(15, 7, 16)).PayslipDue(december));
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
    public void ChangeRate_KeepsPastMonthsAndTakesATypoBack()
    {
        var state = Saved(Day(2, 7, 16));
        DateOnly december = new(2026, 12, 20);
        state.ChangeRate(60, december);
        Assert.Equal((50m, 60m), (state.RateOn(new(2026, 11, 30)), state.RateOn(new(2026, 12, 1))));
        state.ChangeRate(65, december);
        Assert.Equal(50, Assert.Single(state.OldRates).Rate);
        state.ChangeRate(50, december);
        Assert.Empty(state.OldRates);
    }

    [Fact]
    public void APaidBreakIsNotTakenOff()
    {
        var state = Saved(Day(3, 7, 17));
        state.Entries[0].BreakMinutes = 30;
        int Minutes() => state.Calculate(state.Entries).Sum(p => p.Parts.Sum(x => x.Minutes));
        Assert.Equal(570, Minutes());
        state.PaidBreak = true;
        Assert.Equal((600, 0), (Minutes(), state.AddWorked(Monday7.AddDays(7), Monday7.AddDays(7).AddHours(9)).Added.BreakMinutes));
        // Answering no brings back what was written on the day.
        state.PaidBreak = false;
        state.Entries.RemoveAt(1);
        Assert.Equal(570, Minutes());
        // The said length is for new shifts of 6 hours or more. Saved ones are only pointed out.
        state.BreakLength = 45;
        Assert.Equal((570, 1, 45, 0), (Minutes(), state.OtherBreaks().Count(), state.UsualBreak(TimeSpan.FromHours(6)), state.UsualBreak(TimeSpan.FromHours(5))));
    }

    [Fact]
    public void AddTaps_TellsWhatTheLastTapDid()
    {
        Tapped Did(params DateTime[] taps) => Saved(Day(3, 7, 16)).AddTaps(taps);
        Assert.Equal(Tapped.Started, Did(Monday7));
        Assert.Equal(Tapped.Saved, Did(Monday7, Monday7.AddHours(8)));
        Assert.Equal(Tapped.TooShort, Did(Monday7, Monday7.AddSeconds(20)));
        // The phone's clock was set back.
        Assert.Equal(Tapped.TooShort, Did(Monday7, Monday7.AddMinutes(-5)));
        // Forgotten for 24 hours is still a shift, a minute more is not.
        Assert.Equal(Tapped.Saved, new AppState().AddTaps([Monday7, Monday7.AddHours(24)]));
        Assert.Equal(Tapped.TooLong, new AppState().AddTaps([Monday7, Monday7.AddHours(24).AddMinutes(1)]));
        Assert.Equal(Tapped.Overlaps, Did(Monday7.AddHours(20), Monday7.AddHours(25)));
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
    public void FirstVersionBackup_KeepsItsDaysAndPayslip()
    {
        var state = System.Text.Json.JsonSerializer.Deserialize<AppState>("""
            {"AgreedRate":45,"SixDayWeek":true,"RestDay":5,"RestStart":"17:00:00","ShortDay":null,
             "Entries":[{"Date":"2026-11-08","Start":"19:00:00","End":"06:00:00","BreakMinutes":30,"IsDayOff":false}],
             "Month":"2026-11-05","PaidRate":44.5,"PaidHours":{"100":130,"125":17,"150":0,"175":0,"200":0}}
            """)!;
        state.MoveOldPayslip();
        state.Validate();
        Assert.Equal(new TimeOnly(6, 0), Assert.Single(state.Entries).End);
        Assert.Equal((44.5m, 130m), (state.Slips["2026-11"].Rate, state.Slips["2026-11"].Hours[100]));
    }

    [Theory]
    [InlineData("\"AgreedRate\":45", true)]
    [InlineData("\"WorkingSince\":\"9999-12-31T23:00:00\"", false)]
    [InlineData("\"CreditPoints\":7.9e28", false)]
    [InlineData("\"RestDay\":99", false)]
    [InlineData("\"Rests\":[{\"From\":\"0001-01-01T00:00:00\",\"To\":\"2026-11-01T00:00:00\"}]", false)]
    public void ABackupWithImpossibleValuesIsRefused(string value, bool good)
    {
        var state = System.Text.Json.JsonSerializer.Deserialize<AppState>($"{{\"Entries\":[],{value}}}")!;
        Assert.Equal(good, Record.Exception(state.CheckLimits) is null);
    }

    [Fact]
    public void ABackupMadeToFreezeTheAppIsRefusedOrQuick()
    {
        var state = new AppState();
        for (int i = 0; i < 20_000; i++)
        {
            state.Entries.Add(new() { Date = new DateOnly(1960, 1, 1).AddDays(i) });
            state.Rests.Add(new(new(2026, 12, 1), new DateTime(2026, 12, 2).AddSeconds(i)));
        }
        state.CheckLimits();
        // Comparing every rest with every shift took minutes.
        Assert.Equal(20_000, state.RealRests().Count());
        state.Rests.Add(state.Rests[0]);
        Assert.Throws<ArgumentException>(state.CheckLimits);
    }

    [Fact]
    public void Letter_NamesOnlyTheLinesThatDiffer()
    {
        var owed = OvertimeCalculator.Calculate([Net(Monday, 10)], SixDay);
        var paid = new Dictionary<int, decimal> { [100] = 8, [125] = .5m };
        string letter = PayslipComparer.Letter(new(2026, 11, 1), PayslipComparer.Compare(owed, 40, paid, 40), 40, 40);
        Assert.Contains("11/2026", letter);
        Assert.Contains("75.00", letter);
        Assert.Contains("שעות נוספות 125%: לפי הרישום שלי 2 שעות, בתלוש 0.5 שעות.", letter);
        Assert.DoesNotContain("100%", letter);
        Assert.DoesNotContain("שכר לשעה", letter);
    }

    [Fact]
    public void Letter_IsARequestAndNotALegalLetter()
    {
        string letter = PayslipComparer.Letter(new(2026, 11, 1), [new(125, 10, 7, 500, 350), new(200, 3, 1, 240, 80)], 40, 38);
        Assert.DoesNotMatch("חוק|תביע|התרא|בית.?דין|עורך|עו\"ד|תוך|פיצוי|הלנ", letter);
    }

    [Fact]
    public void Letter_SumsAddUpToTheTotal()
    {
        // 2 more hours at 100%, 3 fewer at 125%, a lower rate, and 1.2 minutes lost to rounding.
        ComparisonLine Line(int percent, decimal owed, decimal paid) => new(percent, owed, paid, owed * 52 * percent / 100, paid * 50 * percent / 100);
        string letter = PayslipComparer.Letter(new(2026, 11, 1), [Line(100, 80, 82), Line(125, 10, 7), Line(150, 2.02m, 2)], 52, 50);
        Assert.Contains("חסרים בו 280.06", letter);
        Assert.Contains("סוכם על 52.00 ש\"ח, בתלוש 50.00 ש\"ח. ההפרש על השעות שבתלוש: חסרים 187.50", letter);
        Assert.Contains("שעות רגילות 100%: לפי הרישום שלי 80 שעות, בתלוש 82 שעות. בתלוש יש 104.00 ש\"ח יותר.", letter);
        Assert.Contains("שעות נוספות 125%: לפי הרישום שלי 10 שעות, בתלוש 7 שעות. חסרים 195.00", letter);
        Assert.Contains("הפרשי עיגול: חסרים 1.56", letter);
    }

    [Fact]
    public void Letter_SaysWhatWasNotFoundAndNamesTheRest()
    {
        ComparisonLine Line(int percent, decimal owed, decimal paid) => new(percent, owed, paid, owed * 40 * percent / 100, paid * 40 * percent / 100);
        string letter = PayslipComparer.Letter(new(2026, 11, 1), [Line(150, 1, 0), Line(200, 3, 1)], 40, 40);
        Assert.Contains("שעות 150% (נוספות או מנוחה שבועית): לפי הרישום שלי שעה אחת, בתלוש לא מצאתי שעות כאלה. חסרים 60.00", letter);
        Assert.Contains("שעות נוספות 200% (מנוחה שבועית): לפי הרישום שלי 3 שעות, בתלוש שעה אחת. חסרים 160.00", letter);
    }

    [Theory]
    [InlineData(0, true)] // No gross: maybe not typed yet.
    [InlineData(900, true)] // The gross has room for them.
    [InlineData(415, false)] // The typed hours are the whole gross, so 125% was not paid.
    public void NotTyped_IsUnpaidOnlyWhenTheGrossIsUsedUp(int gross, bool unsure)
    {
        var owed = OvertimeCalculator.Calculate([Net(Monday, 10)], SixDay);
        var lines = PayslipComparer.Compare(owed, 50, new Dictionary<int, decimal> { [100] = 8 }, 50);
        Assert.Equal(unsure ? [125] : [], PayslipComparer.NotTyped(lines, 50, gross));
    }

    [Fact]
    public void RealRests_BetweenTwoTimes_AreTheOnesThatTouchThem()
    {
        Rest November = new(new(2026, 11, 29, 17, 0, 0), new(2026, 12, 1)), first = new(new(2026, 11, 30, 17, 0, 0), new(2026, 12, 2)), cut = new(new(2026, 12, 31), new(2027, 1, 2)), January = new(new(2027, 1, 1), new(2027, 1, 3));
        var state = new AppState { Rests = [November, first, cut, January], Entries = [new() { Date = new(2026, 12, 31), Start = new(9, 0), End = new(17, 0) }] };
        Assert.Equal([(first, first), (cut, new(cut.From, new(2026, 12, 31, 9, 0, 0)))], state.RealRests(new(2026, 12, 1), new(2027, 1, 1)));
    }
}
