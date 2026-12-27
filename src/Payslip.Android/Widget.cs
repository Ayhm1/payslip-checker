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
                [new SizeF(180, 70)] = View(context, clock, words, Resource.Layout.widget),
                [new SizeF(180, 190)] = View(context, clock, words, Resource.Layout.widget_tall),
            })
            : View(context, clock, words, Resource.Layout.widget);
    }

    /// <summary>The money in big, what is happening now, and one more line where there is room.</summary>
    static (string Money, string Status, string More) Words(Clock clock, DateTime now)
    {
        var state = clock.State();
        string money = "", month = "";
        try
        {
            if (state?.MonthSoFar(now) is { Minutes: > 0 } sum)
            {
                month = clock.Text("هالشهر", "This month") + $" {sum.Minutes / 60}:{sum.Minutes % 60:00} " + clock.Text("ساعة", "hours");
                if (!state.HideWidgetMoney && sum.Money > 0) money = $"₪{sum.Money:N0}";
            }
            if (clock.WorkingSince is { } work)
            {
                string status = clock.Text("بالشغل من", "Working since") + $" {work:HH:mm}";
                if (state?.OvertimeFrom(work) is { } overtime)
                    status += "\n" + (overtime <= now ? clock.Text("هلأ إضافي", "Overtime now") : clock.Text("الإضافي من", "Overtime from") + $" {overtime:HH:mm}");
                return ("", status, money == "" ? month : $"{month} · {money}");
            }
        }
        catch (ArgumentException e)
        {
            // Days that cannot all be true. The buttons still work.
            Log.Warn("Payslip", e.ToString());
        }
        if (clock.WorkingSince is { } start) return ("", clock.Text("بالشغل من", "Working since") + $" {start:HH:mm}", "");
        if (clock.RestingSince is { } rest)
        {
            var full = rest.AddHours(LaborRules.RestHours);
            return ("", clock.Text("بالعطلة من", "Resting since") + $" {rest:HH:mm}\n"
                + (full <= now ? clock.Text("كمّلت 36 ساعة", "36 hours reached") : clock.Text("36 ساعة بتكمل", "36 hours end") + $" {full:d/M HH:mm}"), money == "" ? month : $"{month} · {money}");
        }
        string last = clock.Last != "" ? clock.Last : clock.Text("اكبس لما تبلش شغل", "Tap when you start work");
        return month == "" ? ("", last, "") : (money, month, last);
    }

    static RemoteViews View(Context context, Clock clock, (string Money, string Status, string More) words, int layout)
    {
        bool working = clock.WorkingSince is not null;
        var since = clock.WorkingSince ?? clock.RestingSince;
        var view = new RemoteViews(context.PackageName, layout);

        view.SetInt(global::Android.Resource.Id.Background, "setLayoutDirection", (int)(clock.English ? global::Android.Views.LayoutDirection.Ltr : global::Android.Views.LayoutDirection.Rtl));
        view.SetTextViewText(Resource.Id.status, words.Status);
        view.SetTextViewText(Resource.Id.money, words.Money);
        view.SetViewVisibility(Resource.Id.money, words.Money == "" ? ViewStates.Gone : ViewStates.Visible);
        view.SetTextViewText(Resource.Id.more, words.More);
        view.SetViewVisibility(Resource.Id.more, words.More == "" ? ViewStates.Gone : ViewStates.Visible);
        // Inside the small widget's button, a rest that is counting would look like work.
        view.SetViewVisibility(Resource.Id.clock, since is null || !working && layout == Resource.Layout.widget_small ? ViewStates.Gone : ViewStates.Visible);
        // The phone's launcher moves this clock every second, so the app does not have to run.
        view.SetChronometer(Resource.Id.clock, SystemClock.ElapsedRealtime() - (long)(DateTime.Now - (since ?? DateTime.Now)).TotalMilliseconds, null, since is not null);

        view.SetTextViewText(Resource.Id.shift, working ? clock.Text("خلص", "End") : clock.Text("بلش", "Start"));
        // The small widget is one button, so the whole circle carries the description and the color.
        int circle = layout == Resource.Layout.widget_small ? Resource.Id.button : Resource.Id.shift;
        view.SetContentDescription(circle, working ? clock.Text("خلص اليوم", "End my day") : clock.Text("بلش اليوم", "Start my day"));
        view.SetInt(circle, "setBackgroundResource", working ? Resource.Drawable.circle_work : Resource.Drawable.circle_full);
        view.SetTextColor(Resource.Id.shift, new Color(context.GetColor(working ? Resource.Color.work : Resource.Color.on_work)));
        view.SetTextViewText(Resource.Id.rest, clock.RestingSince is null ? clock.Text("عطلة", "Rest") : clock.Text("خلص", "End"));
        view.SetContentDescription(Resource.Id.rest, clock.RestingSince is null ? clock.Text("بداية العطلة", "Start my rest") : clock.Text("نهاية العطلة", "End my rest"));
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
