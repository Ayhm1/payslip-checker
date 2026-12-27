using System.Globalization;
using System.Text.Json;
using Android.Content;
using Payslip.Core;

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
    /// <summary>The last saved shift, in words, so the widget shows that a tap was really kept.</summary>
    public string Last => saved.GetString("last", "")!;
    public string[] Taps => saved.GetString("taps", "")!.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Does what the tap means, and returns what to tell about it.</summary>
    public string? Tap(string what, DateTime now)
    {
        DateTime? working = WorkingSince, resting = RestingSince;
        string last = Last, said = "";
        if (what == "shift" && working is { } start)
        {
            // The app saves whole minutes, so a shift that ends in its first minute is not saved.
            bool tooShort = now - start < TimeSpan.FromMinutes(1) && now.Minute == start.Minute;
            said = tooShort ? Text("أقل من دقيقة، ما تسجل إشي", "Under a minute, nothing saved") : Text($"تسجلت الوردية من {start:HH:mm} لـ {now:HH:mm}", $"Shift saved, {start:HH:mm} to {now:HH:mm}");
            if (!tooShort) last = said;
        }
        else if (what == "shift") said = Text($"بلش اليوم {now:HH:mm}", $"Day started {now:HH:mm}");
        else said = resting is null ? Text($"بلشت العطلة {now:HH:mm}", $"Rest started {now:HH:mm}") : Text($"خلصت العطلة {now:HH:mm}", $"Rest ended {now:HH:mm}");

        if (what == "shift") (working, resting) = (working is null ? now : null, null);
        else if (working is null) resting = resting is null ? now : null;
        else return null;
        Write(working, resting, English, last, [.. Taps, $"{what} {now.ToString(Format, CultureInfo.InvariantCulture)}"]);
        return said;
    }

    public void TapSaved() => Write(WorkingSince, RestingSince, English, Last, Taps[1..]);

    public string Text(string arabic, string english) => English ? english : arabic;

    public void Show(DateTime? working, DateTime? resting, bool english, string last) => Write(working, resting, english, last, Taps);

    void Write(DateTime? working, DateTime? resting, bool english, string last, string[] taps)
    {
        // Commit, not Apply: Android may stop the process right after a widget tap.
        saved.Edit()!
            .PutString("working", working?.ToString(Format, CultureInfo.InvariantCulture))!
            .PutString("resting", resting?.ToString(Format, CultureInfo.InvariantCulture))!
            .PutBoolean("english", english)!
            .PutString("last", last)!
            .PutString("taps", string.Join('\n', taps))!
            .Commit();
        Widget.Draw(context);
    }

    public static string StateFile(Context context) => Path.Combine(context.FilesDir!.AbsolutePath, "state.json");

    /// <summary>The app's saved days, with the taps it has not seen yet. Null when there are none to read: the widget works without them.</summary>
    public AppState? State()
    {
        try
        {
            if (!File.Exists(StateFile(context))) return null;
            var state = JsonSerializer.Deserialize<AppState>(File.ReadAllText(StateFile(context)));
            state?.AddTaps(Taps.Where(t => t.StartsWith("shift ")).Select(t => Parse(t["shift ".Length..])!.Value));
            return state;
        }
        catch (Exception e)
        {
            global::Android.Util.Log.Warn("Payslip", e.ToString());
            return null;
        }
    }

    DateTime? Read(string name) => Parse(saved.GetString(name, null));

    public static DateTime? Parse(string? text) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;
}
