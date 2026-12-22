using System.Globalization;
using System.Text.RegularExpressions;

namespace Payslip.Core;

/// <summary>What was found in the text of a payslip. Null means not found.</summary>
public record PayslipReading(
    decimal? Rate, IReadOnlyDictionary<int, decimal> Hours, DateOnly? Month,
    decimal? Gross, decimal? Net, decimal? IncomeTax, decimal? NationalInsurance, decimal? Health, decimal? Pension);

/// <summary>
/// Reads a Hebrew payslip without knowing its layout. A line of hours is trusted only when its numbers
/// multiply correctly (hours x rate = amount), so a misread digit is dropped instead of believed.
/// </summary>
public static partial class PayslipReader
{
    record PayLine(decimal Hours, decimal Rate, int? Percent);

    // 25 and 50 are payslips that pay every hour at 100% and add the extra on its own line.
    static readonly int[] Percents = [100, 125, 150, 175, 200, 25, 50];

    public static PayslipReading Read(IReadOnlyList<string> lines, decimal agreedRate)
    {
        // Paid days off are not worked hours. Counting them would hide missing ones.
        var options = lines.Where(l => !Has(l, "חופש", "מחלה", "הבראה", "נסיעות") && !HolidayPattern().IsMatch(l)).Select(PayLines).Where(l => l.Count > 0).ToList();

        // The base rate is the number that explains the most lines. On a tie, the one closest to the agreed rate.
        decimal? rate = options.SelectMany(l => l).Select(p => p.Rate).Append(agreedRate).Distinct()
            .Where(r => r is >= 20 and <= 500)
            .Select(r => (Rate: r, Lines: options.Count(l => l.Any(p => Match(p, r) is not null))))
            .Where(r => r.Lines > 0)
            .OrderByDescending(r => r.Lines).ThenBy(r => Math.Abs(r.Rate - agreedRate))
            .Select(r => (decimal?)r.Rate).FirstOrDefault();

        var hours = new Dictionary<int, decimal>();
        foreach (var line in options)
        {
            // Without a label, normal hours are likelier than overtime.
            var found = line.Where(p => rate is { } r && Match(p, r) is not null).MinBy(p => Match(p, rate!.Value) == 100 ? 0 : 1);
            if (found is null || Match(found, rate!.Value) is not { } percent) continue;
            if (percent < 100)
            {
                percent += 100;
                hours[100] = hours.GetValueOrDefault(100) - found.Hours;
            }
            hours[percent] = hours.GetValueOrDefault(percent) + found.Hours;
        }
        if (hours.GetValueOrDefault(100) < 0) hours[100] = 0;

        // The sum that a tax is taken from often stands above the tax itself, with the same words.
        var totals = lines.Where(l => !Has(l, "ברוטו למס", "ברוטו לקצבה", "ברוטו לבטוח", "ברוטו לביטוח")).ToList();
        var taken = lines.Where(l => !Has(l, "ברוטו", "שכר", "חייב", "מבוטח", "בסיס")).ToList();
        decimal? gross = Amount(totals, "סהכ תשלומים", "ברוטו");
        decimal? Taken(params string[] names) => Amount(taken, names) is { } a && (gross is null || a <= gross / 2) ? a : null;

        return new PayslipReading(rate, hours, FindMonth(lines), gross, Amount(totals, "נטו לתשלום", "נטו"),
            Taken("מס הכנסה"), Taken("ביטוח לאומי", "בטוח לאומי"), Taken("מס בריאות", "דמי בריאות", "ביטוח בריאות"),
            Taken("פנסיה", "תגמולי עובד", "תגמולים", "קצבה"));
    }

    static bool Has(string line, params string[] words) => words.Any(w => line.Contains(w) || line.Contains(Reverse(w)));

    static int? Match(PayLine line, decimal baseRate)
    {
        foreach (int p in Percents)
            if ((line.Percent is null || line.Percent == p) && Math.Abs(line.Rate - baseRate * p / 100) <= .02m)
                return p;
        return null;
    }

    /// <summary>Every way to read a line as hours x rate = amount.</summary>
    static List<PayLine> PayLines(string line)
    {
        var percentText = PercentPattern().Match(line);
        int? percent = percentText.Success ? int.Parse(percentText.Groups["n"].Value, CultureInfo.InvariantCulture) : null;
        var numbers = Numbers(PercentPattern().Replace(line, " "));
        var found = new List<PayLine>();
        for (int h = 0; h < numbers.Count; h++)
            for (int r = 0; r < numbers.Count; r++)
                for (int a = 0; a < numbers.Count; a++)
                {
                    if (h == r || r == a || h == a || numbers[h] is <= 0 or > 400 || numbers[r] <= 1) continue;
                    decimal product = numbers[h] * numbers[r];
                    if (Close(product, numbers[a])) found.Add(new(numbers[h], numbers[r], percent));
                    // Some payslips print the base rate next to the percent.
                    else if (percent is not null && Close(product * percent.Value / 100, numbers[a]))
                        found.Add(new(numbers[h], numbers[r] * percent.Value / 100, percent));
                }
        return found;
    }

    static bool Close(decimal a, decimal b) => Math.Abs(a - b) <= Math.Max(.05m, b * .001m);

    static decimal? Amount(IReadOnlyList<string> lines, params string[] names)
    {
        foreach (string name in names)
            foreach (string raw in lines)
            {
                string line = raw.Replace("\"", "").Replace("״", "").Replace("'", "").Replace("׳", "");
                if (!line.Contains(name) && !line.Contains(Reverse(name))) continue;
                // Employer payments and yearly totals are not taken from this month's pay.
                if (Has(line, "מעסיק", "מעביד", "מצטבר")) continue;
                var amounts = Numbers(AnyPercent().Replace(line, " ")).Where(n => n > 0).ToList();
                // Money is printed with its agorot, so 364.63 beats a stray 7.
                if (amounts.Count > 0) return amounts.Find(n => n.Scale > 0) is > 0 and var money ? money : amounts[0];
            }
        return null;
    }

    static DateOnly? FindMonth(IReadOnlyList<string> lines)
    {
        foreach (string line in lines)
            if (MonthPattern().Match(line) is { Success: true } m)
                return new DateOnly(int.Parse(m.Groups["y"].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture), 1);
        return null;
    }

    static List<decimal> Numbers(string line) => NumberPattern().Matches(line)
        .Select(m => decimal.Parse(m.Value.Replace(",", ""), CultureInfo.InvariantCulture)).ToList();

    static string Reverse(string s) => new(s.Reverse().ToArray());

    [GeneratedRegex(@"(?<![\d.,])(?<n>25|50|100|125|150|175|200)(?:\.0+)?\s*%|%\s*(?<n>25|50|100|125|150|175|200)(?![\d.,])")]
    private static partial Regex PercentPattern();

    // A paid holiday. Work on a holiday has a percent on its line and still counts.
    [GeneratedRegex(@"(?<!\w)(?:חג|גח|חגים|םיגח)(?!\w)(?!.*%)(?<!%.*)")]
    private static partial Regex HolidayPattern();

    [GeneratedRegex(@"[\d.]+%|%[\d.]+")]
    private static partial Regex AnyPercent();

    [GeneratedRegex(@"(?<![\d./:-])(?:\d{1,3}(?:,\d{3})+|\d{1,6})(?:\.\d{1,3})?(?![\d/:])")]
    private static partial Regex NumberPattern();

    [GeneratedRegex(@"(?<![\d/.])(?<m>0?[1-9]|1[0-2])[/.](?<y>20\d\d)(?!\d)")]
    private static partial Regex MonthPattern();
}
