namespace Payslip.Core;

/// <summary>Counted words in Arabic: one and two have their own form, 3 to 10 take the plural, and from 11 on the singular again.</summary>
public static class Arabic
{
    public static string Break(int minutes) => "استراحة " + Count(minutes, "دقيقة", "دقيقتين", "دقايق", "دقيقة");
    public static string Shifts(int n) => Count(n, "وردية وحدة", "ورديتين", "ورديات", "وردية");
    public static string Days(int n) => Count(n, "يوم واحد", "يومين", "أيام", "يوم");

    /// <summary>8:30 is "8:30 ساعات" and 12:30 is "12:30 ساعة".</summary>
    public static string Hours(int minutes) => $"{minutes / 60}:{minutes % 60:00} {(Few(minutes / 60) ? "ساعات" : "ساعة")}";

    static bool Few(int n) => n % 100 is >= 3 and <= 10;

    static string Count(int n, string one, string two, string few, string many) =>
        n switch { 1 => one, 2 => two, _ => $"{n} {(Few(n) ? few : many)}" };
}
