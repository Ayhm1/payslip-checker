using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Widget;

namespace Payslip.Android;

/// <summary>The home screen widget: start or end the day, start or end the rest. It counts without opening the app.</summary>
[BroadcastReceiver(Name = "com.ayhm1.payslip.Widget", Label = "@string/app_name", Exported = true)]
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
        clock.Tap(intent.Action[Prefix.Length..], DateTime.Now);
        Toast.MakeText(context, Status(clock) + $" {DateTime.Now:HH:mm}", ToastLength.Short)!.Show();
    }

    public override void OnUpdate(Context? context, AppWidgetManager? manager, int[]? ids) => Draw(context!);

    static string Status(Clock clock) =>
        clock.WorkingSince is not null ? Text(clock, "بلش نهارك", "Day started")
        : clock.RestingSince is not null ? Text(clock, "بلشت العطلة", "Rest started")
        : Text(clock, "تسجل", "Saved");

    static string Text(Clock clock, string arabic, string english) => clock.English ? english : arabic;

    public static void Draw(Context context) => AppWidgetManager.GetInstance(context)!.UpdateAppWidget(Component(context), View(context));

    public static RemoteViews View(Context context)
    {
        var clock = new Clock(context);
        bool working = clock.WorkingSince is not null;
        var since = clock.WorkingSince ?? clock.RestingSince;
        var view = new RemoteViews(context.PackageName, Resource.Layout.widget);

        view.SetTextViewText(Resource.Id.status, since is not { } start ? Text(clock, "جاهز؟ اكبس لما تبلش", "Ready? Tap when you start")
            : (working ? Text(clock, "بالشغل من", "Working since") : Text(clock, "بالعطلة من", "Resting since")) + $"\n{start:HH:mm}");
        view.SetViewVisibility(Resource.Id.clock, since is null ? ViewStates.Gone : ViewStates.Visible);
        // The phone's launcher moves this clock every second, so the app does not have to run.
        view.SetChronometer(Resource.Id.clock, SystemClock.ElapsedRealtime() - (long)(DateTime.Now - (since ?? DateTime.Now)).TotalMilliseconds, null, since is not null);

        view.SetTextViewText(Resource.Id.shift, working ? Text(clock, "خلص نهاري", "End my day") : Text(clock, "بلش اليوم", "Start my day"));
        view.SetTextViewText(Resource.Id.rest, clock.RestingSince is null ? Text(clock, "بداية العطلة", "Start rest") : Text(clock, "نهاية العطلة", "End rest"));
        view.SetViewVisibility(Resource.Id.rest, working ? ViewStates.Gone : ViewStates.Visible);

        view.SetOnClickPendingIntent(Resource.Id.shift, Tap(context, "shift"));
        view.SetOnClickPendingIntent(Resource.Id.rest, Tap(context, "rest"));
        view.SetOnClickPendingIntent(Resource.Id.top, PendingIntent.GetActivity(context, 0, new Intent(context, typeof(MainActivity)), PendingIntentFlags.Immutable));
        return view;
    }

    public static ComponentName Component(Context context) => new(context, Java.Lang.Class.FromType(typeof(Widget)));

    static PendingIntent? Tap(Context context, string what) =>
        PendingIntent.GetBroadcast(context, 0, new Intent(context, typeof(Widget)).SetAction(Prefix + what), PendingIntentFlags.Immutable);
}
