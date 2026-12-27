namespace Payslip.Core;

public static class PayslipComparer
{
    /// <summary>Compares owed time with the hours printed on the payslip, rate by rate.</summary>
    public static List<ComparisonLine> Compare(
        IEnumerable<ShiftPay> owed, decimal agreedRate, IReadOnlyDictionary<int, decimal> paidHours, decimal paidRate)
    {
        var owedHours = owed.SelectMany(s => s.Parts)
            .GroupBy(p => p.Percent)
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Minutes) / 60m);

        return owedHours.Keys.Union(paidHours.Keys).Order()
            .Select(percent =>
            {
                decimal o = owedHours.GetValueOrDefault(percent), p = paidHours.GetValueOrDefault(percent);
                return new ComparisonLine(percent, o, p, o * agreedRate * percent / 100, p * paidRate * percent / 100);
            })
            .ToList();
    }

    /// <summary>A message to payroll, in Hebrew, with every line that differs.</summary>
    public static string Letter(DateOnly month, IEnumerable<ComparisonLine> lines, decimal agreedRate, decimal paidRate)
    {
        var all = lines.ToList();
        List<string> text =
        [
            "שלום,",
            $"בדקתי את תלוש השכר של {month:MM/yyyy} מול השעות שעבדתי, ונראה שחסרים בו כ-{all.Sum(l => l.MissingMoney):N2} ש\"ח ברוטו.",
        ];
        if (paidRate != agreedRate) text.Add($"שכר לשעה: סוכם {agreedRate:0.00} ש\"ח, בתלוש {paidRate:0.00} ש\"ח.");
        text.AddRange(all.Where(l => Math.Abs(l.OwedHours - l.PaidHours) > .05m)
            .Select(l => $"שעות {l.Percent}%: לפי הרישום שלי {l.OwedHours:0.##}, בתלוש {l.PaidHours:0.##}."));
        text.Add("אשמח לבדיקה ולתשובה. אפשר לקבל ממני את פירוט המשמרות.");
        text.Add("תודה");
        return string.Join('\n', text);
    }
}
