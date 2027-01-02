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
    /// <summary>The page works on another thread than the widget. Without it, a tap made while another is taken off the list is lost.</summary>
    static readonly Lock gate = new();
    readonly ISharedPreferences saved = context.GetSharedPreferences("clock", FileCreationMode.Private)!;

    public DateTime? WorkingSince => Read("working");
    public DateTime? RestingSince => Read("resting");
    public bool English => saved.GetBoolean("english", false);
    /// <summary>The last saved shift, in words, so the widget shows that a tap was really kept.</summary>
    public string Last => saved.GetString("last", "")!;
    public string[] Taps => saved.GetString("taps", "")!.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Does what the tap means. The widget itself shows what was saved, or why it was not.</summary>
    public void Tap(string what, DateTime now)
    {
        using var alone = gate.EnterScope();
        // The second half of a double tap would undo what the first one did.
        if (Taps.LastOrDefault() is { } before && before.StartsWith(what + " ") && (now - Parse(before[(what.Length + 1)..])!.Value).Duration() < TimeSpan.FromSeconds(3)) return;

        DateTime? working = WorkingSince, resting = RestingSince;
        string last = Last;
        if (what == "shift" && working is { } start)
        {
            var state = State() ?? new AppState();
            state.WorkingSince = start;
            // The same rules as in the app, so it never says "saved" about a shift that the app will leave out.
            last = state.AddTaps([now]) switch
            {
                Tapped.Saved => Text($"تسجل {start:d/M}: {start:HH:mm} لـ {now:HH:mm}", $"Saved {start:d/M}: {start:HH:mm} to {now:HH:mm}"),
                Tapped.TooLong => Text("ما تسجل، أكتر من 24 ساعة\nافتح التطبيق", "Not saved, over 24 hours\nOpen the app"),
                Tapped.Overlaps => Text("ما تسجل، في وردية بنفس الوقت\nافتح التطبيق", "Not saved, another shift is there\nOpen the app"),
                _ => Text("ما تسجل، أقل من دقيقة", "Not saved, under a minute"),
            };
        }
        else if (what == "rest" && working is null && resting is { } rest)
        {
            long minutes = now.Ticks / TimeSpan.TicksPerMinute - rest.Ticks / TimeSpan.TicksPerMinute;
            last = minutes > 0 ? Text($"تسجلت العطلة: {minutes / 60}:{minutes % 60:00}", $"Rest saved: {minutes / 60}:{minutes % 60:00}") : Text("ما تسجل، أقل من دقيقة", "Not saved, under a minute");
        }

        if (what == "shift") (working, resting) = (working is null ? now : null, null);
        else if (working is null) resting = resting is null ? now : null;
        else return;
        Write(working, resting, English, last, [.. Taps, $"{what} {now.ToString(Format, CultureInfo.InvariantCulture)}"]);
    }

    public void TapSaved()
    {
        using var alone = gate.EnterScope();
        Write(WorkingSince, RestingSince, English, Last, Taps[1..]);
    }

    public string Text(string arabic, string english) => English ? english : arabic;

    public void Show(DateTime? working, DateTime? resting, bool english, string last)
    {
        using var alone = gate.EnterScope();
        Write(working, resting, english, last, Taps);
    }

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
            var state = JsonSerializer.Deserialize(File.ReadAllText(StateFile(context)), StateJson.Default.AppState);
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
