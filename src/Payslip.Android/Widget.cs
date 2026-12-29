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
[IntentFilter([AppWidgetManager.ActionAppwidgetUpdate])]
[MetaData(AppWidgetManager.MetaDataAppwidgetProvider, Resource = "@xml/widget")]
public class Widget : AppWidgetProvider
{
    const string Prefix = "com.ayhm1.payslip.TAP_";

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null) return;
        if (intent?.Action?.StartsWith(Prefix) != true)
        {
            base.OnReceive(context, intent);
            return;
        }
        var clock = new Clock(context);
        if (clock.Tap(intent.Action[Prefix.Length..], DateTime.Now) is { } said) Toast.MakeText(context, said, ToastLength.Short)!.Show();
    }

    public override void OnUpdate(Context? context, AppWidgetManager? manager, int[]? ids) => Draw(context!);

    public static void Draw(Context context) => AppWidgetManager.GetInstance(context)!.UpdateAppWidget(Component(context), View(context));

    /// <summary>From Android 12 the launcher picks the layout that fits the widget's size.</summary>
    public static RemoteViews View(Context context)
    {
        var clock = new Clock(context);
        var words = Words(clock, DateTime.Now);
        return OperatingSystem.IsAndroidVersionAtLeast(31)
            ? new RemoteViews(new Dictionary<SizeF, RemoteViews>
            {
                [new SizeF(57, 50)] = View(context, clock, words, Resource.Layout.widget_small),
                // A low row has no room for the third line.
                [new SizeF(180, 50)] = View(context, clock, words with { Detail = "" }, Resource.Layout.widget),
                [new SizeF(180, 84)] = View(context, clock, words, Resource.Layout.widget),
                [new SizeF(180, 175)] = View(context, clock, words, Resource.Layout.widget_tall),
            })
            : View(context, clock, words, Resource.Layout.widget);
    }

    /// <summary>What the widget says: what the big number is, the number unless a clock is running, a detail, and one more line where there is room.</summary>
    record struct Said(string Label, string Number, string Detail, string More);

    static Said Words(Clock clock, DateTime now)
    {
        var state = clock.State();
        string money = "", hours = "", overtime = "";
        try
        {
            if (state?.MonthSoFar(now) is { Minutes: > 0 } sum)
            {
                hours = $"{sum.Minutes / 60}:{sum.Minutes % 60:00}";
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
        string month = clock.Text("هالشهر", "This month"), sofar = money != "" ? $"{month} {money}" : hours != "" ? $"{month} {hours} " + clock.Text("ساعة", "hours") : "";

        if (clock.WorkingSince is { } work) return new(clock.Text("بالشغل من", "Working since") + $" {work:HH:mm}", "", overtime, sofar);
        if (clock.RestingSince is { } rest)
        {
            var full = rest.AddHours(LaborRules.RestHours);
            return new(clock.Text("بالعطلة من", "Resting since") + $" {Day(clock, rest)} {rest:HH:mm}", "",
                full <= now ? clock.Text("كمّلت 36 ساعة", "36 hours reached") : clock.Text("بتكمل 36 ساعة", "36 hours on") + $" {Day(clock, full)} {full:HH:mm}", sofar);
        }
        if (hours == "") return new(clock.Last != "" ? clock.Last : clock.Text("اكبس لما تبلش شغل", "Tap when you start work"), "", "", "");
        return money != "" ? new(month, money, clock.Last, $"{hours} " + clock.Text("ساعة", "hours")) : new(clock.Text("ساعات هالشهر", "Hours this month"), hours, clock.Last, "");
    }

    static string Day(Clock clock, DateTime t) => clock.Text(ArabicDays[(int)t.DayOfWeek], $"{t:ddd}");
    static readonly string[] ArabicDays = ["الأحد", "الاثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت"];

    static RemoteViews View(Context context, Clock clock, Said said, int layout)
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
        view.SetViewVisibility(Resource.Id.clock, working || resting && !small ? ViewStates.Visible : ViewStates.Gone);
        // The phone's launcher moves this clock every second, so the app does not have to run.
        view.SetChronometer(Resource.Id.clock, SystemClock.ElapsedRealtime() - (long)(DateTime.Now - (since ?? DateTime.Now)).TotalMilliseconds, null, since is not null);

        // Both words, because two buttons that only say "End" can be mixed up.
        view.SetTextViewText(Resource.Id.shift, small && working ? clock.Text("خلص", "End") : working ? clock.Text("خلص\nشغل", "End\nwork") : clock.Text("بلش\nشغل", "Start\nwork"));
        // The small widget is one button, so the whole circle carries the description and the color.
        int circle = small ? Resource.Id.button : Resource.Id.shift;
        view.SetContentDescription(circle, working ? clock.Text("خلص اليوم", "End my day") : clock.Text("بلش اليوم", "Start my day"));
        view.SetInt(circle, "setBackgroundResource", working ? Resource.Drawable.circle_work : Resource.Drawable.circle_full);
        view.SetTextColor(Resource.Id.shift, new Color(context.GetColor(working ? Resource.Color.work : Resource.Color.on_work)));
        view.SetTextViewText(Resource.Id.rest, resting ? clock.Text("خلص\nعطلة", "End\nrest") : clock.Text("بلش\nعطلة", "Start\nrest"));
        view.SetContentDescription(Resource.Id.rest, resting ? clock.Text("نهاية العطلة", "End my rest") : clock.Text("بداية العطلة", "Start my rest"));
        view.SetViewVisibility(Resource.Id.rest, working ? ViewStates.Gone : ViewStates.Visible);

        view.SetOnClickPendingIntent(circle, Tap(context, "shift"));
        view.SetOnClickPendingIntent(Resource.Id.rest, Tap(context, "rest"));
        view.SetOnClickPendingIntent(Resource.Id.top, PendingIntent.GetActivity(context, 0, new Intent(context, typeof(MainActivity)), PendingIntentFlags.Immutable));
        return view;
    }

    public static ComponentName Component(Context context) => new(context, Java.Lang.Class.FromType(typeof(Widget)));

    static PendingIntent? Tap(Context context, string what) =>
        PendingIntent.GetBroadcast(context, 0, new Intent(context, typeof(Widget)).SetAction(Prefix + what), PendingIntentFlags.Immutable);
}
