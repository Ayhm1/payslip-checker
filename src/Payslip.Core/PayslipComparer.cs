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

    /// <summary>
    /// Percents the shifts have and nobody typed from the payslip. They may be unpaid, or just not typed yet.
    /// When the typed hours already use up the gross, nothing is left to pay them, so they are surely unpaid.
    /// </summary>
    public static List<int> NotTyped(IReadOnlyCollection<ComparisonLine> lines, decimal paidRate, decimal gross) =>
        gross > 0 && gross - lines.Sum(l => l.PaidMoney) < paidRate / 2 ? []
            : lines.Where(l => l.OwedHours > .05m && l.PaidHours == 0).Select(l => l.Percent).ToList();

    /// <summary>A message to payroll, in Hebrew, with every line that differs. Its sums add up to the total. It only asks to check:
    /// with a law, a threat or a deadline in it, it would be a legal letter, and only lawyers may write those for others.</summary>
    public static string Letter(DateOnly month, IEnumerable<ComparisonLine> lines, decimal agreedRate, decimal paidRate)
    {
        var all = lines.ToList();
        decimal left = Math.Round(all.Sum(l => l.MissingMoney), 2);
        string Gap(decimal money)
        {
            money = Math.Round(money, 2);
            left -= money;
            return money < 0 ? $"בתלוש יש {-money:N2} ש\"ח יותר." : $"חסרים {money:N2} ש\"ח.";
        }
        static string Hours(decimal hours) => Math.Round(hours, 2) == 1 ? "שעה אחת" : $"{hours:0.##} שעות";
        // The names on payslips. 150% is paid for both, and the rest day is not Saturday for everyone.
        static string Name(int percent) => percent switch
        {
            100 => "שעות רגילות 100%",
            125 => "שעות נוספות 125%",
            150 => "שעות 150% (נוספות או מנוחה שבועית)",
            _ => $"שעות נוספות {percent}% (מנוחה שבועית)",
        };
        List<string> text =
        [
            "שלום,",
            $"בדקתי את תלוש השכר של {month:MM/yyyy} מול השעות שעבדתי, ונראה שחסרים בו {left:N2} ש\"ח ברוטו. הפירוט:",
            "",
        ];
        if (paidRate != agreedRate)
            text.Add($"שכר לשעה: סוכם על {agreedRate:0.00} ש\"ח, בתלוש {paidRate:0.00} ש\"ח. ההפרש על השעות שבתלוש: {Gap(all.Sum(l => l.PaidHours * l.Percent / 100) * (agreedRate - paidRate))}");
        foreach (var l in all.Where(l => Math.Abs(l.OwedHours - l.PaidHours) > .05m))
            text.Add($"{Name(l.Percent)}: לפי הרישום שלי {Hours(l.OwedHours)}, בתלוש {(l.PaidHours == 0 ? "לא מצאתי שעות כאלה" : Hours(l.PaidHours))}. {Gap((l.OwedHours - l.PaidHours) * agreedRate * l.Percent / 100)}");
        if (left != 0) text.Add($"הפרשי עיגול: {Gap(left)}");
        text.Add("");
        text.Add("אשמח לבדיקה ולתשובה. אם צריך, אשלח את פירוט המשמרות.");
        text.Add("תודה");
        return string.Join('\n', text);
    }
}
