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

    public static PayslipReading Read(IReadOnlyList<string> text, decimal agreedRate)
    {
        var lines = text.Select(Forward).ToList();
        var month = FindMonth(lines);
        // Paid days off are not worked hours. Counting them would hide missing ones. Corrections belong to another month.
        var options = lines.Where(l => month is null || Months(l) is not { Count: > 0 } other || other.Contains(month.Value)).Select(l => DayOffPattern().Match(l) is { Success: true } off ? l[..off.Index] : l)
            // Two tables side by side come out as one line, so every "words, then numbers" part is read by itself first.
            .SelectMany(l => PartPattern().Split(l).Select(PayLines).Where(p => p.Count > 0).ToList() is { Count: > 0 } parts ? parts : [PayLines(l)])
            .Where(l => l.Count > 0).Take(100).ToList();

        // 1 x 120 = 120 is true of any sum, so it says nothing about the rate.
        var telling = options.Select(l => l.Where(p => p.Percent is not null || Math.Abs(p.Hours) != 1).ToList()).ToList();
        // The base rate is the number that explains the most lines. On a tie, the one closest to the agreed rate.
        decimal? rate = telling.SelectMany(l => l).Select(p => p.Rate).Prepend(agreedRate).Distinct()
            .Where(r => r is >= 20 and <= 500).Take(200)
            .Select(r => (Rate: r, Lines: telling.Count(l => l.Any(p => Match(p, r) is not null))))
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
        foreach (int p in hours.Keys) hours[p] = Math.Max(0, hours[p]);

        decimal? gross = Amount(lines, false, "סהכ תשלומים", "ברוטו");
        decimal?[] taken = [Amount(lines, true, "מס הכנסה"), Amount(lines, true, "ביטוח לאומי", "בטוח לאומי"),
            Amount(lines, true, "מס בריאות", "דמי בריאות", "ביטוח בריאות"), Amount(lines, true, "פנסיה", "תגמולי עובד", "תגמולים", "קצבה")];
        // Some payslips print every deduction with a minus. Where the others have none, a minus is money given back.
        if (taken.All(t => t is null or < 0)) taken = [.. taken.Select(t => -t)];
        taken = [.. taken.Select(t => t < 0 || t > gross / 2 ? null : t)];

        return new PayslipReading(rate, hours, month, gross, Amount(lines, false, "נטו לתשלום", "נטו"), taken[0], taken[1], taken[2], taken[3]);
    }

    /// <summary>Some files keep Hebrew backwards: a whole line, or each word group in its place.</summary>
    static string Forward(string line)
    {
        line = string.Join(' ', line.Replace("\"", "").Replace("״", "").Replace("'", "").Replace("׳", "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (!BackwardsPattern().IsMatch(line)) return line;
        return char.IsDigit(line[0]) && !char.IsDigit(line[^1])
            ? LatinPattern().Replace(Reverse(line), m => Reverse(m.Value))
            : HebrewPattern().Replace(line, m => Reverse(m.Value));
    }

    static int? Match(PayLine line, decimal baseRate)
    {
        foreach (int p in Percents)
            // 21 days of meals at 22.60 look like 22.60 hours at 25% of 84, so an extra must have its percent written on it.
            if ((line.Percent is null ? p >= 100 : line.Percent == p) && Math.Abs(line.Rate - baseRate * p / 100) <= .02m)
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
        // No payslip has so many in one line, and trying every three of them would freeze the app.
        if (numbers.Count > 24) return found;
        for (int h = 0; h < numbers.Count; h++)
            for (int r = 0; r < numbers.Count; r++)
                for (int a = 0; a < numbers.Count; a++)
                {
                    if (h == r || r == a || h == a || Math.Abs(numbers[h]) is 0 or > 400 || numbers[r] <= 1) continue;
                    // Hours taken back carry a minus on the sum, and often on the hours too.
                    decimal amount = numbers[a], signed = amount < 0 ? -Math.Abs(numbers[h]) : numbers[h], product = signed * numbers[r];
                    if (Close(product, amount)) found.Add(new(signed, numbers[r], percent));
                    // Some payslips print the base rate next to the percent.
                    else if (percent is not null && Close(product * percent.Value / 100, amount))
                        found.Add(new(signed, numbers[r] * percent.Value / 100, percent));
                }
        return found;
    }

    static bool Close(decimal a, decimal b) => Math.Abs(a - b) <= Math.Max(.05m, Math.Abs(b) * .001m);

    /// <summary>The number that follows a name, up to the next name. Several numbers: see below which one is this month's.</summary>
    static decimal? Amount(IReadOnlyList<string> lines, bool deduction, params string[] names)
    {
        foreach (string name in names)
            foreach (string line in lines)
                foreach (Match m in Regex.Matches(line, $@"(?<![א-ת]){name}(?![א-ת])"))
                {
                    string before = PartPattern().Split(line[..(m.Index + name.Length)])[^1], after = line[(m.Index + name.Length)..];
                    if (NamePattern().Match(after) is { Success: true } next) after = after[..next.Index];
                    var parts = PartPattern().Split(AnyPercent().Replace(after, " "));
                    string words = before + (parts.FirstOrDefault(p => Money(p).Count > 0) ?? parts[0]);
                    // Employer payments, yearly totals and the sum that a tax is taken from are not this month's money.
                    if (OtherSumPattern().IsMatch(words) || deduction && BasePattern().IsMatch(words)) continue;
                    var money = parts.Select(Money).FirstOrDefault(p => p.Count > 0);
                    if (money is null)
                    {
                        // Money is printed with its agorot. A whole number counts only when it stands alone, and a small one is a code.
                        if (Numbers(after) is [>= 20 and var whole]) return whole;
                        continue;
                    }
                    // Nothing this month, even if there is a yearly total behind it.
                    if (money[0] == 0) return null;
                    if (!deduction) return Math.Abs(money[0]);
                    // A percent without its sign: 7,053.75 6.00 423.23
                    if (money.Count > 1) money.RemoveAll(n => Math.Abs(n) <= 10);
                    // The yearly total is never below the month, so a larger number in front is the sum the tax is taken from.
                    return money.Count > 1 && Math.Abs(money[0]) > Math.Abs(money[1]) ? money[1] : money.Count > 0 ? money[0] : null;
                }
        return null;
    }

    static List<decimal> Money(string text) => Numbers(text).Where(n => n.Scale > 0).ToList();

    /// <summary>The month next to the word for payslip or month. Without one, the only month on the page.</summary>
    static DateOnly? FindMonth(IReadOnlyList<string> lines)
    {
        foreach (string line in lines)
            if (TitlePattern().Match(line) is { Success: true } title && (Months(line[title.Index..]) is { Count: > 0 } named ? named : Months(line)) is [var first, ..]) return first;
        return lines.Where(l => !StartPattern().IsMatch(l)).SelectMany(Months).Distinct().ToList() is [var only] ? only : null;
    }

    static List<DateOnly> Months(string line) => MonthPattern().Matches(line).Select(m => new DateOnly(int.Parse(m.Groups["y"].Value, CultureInfo.InvariantCulture),
        m.Groups["m"].Success ? int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture) : Array.IndexOf(MonthNames, m.Groups["name"].Value) + 1, 1)).ToList();

    static readonly string[] MonthNames = ["ינואר", "פברואר", "מרץ", "אפריל", "מאי", "יוני", "יולי", "אוגוסט", "ספטמבר", "אוקטובר", "נובמבר", "דצמבר"];

    static List<decimal> Numbers(string line) => NumberPattern().Matches(line)
        .Select(m => decimal.Parse(m.Groups["n"].Value.Replace(",", ""), CultureInfo.InvariantCulture) * (m.Groups["minus"].Success ? -1 : 1)).ToList();

    static string Reverse(string s) => new(s.Reverse().ToArray());

    [GeneratedRegex(@"(?<![\d.,])(?<n>25|50|100|125|150|175|200)(?:\.0+)?\s*%|%\s*(?<n>25|50|100|125|150|175|200)(?![\d.,])")]
    private static partial Regex PercentPattern();

    // A paid holiday. Work on a holiday has a percent on its line and still counts.
    // Starts only at the first of several words, because trying each of them takes minutes on a line made for that.
    [GeneratedRegex(@"(?<!\S)(?<!(?<!\S)[א-ת.]+ )(?:[א-ת.]+ )*?[א-ת]*(?:חופש|מחלה|הבראה|נסיעות|מילואים|החזר|הפרש(?!ה|ו)|(?<![א-ת])חגי?ם?(?![א-ת])(?!.*%)(?<!%.*))")]
    private static partial Regex DayOffPattern();

    [GeneratedRegex(@"(?<=\d-?) (?=[א-ת])")]
    private static partial Regex PartPattern();

    // Where the money of one name ends and the next name starts.
    [GeneratedRegex("הכנסה|לאומי|בריאות|פנסיה|תגמול|קצבה|נטו|ברוטו|סהכ|דמי")]
    private static partial Regex NamePattern();

    [GeneratedRegex("מעסיק|מעביד|מצטבר|ברוטו ?(?:ל(?!תשלום)|מס|ב)")]
    private static partial Regex OtherSumPattern();

    [GeneratedRegex("ברוטו|שכר|חייב|מבוטח|בסיס|שולי|זיכוי|פטור|תיק")]
    private static partial Regex BasePattern();

    [GeneratedRegex("תלוש|חודש|משכורת")]
    private static partial Regex TitlePattern();

    // The first day at work, the date of birth and the day of printing.
    [GeneratedRegex("ותק|מתאריך|תחיל|לידה|הדפס")]
    private static partial Regex StartPattern();

    [GeneratedRegex("הסנכה|ימואל|תואירב|היסנפ|לומגת|הבצק|וטנ|וטורב|םולשת|ימולשת|תועש|דוסי|תפסות|שפוח|הלחמ|תועיסנ|הארבה|שולת|שדוח|(?<![א-ת])(?:גח|םיגח)(?![א-ת])")]
    private static partial Regex BackwardsPattern();

    [GeneratedRegex(@"[^\sא-ת]+")]
    private static partial Regex LatinPattern();

    [GeneratedRegex("[א-ת]+(?:[ .-]+[א-ת]+)*")]
    private static partial Regex HebrewPattern();

    [GeneratedRegex(@"[\d.]+%|%[\d.]+")]
    private static partial Regex AnyPercent();

    // A date, a time and a number with too many digits are not money. A minus can stand on either side.
    [GeneratedRegex(@"(?<![\d.,/:])(?<!\d-)(?:(?<=(?:^| )-)(?<minus>))?(?<n>(?:\d{1,3}(?:,\d{3}){1,2}|\d{1,6})(?:\.\d{1,4})?)(?![.,]?\d|[/:]|-\d)(?:(?<minus>-)(?=\s|$))?")]
    private static partial Regex NumberPattern();

    [GeneratedRegex(@"(?:(?<![\d/.])(?<m>0?[1-9]|1[0-2])[/.]|(?<name>ינואר|פברואר|מרץ|אפריל|מאי|יוני|יולי|אוגוסט|ספטמבר|אוקטובר|נובמבר|דצמבר)[ ,-]*)(?<y>20\d\d)(?!\d)")]
    private static partial Regex MonthPattern();
}
