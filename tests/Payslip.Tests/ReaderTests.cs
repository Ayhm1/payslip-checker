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

    // Worked examples from simplecalc.co.il, findlaw.co.il and bizportal.co.il, 2026. See docs/rules.md.
    [Theory]
    [InlineData(15000, 2.25, 0, 1571.5)]
    [InlineData(22000, 2.25, 1320, 3063.85)]
    [InlineData(10000, 2.25, 0, 575.1)]
    [InlineData(15000, 2.75, 900, 1212.85)]
    [InlineData(5000, 2.25, 0, 0)]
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
}
