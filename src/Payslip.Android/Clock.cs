using System.Globalization;
using Android.Content;

namespace Payslip.Android;

/// <summary>
/// What the widget knows. Each tap is kept with its time until the app opens and saves it,
/// so the shift itself is always created by the same C# code as in the app.
/// </summary>
public class Clock(Context context)
{
    const string Format = "yyyy-MM-dd'T'HH:mm:ss";
    readonly ISharedPreferences saved = context.GetSharedPreferences("clock", FileCreationMode.Private)!;

    public DateTime? WorkingSince => Read("working");
    public DateTime? RestingSince => Read("resting");
    public bool English => saved.GetBoolean("english", false);
    public string[] Taps => saved.GetString("taps", "")!.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    public void Tap(string what, DateTime now)
    {
        DateTime? working = WorkingSince, resting = RestingSince;
        if (what == "shift") (working, resting) = (working is null ? now : null, null);
        else if (working is null) resting = resting is null ? now : null;
        else return;
        Write(working, resting, English, [.. Taps, $"{what} {now.ToString(Format, CultureInfo.InvariantCulture)}"]);
    }

    public void TapSaved() => Write(WorkingSince, RestingSince, English, Taps[1..]);

    public void Show(DateTime? working, DateTime? resting, bool english) => Write(working, resting, english, Taps);

    void Write(DateTime? working, DateTime? resting, bool english, string[] taps)
    {
        // Commit, not Apply: Android may stop the process right after a widget tap.
        saved.Edit()!
            .PutString("working", working?.ToString(Format, CultureInfo.InvariantCulture))!
            .PutString("resting", resting?.ToString(Format, CultureInfo.InvariantCulture))!
            .PutBoolean("english", english)!
            .PutString("taps", string.Join('\n', taps))!
            .Commit();
        Widget.Draw(context);
    }

    DateTime? Read(string name) => Parse(saved.GetString(name, null));

    public static DateTime? Parse(string? text) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;
}
