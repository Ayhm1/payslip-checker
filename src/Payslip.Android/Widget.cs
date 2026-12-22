using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;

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
    public static RemoteViews View(Context context) => OperatingSystem.IsAndroidVersionAtLeast(31)
        ? new RemoteViews(new Dictionary<SizeF, RemoteViews>
        {
            [new SizeF(180, 70)] = View(context, Resource.Layout.widget),
            [new SizeF(180, 190)] = View(context, Resource.Layout.widget_tall),
        })
        : View(context, Resource.Layout.widget);

    static RemoteViews View(Context context, int layout)
    {
        var clock = new Clock(context);
        bool working = clock.WorkingSince is not null;
        var since = clock.WorkingSince ?? clock.RestingSince;
        var view = new RemoteViews(context.PackageName, layout);

        view.SetInt(global::Android.Resource.Id.Background, "setLayoutDirection", (int)(clock.English ? global::Android.Views.LayoutDirection.Ltr : global::Android.Views.LayoutDirection.Rtl));
        view.SetTextViewText(Resource.Id.status, since is { } start
            ? (working ? clock.Text("بالشغل من", "Working since") : clock.Text("بالعطلة من", "Resting since")) + $" {start:HH:mm}"
            : clock.Last != "" ? clock.Last : clock.Text("اكبس لما تبلش شغل", "Tap when you start work"));
        view.SetViewVisibility(Resource.Id.clock, since is null ? ViewStates.Gone : ViewStates.Visible);
        // The phone's launcher moves this clock every second, so the app does not have to run.
        view.SetChronometer(Resource.Id.clock, SystemClock.ElapsedRealtime() - (long)(DateTime.Now - (since ?? DateTime.Now)).TotalMilliseconds, null, since is not null);

        view.SetTextViewText(Resource.Id.shift, working ? clock.Text("خلص", "End") : clock.Text("بلش", "Start"));
        view.SetContentDescription(Resource.Id.shift, working ? clock.Text("خلص اليوم", "End my day") : clock.Text("بلش اليوم", "Start my day"));
        view.SetInt(Resource.Id.shift, "setBackgroundResource", working ? Resource.Drawable.circle_work : Resource.Drawable.circle_full);
        view.SetTextColor(Resource.Id.shift, new Color(context.GetColor(working ? Resource.Color.work : Resource.Color.on_work)));
        view.SetTextViewText(Resource.Id.rest, clock.RestingSince is null ? clock.Text("عطلة", "Rest") : clock.Text("خلص", "End"));
        view.SetContentDescription(Resource.Id.rest, clock.RestingSince is null ? clock.Text("بداية العطلة", "Start my rest") : clock.Text("نهاية العطلة", "End my rest"));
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
