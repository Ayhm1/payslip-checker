using Payslip.Core;

namespace Payslip.Tests;

public class ReaderTests
{
    static string Hours(PayslipReading r) => string.Join(" ", r.Hours.Where(h => h.Value != 0).OrderBy(h => h.Key).Select(h => $"{h.Key}:{h.Value:0.##}"));

    // Invented payslips. The layouts differ on purpose.
    [Fact]
    public void ReadsRatesFromTheArithmetic()
    {
        var r = PayslipReader.Read([
            "תלוש שכר לחודש 11/2026",
            "שכר יסוד 129.50 45.00 5,827.50",
            "שעות נוספות 125% 17.00 56.25 956.25",
            "שעות נוספות 150% 4.00 45.00 270.00",
            "סה\"כ תשלומים 7,053.75",
            "מס הכנסה 164.63",
            "ביטוח לאומי 73.36",
            "דמי בריאות 227.84",
            "פנסיה עובד 6% 423.23",
            "פנסיה מעסיק 6.5% 458.49",
            "נטו לתשלום 6,164.69",
        ], 45);
        Assert.Equal("100:129.5 125:17 150:4", Hours(r));
        Assert.Equal(45, r.Rate);
        Assert.Equal(new DateOnly(2026, 11, 1), r.Month);
        Assert.Equal((7053.75m, 6164.69m), (r.Gross, r.Net));
        Assert.Equal((164.63m, 73.36m, 227.84m, 423.23m), (r.IncomeTax, r.NationalInsurance, r.Health, r.Pension));
    }

    [Fact]
    public void ExtraLinesMoveHoursOffTheNormalRate() =>
        Assert.Equal("100:125 125:15 150:6", Hours(PayslipReader.Read(
            ["שעות 146 40.00 5,840.00", "תוספת 25% 15 10.00 150.00", "תוספת 50% 6 20.00 120.00"], 40)));

    [Fact]
    public void LinesMadeToCrashOrFreezeTheReaderAreSkipped()
    {
        string Many(string words, int letters = 300) => string.Concat(Enumerable.Repeat(words, letters))[..letters];
        var r = PayslipReader.Read([
            "שכר יסוד 129.50 45.00 5,827.50",
            "ברוטו " + Many("111,", 120) + "111.00",
            "שעות נוספות 125% 399 " + Many("999,", 32) + "999 5",
            .. Enumerable.Repeat(Many("חג ") + "%", 100),
            .. Enumerable.Repeat(Many("9 "), 100),
        ], 45);
        Assert.Equal("100:129.5", Hours(r));
        Assert.Null(r.Gross);
    }

    [Fact]
    public void DaysOfMealsAreNotExtraHours() =>
        Assert.Equal("100:153.5", Hours(PayslipReader.Read(["שכר יסוד 153.50 84.00 12,894.00", "דמי כלכלה 21.00 22.60 474.60"], 84)));

    [Fact]
    public void APayslipAndAnHoursSheetInOneFileAreBothRead()
    {
        string[] file = ["תלוש שכר לחודש 11/2026", "שכר יסוד 160 45.00 7,200.00", "מס הכנסה 164.63", "דוח נוכחות", "1/11 07:00 16:00 0:30 8:30", "2/11 07:00 16:00 0:30 8:30", "3/11 22:00 06:00 0:30 7:30"];
        var slip = PayslipReader.Read(file, 45);
        Assert.Equal(("100:160", 164.63m), (Hours(slip), slip.IncomeTax));
        Assert.Equal(3, TimesheetReader.Read(file, slip.Month!.Value).Count);
    }

    [Fact]
    public void FindsAPaidRateBelowTheAgreedOne() =>
        Assert.Equal(40, PayslipReader.Read(["שעות 100 40.00 4,000.00", "125% 10 50.00 500.00"], 45).Rate);

    [Fact]
    public void AMisreadDigitIsNotBelieved() =>
        Assert.Equal("100:100", Hours(PayslipReader.Read(["שעות 100 45.00 4,500.00", "125% 17 56.25 966.25"], 45)));

    [Fact]
    public void AStrayDigitIsNotTheAmount() =>
        Assert.Equal(364.63m, PayslipReader.Read(["מס הכנסה 7 364.63"], 45).IncomeTax);

    [Fact]
    public void PaidDaysOffAreNotWorkedHours() =>
        Assert.Equal("100:160 150:8", Hours(PayslipReader.Read(
            ["שכר יסוד 160 45.00 7,200.00", "חופשה 17.2 45.00 774.00", "דמי מחלה 8 45.00 360.00", "חג 8 45.00 360.00", "עבודה בחג 150% 8 67.50 540.00"], 45)));

    [Fact]
    public void TheTaxedSumIsNotTheTax()
    {
        var r = PayslipReader.Read(["ברוטו לקצבה 9,000.00", "סה\"כ תשלומים 7,588.00", "ברוטו למס הכנסה 7,588.00", "שכר מבוטח ביטוח לאומי 7,588.00", "מס הכנסה 237.42", "ביטוח לאומי 78.92"], 45);
        Assert.Equal((7588m, 237.42m, 78.92m), (r.Gross, r.IncomeTax, r.NationalInsurance));
    }

    [Fact]
    public void ReversedHebrewIsStillFound() =>
        Assert.Equal(120.5m, PayslipReader.Read(["120.50 הסנכה סמ"], 45).IncomeTax);

    [Fact]
    public void PaymentsAndDeductionsOnOneLine()
    {
        var r = PayslipReader.Read([
            "תאריך תחילת עבודה 03/2019",
            "תלוש שכר נובמבר 2026",
            "001 שכר יסוד 160.00 45.00 7,200.00 שעות נוספות 125% 17.00 56.25 956.25",
            "012 שעות נוספות 150% 4.00 67.50 270.00 ביטוח לאומי 111.36",
            "013 שעות נוספות 150% 1.00- 67.50 67.50- מס הכנסה 264.63 2,611.40",
            "חופשה 2 ימים 16.00 45.00 720.00 תגמולים עובד 432.00",
            "הפרש שכר 8.00 45.00 360.00 דמי בריאות 286.84",
            "שכר יסוד 10/2026 5.00 45.00 225.00",
            "סה\"כ תשלומים 9,663.75 סה\"כ ניכויים 1,094.83",
        ], 45);
        Assert.Equal("100:160 125:17 150:3", Hours(r));
        Assert.Equal(new DateOnly(2026, 11, 1), r.Month);
        Assert.Equal((9663.75m, 264.63m, 111.36m, 286.84m, 432m), (r.Gross, r.IncomeTax, r.NationalInsurance, r.Health, r.Pension));
    }

    [Theory]
    [InlineData("מס הכנסה 8,964.70 355.10", 355.10)] // the taxed sum, then the tax
    [InlineData("מס הכנסה 310.55 3,102.40", 310.55)] // this month, then the year
    [InlineData("מס הכנסה 0.00 3,102.40", null)]
    [InlineData("מס הכנסה 3,507.30 6.00 210.44", 210.44)]
    [InlineData("מס הכנסה שולי 14.00", null)]
    [InlineData("זיכוי 2.25 מס הכנסה ביטוח לאומי 126.60", null)]
    [InlineData("0500 מס הכנסה 01.11.2026", null)]
    [InlineData("מס הכנסה 264.00-", 264.0)]
    public void TakesTheRightNumberAfterTheName(string line, double? expected) =>
        Assert.Equal((decimal?)expected, PayslipReader.Read([line], 45).IncomeTax);

    [Fact]
    public void AMinusAmongPlainDeductionsIsMoneyBack() =>
        Assert.Null(PayslipReader.Read(["מס הכנסה 264.00-", "ביטוח לאומי 100.10"], 45).IncomeTax);

    [Fact]
    public void InsuranceAndHealthInOneSumBelongToNeither()
    {
        var r = PayslipReader.Read(["ביטוח לאומי ומס בריאות 306.34"], 45);
        Assert.Equal((null, null), (r.NationalInsurance, r.Health));
    }

    [Fact]
    public void ARateWithFourDecimalsIsRead()
    {
        var r = PayslipReader.Read(["שכר שעות 176.50 48.2000 8,507.30", "קנס 1 45.00 45.00"], 45);
        Assert.Equal((48.2m, "100:176.5"), (r.Rate, Hours(r)));
    }

    [Fact]
    public void WithoutTheMonthOnThePageNoneIsGuessed() =>
        Assert.Null(PayslipReader.Read(["ותק 06/2021", "נטו 5,000.00"], 45).Month);

    [Theory]
    [InlineData("01/11/2026 ראשון 07:00 16:30 9:00", "01 07:00-16:30 b30")]
    [InlineData("1/11 ראשון 19:00 06:00", "01 19:00-06:00 b0")]
    [InlineData("02.11.26 06:00 19:00 10:30", "02 19:00-06:00 b30")]
    [InlineData("9:00 16:30 07:00 ראשון 01/11", "01 07:00-16:30 b30")]
    [InlineData("01/11 07:00 16:30 9:00 8:36 0:24", "01 07:00-16:30 b30")]
    [InlineData("3 שלישי 07:00 15:00", "03 07:00-15:00 b0")]
    [InlineData("01/11 ראשון 15:00 23:00 8:00", "01 15:00-23:00 b0")]
    [InlineData("01/11 ראשון 09:00 17:00 8:00", "01 09:00-17:00 b0")]
    [InlineData("01/11 ראשון 15:00 23:00 7:30", "01 15:00-23:00 b30")]
    [InlineData("8:00 23:00 15:00 ראשון 01/11", "01 15:00-23:00 b0")]
    [InlineData("01/11 ראשון 07:00 20:00", "01 07:00-20:00 b0")]
    [InlineData("3 שלישי 07:00 15:30 8.5", "03 07:00-15:30 b0")]
    [InlineData("8.5 15:30 07:00 01/11/2026", "01 07:00-15:30 b0")]
    [InlineData("1.11.26 07:00 15:30 8.50", "01 07:00-15:30 b0")]
    [InlineData("01/11/2026 07:00 20:00 12.50", "01 07:00-20:00 b30")]
    [InlineData("סה\"כ 176:30 168:00", "")]
    [InlineData("31/2 07:00 16:00", "")]
    public void ReadsHoursSheetLines(string line, string expected) =>
        Assert.Equal(expected, string.Join("|", TimesheetReader.Read([line], new(2026, 11, 1))
            .Select(s => $"{s.Start:dd HH:mm}-{s.End:HH:mm} b{s.BreakMinutes}")));

    [Theory]
    [InlineData("01/11/2026 חמישי חופשה 8:36 0:00", "")]
    [InlineData("01/11/2026 חמישי 07:02 חסר 8:36", "")]
    [InlineData("01/11/2026 חג 8:36 0:00", "")]
    [InlineData("01/11/2026 חמישי 07:02 8:36", "")]
    [InlineData("01/11/2026 חמישי 0:00 8:36 8:36", "")]
    [InlineData("סהכ 25% 2:00 4:00", "")]
    [InlineData("01/11 07:00 12:00 12:30 16:00 8.50", "01 07:00-16:00 b30")]
    [InlineData("01/11 22:00 02:00 02:30 07:00 8:30", "01 22:00-07:00 b30")]
    [InlineData("01/11 08:00 12:00 13:00 17:00", "01 08:00-17:00 b60")]
    [InlineData("01/11 08:00 12:00 16:00 20:00 8:00", "01 08:00-12:00 b0|01 16:00-20:00 b0")]
    [InlineData("01/11 16:00 24:00 8:00", "01 16:00-00:00 b0")]
    [InlineData("01/11 07:00 16:30 9:30 0:30 9:00", "01 07:00-16:30 b30")]
    [InlineData("01/11 07:00 16:30 9:30 8:36 0:54", "01 07:00-16:30 b0")]
    [InlineData("01/11 07:00 15:30 06:58 15:04 8:06", "01 06:58-15:04 b0")]
    [InlineData("01/11/26 19:00 02/11/26 07:00 11:30", "01 19:00-07:00 b30")]
    [InlineData("11:30 07:00 02/11/2026 19:00 01/11/2026", "01 19:00-07:00 b30")]
    [InlineData("5 08.11.2026 07:00 15:00", "08 07:00-15:00 b0")]
    public void DoesNotTakeOtherColumnsForAShift(string line, string expected) => ReadsHoursSheetLines(line, expected);

    [Fact]
    public void AYearCutAtTheEdgeIsTheSameAsOnTheOtherRows() =>
        Assert.Equal([new(2026, 12, 6, 16, 5, 0), new(2026, 12, 7, 15, 50, 0)], TimesheetReader.Read(["06-12-202 16:05 01:10 9:05 9:05", "07-12-2026 15:50 01:00 9:10 9:10"], new(2027, 1, 1)).Select(s => s.Start));

    [Theory]
    [InlineData("03-11-2026 01620 00:26 8:06 8:06", "03 16:20-00:26", "")]
    [InlineData("01-11-2026 0600 1514 914 9:14", "01 06:00-15:14", "")]
    [InlineData("04-11-2026 16:52 8:46 8:46", "", "4")]
    [InlineData("15-11-2026 16:04 7:26 7:26", "", "15")]
    [InlineData("02-11-2026 7:42 742", "", "2")]
    [InlineData("05-11-2026 1024 07:00 16:30 9:30 0:30 9:00", "05 07:00-16:30 b30", "")]
    [InlineData("23-11-2026 16:04 0150 0:46 9:46", "23 16:04-01:50", "")]
    [InlineData("11-11-2026 18:36 8:10", "", "11")]
    [InlineData("06-11-2026 0:00 0:00", "", "")]
    [InlineData("08-11-2026 00:00 08:36 8:36", "08 00:00-08:36", "")]
    public void ReadsTimesThatLostTheirColon_AndTellsTheDaysItCannotRead(string line, string expected, string missed)
    {
        List<DateOnly> unread = [];
        var shifts = TimesheetReader.Read(["20-11-2026 07:00 15:00 8:00", line], new(2026, 11, 1), unread).Where(s => s.Start.Day != 20);
        Assert.Equal((expected, missed), (string.Join("|", shifts.Select(s => $"{s.Start:dd HH:mm}-{s.End:HH:mm}" + (s.BreakMinutes > 0 ? $" b{s.BreakMinutes}" : ""))), string.Join(",", unread.Select(d => d.Day))));
    }

    [Fact]
    public void AShiftCodeIsNotADay() =>
        Assert.Equal(8, Assert.Single(TimesheetReader.Read(["משמרת 1 07:00 15:00", "08/11/2026 07:00 15:00"], new(2026, 11, 1))).Start.Day);

    // Worked examples from simplecalc.co.il, findlaw.co.il, bizportal.co.il and kolzchut.org.il, 2026. See docs/rules.md.
    [Theory]
    [InlineData(15000, 2.25, 0, 1571.5)]
    [InlineData(22000, 2.25, 1320, 3063.85)]
    [InlineData(10000, 2.25, 0, 575.1)]
    [InlineData(15000, 2.75, 900, 1212.85)]
    [InlineData(5000, 2.25, 0, 0)]
    [InlineData(8400, 2.25, 486, 181)]
    public void IncomeTaxMatchesPublishedExamples(decimal gross, decimal points, decimal pension, decimal tax) =>
        Assert.Equal(tax, TaxRules.Expected(gross, points, pension).IncomeTax);

    [Theory]
    [InlineData(6072, 364.32)]
    [InlineData(20000, 826.14)]
    public void PensionStopsAtTheAverageWage(decimal normalPay, decimal pension) => Assert.Equal(pension, TaxRules.Pension(normalPay));

    [Fact]
    public void InsuranceMatchesPublishedExample()
    {
        var d = TaxRules.Expected(15000, 2.75m, 900);
        Assert.Equal((591m, 626m), (Math.Round(d.NationalInsurance), Math.Round(d.Health)));
    }

    // From pay to bank, as published by cpa-dray.com and bizportal.co.il for 2026. The second one is before its study fund of 393.
    [Theory]
    [InlineData(11315, 2.75, 660, 9404)]
    [InlineData(18315, 7.75, 1080, 14949)]
    [InlineData(8000, 2.25, 0, 7340)]
    [InlineData(5000, 2.25, 300, 4487)]
    public void BankAmountMatchesPublishedExamples(decimal gross, decimal points, decimal pension, decimal net)
    {
        var d = TaxRules.Expected(gross, points, pension);
        Assert.Equal(net, Math.Round(gross - pension - d.IncomeTax - d.NationalInsurance - d.Health, MidpointRounding.AwayFromZero));
    }

    [Fact]
    public void InsuranceStopsAtTheCeiling()
    {
        var d = TaxRules.Expected(60000, 2.25m, 0);
        Assert.Equal(5709m, Math.Round(d.NationalInsurance + d.Health));
    }

    [Theory]
    [InlineData(2025, false)]
    [InlineData(2026, true)]
    [InlineData(2027, true)]
    [InlineData(2028, false)]
    public void IncomeTaxIsKnownOnlyForTheFrozenYears(int year, bool known) => Assert.Equal(known, TaxRules.KnowsIncomeTax(year));
}
