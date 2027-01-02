using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;
using Payslip.Core;

namespace Payslip.Android;

/// <summary>The home screen widget: start or end the day, start or end the rest. It counts without opening the app.</summary>
[BroadcastReceiver(Name = "com.ayhm1.payslip.Widget", Label = "@string/app_name", Exported = false)]
[IntentFilter([AppWidgetManager.ActionAppwidgetUpdate, Intent.ActionTimeChanged, Intent.ActionTimezoneChanged])]
[MetaData(AppWidgetManager.MetaDataAppwidgetProvider, Resource = "@xml/widget")]
public class Widget : AppWidgetProvider
{
    const string Prefix = "com.ayhm1.payslip.TAP_";

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null) return;
        if (intent?.Action?.StartsWith(Prefix) == true) new Clock(context).Tap(intent.Action[Prefix.Length..], DateTime.Now);
        // The running clock was drawn with the old time.
        else if (intent?.Action is Intent.ActionTimeChanged or Intent.ActionTimezoneChanged) Draw(context);
        else base.OnReceive(context, intent);
    }

    public override void OnUpdate(Context? context, AppWidgetManager? manager, int[]? ids) => Draw(context!);

    public static void Draw(Context context) => AppWidgetManager.GetInstance(context)!.UpdateAppWidget(Component(context), View(context));

    /// <summary>From Android 12 the launcher picks the layout that fits the widget's size. An older one always gets the same.</summary>
    public static RemoteViews View(Context context)
    {
        var clock = new Clock(context);
        var words = Words(clock, DateTime.Now);
        if (!OperatingSystem.IsAndroidVersionAtLeast(31)) return View(context, clock, words, Resource.Layout.widget);

        float grow = Grow(context);
        float Width(string text, float size)
        {
            using var paint = new Paint { TextSize = size * grow };
            return paint.MeasureText(text);
        }
        bool working = clock.WorkingSince is not null;
        string number = words.Number != "" ? words.Number : working || clock.RestingSince is not null ? "00:00:00" : "";
        // A text that stands alone may take three lines.
        float Widest(Said s, float digits) => number == "" ? Width(s.Label, 13) / 1.5f : Math.Max(Width(number, digits), Math.Max(Width(s.Label, 13), Width(s.Detail, 13)));

        var brief = words with { Label = words.BriefLabel, Detail = words.BriefDetail };
        float lines = 8 + (1.6f * 13 + 1.2f * 26) * grow;
        // While working there is no rest button to make room for.
        float all = Widest(words, 26) + (working ? 106 : 172);
        // Plain numbers as keys: two SizeF of one size are different here and the same to Android, which then fails.
        var sizes = new Dictionary<(float Width, float Height), RemoteViews>();
        foreach (int circle in (int[])[50, 60, 72]) sizes[(circle, circle)] = View(context, clock, words, Resource.Layout.widget_small, circle);
        // From the narrowest: no room for the rest button, then all of it smaller and shorter, then everything. Android takes 16 at most.
        foreach (var (width, said, circle, digits) in new[] { (Width(number, 26) + 106, brief with { Rest = false }, 70, 26), (working ? all : Widest(brief, 24) + 150, brief, 58, 24), (all, words, 70, 26) })
        {
            float wide = Math.Max(180, width), tall = Math.Max(said.Rest ? wide : 180, Width(number, 34) + 20);
            sizes[(wide, lines)] = View(context, clock, said with { Detail = "" }, Resource.Layout.widget, (int)lines - 8, digits);
            sizes[(wide, Math.Max(78, lines + 1.6f * 13 * grow))] = View(context, clock, said, Resource.Layout.widget, circle, digits);
            sizes[(tall, 86 + (3.2f * 14 + 1.2f * 34) * grow)] = View(context, clock, words with { More = "" }, Resource.Layout.widget_tall, 62);
            sizes[(tall, 102 + (4.3f * 14 + 1.2f * 34) * grow)] = View(context, clock, words, Resource.Layout.widget_tall);
        }
        return new RemoteViews(sizes.ToDictionary(s => new SizeF(s.Key.Width, s.Key.Height), s => s.Value));
    }

    /// <summary>How much bigger the texts are than in the layout. The phone's text size counts only up to here, because beyond it the row cuts them.</summary>
    static float Grow(Context context) =>
        Math.Min(1.15f, TypedValue.ApplyDimension(ComplexUnitType.Sp, 13, context.Resources!.DisplayMetrics) / context.Resources.DisplayMetrics!.Density / 13);

    /// <summary>What the widget says: what the big number is, the number unless a clock is running, a detail, and one more line where there is room.</summary>
    record struct Said(string Label, string Number, string Detail, string More)
    {
        /// <summary>The same, shorter, for a widget of three or four narrow cells.</summary>
        public string BriefLabel { get; init; } = Label;
        public string BriefDetail { get; init; } = Detail;
        public bool Rest { get; init; } = true;
    }

    static Said Words(Clock clock, DateTime now)
    {
        var state = clock.State();
        string money = "", hours = "", counted = "", overtime = "";
        try
        {
            if (state?.MonthSoFar(now) is { Minutes: > 0 } sum)
            {
                hours = $"{sum.Minutes / 60}:{sum.Minutes % 60:00}";
                counted = clock.Text(Arabic.Hours(sum.Minutes), $"{hours} hours");
                if (!state.HideWidgetMoney && sum.Money > 0) money = $"₪{sum.Money:N0}";
            }
            if (clock.WorkingSince is { } start && state?.OvertimeFrom(start) is { } from)
                overtime = from <= now ? clock.Text("هلأ إضافي", "Overtime now") : clock.Text("الإضافي من", "Overtime from") + $" {from:HH:mm}";
        }
        catch (ArgumentException e)
        {
            // Days that cannot all be true. The buttons still work.
            Log.Warn("Payslip", e.ToString());
        }
        // The mark keeps the ₪ on the same side of the number as when the number stands alone.
        string month = clock.Text("هالشهر", "This month"), sofar = money != "" ? $"{month} \u200E{money}" : hours != "" ? $"{month} {counted}" : "";

        if (clock.WorkingSince is { } work)
        {
            // The app asks the same after 14 hours, but only when the day ends.
            bool forgotten = now - work > TimeSpan.FromHours(14);
            return new(clock.Text("بالشغل من", "Working since") + (forgotten ? $" {Day(clock, work)}" : "") + $" {work:HH:mm}", "", forgotten ? clock.Text("نسيت العدّاد شغال؟", "Clock left running?") : overtime, sofar);
        }
        if (clock.RestingSince is { } rest)
        {
            var full = rest.AddHours(LaborRules.RestHours);
            string done = clock.Text("كمّلت 36 ساعة", "36 hours reached");
            return new(clock.Text("بالعطلة من", "Resting since") + $" {Day(clock, rest)} {rest:HH:mm}", "",
                now - rest > TimeSpan.FromDays(7) ? clock.Text("نسيت العدّاد شغال؟", "Clock left running?") : full <= now ? done : clock.Text("بتكمل 36 ساعة", "36 hours by") + $" {Day(clock, full)} {full:HH:mm}", sofar)
            {
                BriefLabel = clock.Text("بالعطلة", "Resting"),
                BriefDetail = full <= now ? done : clock.Text("لحد", "until") + $" {Day(clock, full)} {full:HH:mm}",
            };
        }
        // Two lines mean that a shift was not saved and the app has to be opened, so nothing stands beside them.
        if (clock.Last.Contains('\n')) return new(clock.Last, "", "", "");
        string last = Question(clock, state, now) ?? clock.Last;
        if (hours == "") return new(last != "" ? last : clock.Text("اكبس لما تبلش شغل", "Tap when you start work"), "", "", "");
        string brief = last.Split(':', '،', ',')[0];
        return money != "" ? new(clock.Text("هالشهر قبل الضريبة", "This month before tax"), money, last, counted) { BriefLabel = clock.Text("هالشهر قبل الضريبة", "This month"), BriefDetail = brief }
            : new(clock.Text("ساعات هالشهر", "Hours this month"), hours, last, "") { BriefDetail = brief };
    }

    /// <summary>What the app asks under its clock, in place of the last shift. Not in the hour after a shift, when people look whether it was saved.</summary>
    static string? Question(Clock clock, AppState? state, DateTime now)
    {
        if (state is null || state.Entries.Any(e => !e.IsDayOff && e.ToShift().End is var end && end <= now && now - end < TimeSpan.FromHours(1))) return null;
        return state.ForgottenDays(now) is [var day, ..] days
            ? days.Count == 1 ? $"{Day(clock, day.ToDateTime(default))} {day:d/M} " + clock.Text("مش مسجل", "is not saved") : clock.Text($"{Arabic.Days(days.Count)} مش مسجلين", $"{days.Count} days are not saved")
            : state.PayslipDue(DateOnly.FromDateTime(now)) is null ? null : clock.Text("وصلت القسيمة؟", "Did the payslip come?");
    }

    static string Day(Clock clock, DateTime t) => clock.Text(ArabicDays[(int)t.DayOfWeek], $"{t:ddd}");
    static readonly string[] ArabicDays = ["الأحد", "الاثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت"];

    /// <summary>A circle of another size than in the layout needs Android 12.</summary>
    static RemoteViews View(Context context, Clock clock, Said said, int layout, int size = 0, float digits = 26)
    {
        bool working = clock.WorkingSince is not null, resting = clock.RestingSince is not null, small = layout == Resource.Layout.widget_small;
        var since = clock.WorkingSince ?? clock.RestingSince;
        var view = new RemoteViews(context.PackageName, layout);
        void Write(int id, string text)
        {
            view.SetTextViewText(id, text);
            view.SetViewVisibility(id, text == "" ? ViewStates.Gone : ViewStates.Visible);
        }

        view.SetInt(global::Android.Resource.Id.Background, "setLayoutDirection", (int)(clock.English ? global::Android.Views.LayoutDirection.Ltr : global::Android.Views.LayoutDirection.Rtl));
        Write(Resource.Id.label, said.Label);
        Write(Resource.Id.number, said.Number);
        Write(Resource.Id.detail, said.Detail);
        Write(Resource.Id.more, said.More);
        // Inside the small widget's button, a rest that is counting would look like work.
        view.SetViewVisibility(Resource.Id.clock, small ? working && size > 50 ? ViewStates.Visible : ViewStates.Gone : working || resting ? ViewStates.Visible : ViewStates.Gone);
        // The phone's launcher moves this clock every second, so the app does not have to run.
        view.SetChronometer(Resource.Id.clock, SystemClock.ElapsedRealtime() - (long)(DateTime.Now - (since ?? DateTime.Now)).TotalMilliseconds, null, since is not null);

        // Both words, because two buttons that only say "End" can be mixed up.
        view.SetTextViewText(Resource.Id.shift, small && working ? clock.Text("خلّص", "End") : working ? clock.Text("خلّص\nشغل","End\nwork") : clock.Text("بلش\nشغل", "Start\nwork"));
        // The small widget is one button, so the whole circle carries the description and the color.
        int circle = small ? Resource.Id.button : Resource.Id.shift;
        view.SetContentDescription(circle, working ? clock.Text("خلّص شغل", "End my day") : clock.Text("بلش شغل","Start my day"));
        view.SetInt(circle, "setBackgroundResource", working ? Resource.Drawable.circle_work : Resource.Drawable.circle_full);
        view.SetTextColor(Resource.Id.shift, new Color(context.GetColor(working ? Resource.Color.work : Resource.Color.on_work)));
        view.SetTextViewText(Resource.Id.rest, resting ? clock.Text("خلّص\nعطلة","End\nrest") : clock.Text("بلش\nعطلة", "Start\nrest"));
        view.SetInt(Resource.Id.rest, "setBackgroundResource", resting ? Resource.Drawable.circle_resting : Resource.Drawable.circle_rest);
        view.SetContentDescription(Resource.Id.rest, resting ? clock.Text("خلّص عطلة", "End my rest") : clock.Text("بلش عطلة","Start my rest"));
        view.SetViewVisibility(Resource.Id.rest, working || !said.Rest ? ViewStates.Gone : ViewStates.Visible);
        if (size > 0 && OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            void Resize(int id, int side)
            {
                view.SetViewLayoutWidth(id, side, (int)ComplexUnitType.Dip);
                view.SetViewLayoutHeight(id, side, (int)ComplexUnitType.Dip);
            }
            Resize(circle, size);
            if (!small) Resize(Resource.Id.rest, size * 5 / 6);
        }
        if (!small)
        {
            bool tall = layout == Resource.Layout.widget_tall;
            float grow = Grow(context), text = tall ? 14 : 13;
            foreach (int id in (int[])[Resource.Id.label, Resource.Id.detail, Resource.Id.more]) view.SetTextViewTextSize(id, (int)ComplexUnitType.Dip, text * grow);
            foreach (int id in (int[])[Resource.Id.number, Resource.Id.clock]) view.SetTextViewTextSize(id, (int)ComplexUnitType.Dip, (tall ? 34 : digits) * grow);
        }

        view.SetOnClickPendingIntent(circle, Tap(context, "shift"));
        view.SetOnClickPendingIntent(Resource.Id.rest, Tap(context, "rest"));
        // Everywhere beside the buttons, so no tap is without an answer. The small widget has no text there to read aloud.
        if (small) view.SetContentDescription(global::Android.Resource.Id.Background, clock.Text("افتح كاشف الراتب", "Open the app"));
        view.SetOnClickPendingIntent(global::Android.Resource.Id.Background, PendingIntent.GetActivity(context, 0, new Intent(context, typeof(MainActivity)), PendingIntentFlags.Immutable));
        return view;
    }

    public static ComponentName Component(Context context) => new(context, Java.Lang.Class.FromType(typeof(Widget)));

    static PendingIntent? Tap(Context context, string what) =>
        PendingIntent.GetBroadcast(context, 0, new Intent(context, typeof(Widget)).SetAction(Prefix + what), PendingIntentFlags.Immutable);
}
