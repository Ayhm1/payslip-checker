using System.Globalization;
using System.Text.RegularExpressions;

namespace Payslip.Tests;

/// <summary>Reads the colors from the files that the app and the widget use, and checks that they can be told from what is behind them, by day and at night. The limits are WCAG's: 4.5 for words, 3 for shapes.</summary>
public class ColorTests
{
    static readonly Dictionary<string, string>[] App = Themes(Regex.Matches(Source("Payslip.App/wwwroot/css/app.css"), @":root\s*{([^}]*)}").Select(m => m.Value), @"--([\w-]+):\s*#(\w+)");
    static readonly Dictionary<string, string>[] Widget = Themes(new[] { "values", "values-night" }.Select(f => Source($"Payslip.Android/Resources/{f}/values.xml")), @"<color name=""(\w+)"">#(\w+)");

    static string Source(string path) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "../../../../../src", path));

    /// <summary>Light, then dark. The dark one only names the colors that change.</summary>
    static Dictionary<string, string>[] Themes(IEnumerable<string> blocks, string color)
    {
        var all = blocks.Select(b => Regex.Matches(b, color).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value)).ToArray();
        return [all[0], new(all[0].Concat(all[1]).GroupBy(c => c.Key).Select(g => g.Last()))];
    }

    /// <summary>How much light the color gives, from 0 to 1.</summary>
    static double Light(string hex)
    {
        // "fff" is short for "ffffff", and Android writes how solid the color is before the last six.
        hex = hex.Length == 3 ? string.Concat(hex.Select(c => $"{c}{c}")) : hex[^6..];
        double Part(int at)
        {
            double v = int.Parse(hex.AsSpan(at, 2), NumberStyles.HexNumber) / 255.0;
            return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
        }
        return .2126 * Part(0) + .7152 * Part(2) + .0722 * Part(4);
    }

    static double Contrast(string a, string b) => (Math.Max(Light(a), Light(b)) + .05) / (Math.Min(Light(a), Light(b)) + .05);

    static void Check(Dictionary<string, string>[] themes, double least, string color, string behind)
    {
        foreach (var t in themes)
            foreach (string b in behind.Split(' '))
                Assert.True(Contrast(t[color], t[b]) >= least, $"{color} on {b}, {(t == themes[0] ? "light" : "dark")}: {Contrast(t[color], t[b]):0.00}");
    }

    [Theory]
    [InlineData("ink", "page card sunk work-soft rest-soft good-soft bad-soft")]
    [InlineData("muted", "page card sunk good-soft bad-soft")]
    [InlineData("on-work", "work work-press")]
    [InlineData("on-night", "night rest bad")]
    [InlineData("rest", "page card rest-soft")]
    [InlineData("good", "card good-soft")]
    [InlineData("bad", "page card sunk bad-soft")]
    [InlineData("undo", "ink")]
    public void Words(string color, string behind) => Check(App, 4.5, color, behind);

    [Theory]
    [InlineData("edge", "page card")]
    [InlineData("work-line", "page card sunk work-soft")]
    [InlineData("night", "card")]
    [InlineData("rest", "ring sunk")]
    [InlineData("extra", "ring card sunk")]
    [InlineData("high", "ring card sunk")]
    public void Shapes(string color, string behind) => Check(App, 3, color, behind);

    [Theory]
    [InlineData("ink", "card")]
    [InlineData("muted", "card")]
    [InlineData("on_work", "work")]
    [InlineData("work", "dial")]
    [InlineData("on_dial", "dial")]
    [InlineData("rest", "rest_soft")]
    public void WidgetWords(string color, string behind) => Check(Widget, 4.5, color, behind);

    /// <summary>125% and 150% once looked the same at night.</summary>
    [Fact]
    public void BetterPaidHoursAreDarker() => Assert.All(App, t =>
    {
        Assert.True((Light(t["work"]) + .05) / (Light(t["extra"]) + .05) > 1.3);
        Assert.True((Light(t["extra"]) + .05) / (Light(t["high"]) + .05) > 1.3);
    });
}
