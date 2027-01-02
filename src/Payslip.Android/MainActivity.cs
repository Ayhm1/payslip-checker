using System.Text;
using System.Text.RegularExpressions;
using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Provider;
using Android.Views;
using Android.Webkit;
using Android.Widget;
using Java.Interop;
using AndroidUri = Android.Net.Uri;

namespace Payslip.Android;

/// <summary>Shows the web app from files inside the APK, and gives it what a web page cannot do: the widget, the camera, saving a file.</summary>
[Activity(Name = "com.ayhm1.payslip.MainActivity", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation | ConfigChanges.UiMode,
    WindowSoftInputMode = SoftInput.AdjustResize)]
public class MainActivity : Activity
{
    const int ChooseFile = 1, SaveFile = 2;

    WebView? web;
    View? top, bottom;
    IValueCallback? chosen;
    // On disk, because Android may stop the app while the person chooses where to save.
    string BackupFile => Path.Combine(CacheDir!.AbsolutePath, "backup.json");
    string StateFile => Clock.StateFile(this);

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        PhotoProvider.FileFor(this).Delete();
        // Left behind when the app was killed while the person chose where to save.
        if (state is null) File.Delete(BackupFile);
        if (WebViewTooOld())
        {
            AskForUpdate();
            return;
        }

        web = new WebView(this);
        web.Settings.JavaScriptEnabled = true;
        web.Settings.DomStorageEnabled = true;
        // The page comes from the APK only. Up to Android 10 it could also open files of the phone.
        web.Settings.AllowFileAccess = false;
        web.Settings.AllowContentAccess = false;
        web.SetWebViewClient(new Site(this));
        web.SetWebChromeClient(new Chooser(this));
        web.AddJavascriptInterface(new Bridge(this), "Android");

        // New Android versions draw under the system bars, so each bar gets a strip in the right color.
        (top, bottom) = (new(this), new(this));
        Paint();
        var page = new LinearLayout(this) { Orientation = Orientation.Vertical };
        page.AddView(top, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0));
        page.AddView(web, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1));
        page.AddView(bottom, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0));
        if (OperatingSystem.IsAndroidVersionAtLeast(35)) page.SetOnApplyWindowInsetsListener(new Bars(top, bottom));
        SetContentView(page);
        web.LoadUrl(Site.Home);
    }

    /// <summary>Before version 97 a web view cannot start .NET under the page's security policy. None at all when it is turned off.</summary>
    bool WebViewTooOld()
    {
        if (WebView.CurrentWebViewPackage is null) return true;
        var chrome = Regex.Match(WebSettings.GetDefaultUserAgent(this) ?? "", @"Chrome/(\d+)");
        return chrome.Success && int.Parse(chrome.Groups[1].Value) < 97;
    }

    void AskForUpdate()
    {
        string package = WebView.CurrentWebViewPackage?.PackageName ?? "com.google.android.webview";
        var ask = new AlertDialog.Builder(this)
            .SetMessage("التطبيق بده WebView، وهو عندك قديم أو مطفي. حدّثه أو شغّله من Google Play، وارجع افتح التطبيق.\n\nThe part of the phone that shows this app is too old or turned off. Update it or turn it on in Google Play, then open the app again.")!
            .SetPositiveButton("Google Play", (_, _) =>
            {
                try { StartActivity(new Intent(Intent.ActionView, AndroidUri.Parse("https://play.google.com/store/apps/details?id=" + package))); }
                catch (ActivityNotFoundException) { }
            })!
            .Create()!;
        ask.DismissEvent += (_, _) => Finish();
        ask.Show();
    }

    /// <summary>The colors around the page, for the light or the dark theme the phone has now.</summary>
    void Paint()
    {
        top!.SetBackgroundResource(Resource.Color.page);
        bottom!.SetBackgroundResource(Resource.Color.bar);
        // A web view is white until the page is drawn.
        web!.SetBackgroundColor(new(GetColor(Resource.Color.page)));
        if (!OperatingSystem.IsAndroidVersionAtLeast(30)) return;
        if (!OperatingSystem.IsAndroidVersionAtLeast(35))
        {
            Window!.SetStatusBarColor(new(GetColor(Resource.Color.page)));
            Window.SetNavigationBarColor(new(GetColor(Resource.Color.bar)));
        }
        int dark = (int)(WindowInsetsControllerAppearance.LightStatusBars | WindowInsetsControllerAppearance.LightNavigationBars);
        bool night = (Resources!.Configuration!.UiMode & global::Android.Content.Res.UiMode.NightMask) == global::Android.Content.Res.UiMode.NightYes;
        // Through the decor view, because Android fails when a window that is still empty is asked.
        Window!.DecorView.WindowInsetsController?.SetSystemBarsAppearance(night ? 0 : dark, dark);
    }

    /// <summary>The theme changed, at sunset for example. The page stays as it is, with what was typed in it.</summary>
    public override void OnConfigurationChanged(global::Android.Content.Res.Configuration config)
    {
        base.OnConfigurationChanged(config);
        if (web is not null) Paint();
    }

    protected override void OnDestroy()
    {
        web?.Destroy();
        web = null;
        base.OnDestroy();
    }

    protected override void OnResume()
    {
        base.OnResume();
        web?.OnResume();
        // The widget may have been used while the app was away.
        web?.EvaluateJavascript("window.app?.backOnScreen?.()", null);
    }

    protected override void OnPause()
    {
        web?.OnPause();
        base.OnPause();
    }

    /// <summary>Back closes the open day first. Only then does it leave the app.</summary>
#pragma warning disable CA1422 // The newer way needs Android 13.
    public override void OnBackPressed() => web?.EvaluateJavascript("window.app?.back?.() ?? false", new Answer(closed => { if (closed != "true") MoveTaskToBack(true); }));
#pragma warning restore CA1422

    class Answer(Action<string?> then) : Java.Lang.Object, IValueCallback
    {
        public void OnReceiveValue(Java.Lang.Object? value) => then(value?.ToString());
    }

    void Choose(IValueCallback? callback, string[] types)
    {
        chosen?.OnReceiveValue(null);
        chosen = callback;
        // Only the phone's own file list answers this one. Any app can offer itself for ActionGetContent, and there Android puts a list of pictures first.
        var pick = new Intent(Intent.ActionOpenDocument).AddCategory(Intent.CategoryOpenable)!.SetType("*/*")!;
        bool photo = types.Any(t => t.StartsWith("image/"));
        if (photo) pick.PutExtra(Intent.ExtraMimeTypes, types);
        var choice = Intent.CreateChooser(pick, (string?)null)!;
        if (photo)
        {
            PhotoProvider.FileFor(this).Delete();
            var camera = new Intent(MediaStore.ActionImageCapture).PutExtra(MediaStore.ExtraOutput, PhotoProvider.Address)!
                .AddFlags(ActivityFlags.GrantWriteUriPermission | ActivityFlags.GrantReadUriPermission)!;
            camera.ClipData = ClipData.NewRawUri("", PhotoProvider.Address);
            choice.PutExtra(Intent.ExtraInitialIntents, new IParcelable[] { camera });
        }
        StartActivityForResult(choice, ChooseFile);
    }

    void AskWhereToSave(string name, string text)
    {
        try
        {
            File.WriteAllText(BackupFile, text);
            StartActivityForResult(new Intent(Intent.ActionCreateDocument).AddCategory(Intent.CategoryOpenable)!
                .SetType("application/json")!.PutExtra(Intent.ExtraTitle, name)!, SaveFile);
        }
        catch (Exception e)
        {
            // A full phone, or one without the system's file picker.
            global::Android.Util.Log.Warn("Payslip", e.ToString());
            Say("ما انحفظت النسخة. شوف إذا التلفون مليان.", "Backup not saved. Check if the phone is full.");
        }
    }

    void Say(string arabic, string english) => Toast.MakeText(this, new Clock(this).Text(arabic, english), ToastLength.Long)!.Show();

    protected override void OnActivityResult(int request, Result result, Intent? data)
    {
        base.OnActivityResult(request, result, data);
        if (request == ChooseFile)
        {
            var file = result != Result.Ok ? null : data?.Data ?? (PhotoProvider.FileFor(this).Length() > 0 ? PhotoProvider.Address : null);
            // Android closed the app behind the camera or the file list, so the page that asked is gone.
            if (chosen is null && file is not null) Say("التلفون سكّر التطبيق وإنت بتختار. اختار الملف كمان مرة.", "The phone closed the app while you were choosing. Choose the file again.");
            chosen?.OnReceiveValue(file is null ? null : new[] { file });
            chosen = null;
        }
        else if (request == SaveFile)
        {
            try
            {
                if (result != Result.Ok || data?.Data is not { } target) return;
                byte[] text = File.ReadAllBytes(BackupFile);
                using (var file = ContentResolver!.OpenOutputStream(target, "wt")!) file.Write(text);
                Toast.MakeText(this, new Clock(this).Text("انحفظت النسخة.", "Backup saved."), ToastLength.Short)!.Show();
            }
            catch (Exception e)
            {
                // The place can belong to any app, a cloud drive for example, and each fails in its own way.
                global::Android.Util.Log.Warn("Payslip", e.ToString());
                Say("ما انحفظت النسخة. جرب مكان تاني.", "Backup not saved. Try another place.");
            }
            finally
            {
                // Saved or not, it holds everything the person entered.
                File.Delete(BackupFile);
            }
        }
    }

    /// <summary>Answers every request of the page from the APK. Nothing goes to the network.</summary>
    class Site(MainActivity app) : WebViewClient
    {
        const string Host = "appassets.androidplatform.net";
        public const string Home = $"https://{Host}/";

        static readonly Dictionary<string, string> Types = new()
        {
            [".html"] = "text/html", [".js"] = "text/javascript", [".mjs"] = "text/javascript", [".css"] = "text/css",
            [".json"] = "application/json", [".webmanifest"] = "application/json", [".wasm"] = "application/wasm",
            [".woff2"] = "font/woff2", [".png"] = "image/png",
        };

        public override WebResourceResponse? ShouldInterceptRequest(WebView? view, IWebResourceRequest? request)
        {
            string path = request?.Url?.Host == Host ? request.Url.Path!.TrimStart('/') : "missing";
            if (path == "") path = "index.html";
            // Android's packager drops folders that start with "_".
            path = path.Replace("_framework/", "framework/");
            try
            {
                return new WebResourceResponse(Types.GetValueOrDefault(Path.GetExtension(path), "application/octet-stream"), "utf-8", app.Assets!.Open("web/" + path));
            }
            catch (Exception e) when (e is IOException or Java.IO.IOException)
            {
                return new WebResourceResponse("text/plain", "utf-8", 404, "Not Found", new Dictionary<string, string>(), new MemoryStream());
            }
        }

        /// <summary>Android may stop the page alone when memory is short. Everything is saved, so open it again.</summary>
        public override bool OnRenderProcessGone(WebView? view, RenderProcessGoneDetail? detail)
        {
            app.web = null;
            (view?.Parent as ViewGroup)?.RemoveView(view);
            view?.Destroy();
            app.Recreate();
            return true;
        }

        public override bool ShouldOverrideUrlLoading(WebView? view, IWebResourceRequest? request) => request?.Url?.Host != Host;
    }

    class Chooser(MainActivity app) : WebChromeClient
    {
        public override bool OnShowFileChooser(WebView? view, IValueCallback? callback, FileChooserParams? options)
        {
            app.Choose(callback, options?.GetAcceptTypes() ?? []);
            return true;
        }
    }

    class Bars(View top, View bottom) : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(View view, WindowInsets insets)
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(30)) return insets;
            var bars = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout() | WindowInsets.Type.Ime());
            Resize(top, bars.Top);
            Resize(bottom, bars.Bottom);
            view.SetPadding(bars.Left, 0, bars.Right, 0);
            return WindowInsets.Consumed;
        }

        static void Resize(View strip, int height)
        {
            strip.LayoutParameters!.Height = height;
            strip.RequestLayout();
        }
    }

    /// <summary>What app.js can call, on a background thread.</summary>
    class Bridge(MainActivity app) : Java.Lang.Object
    {
        [JavascriptInterface, Export("taps")]
        public string Taps() => string.Join('\n', new Clock(app).Taps);

        [JavascriptInterface, Export("tapSaved")]
        public void TapSaved() => new Clock(app).TapSaved();

        [JavascriptInterface, Export("show")]
        public void Show(string? working, string? resting, bool english, string last) => new Clock(app).Show(Clock.Parse(working), Clock.Parse(resting), english, last);

        [JavascriptInterface, Export("load")]
        public string? Load() => File.Exists(app.StateFile) ? File.ReadAllText(app.StateFile) : null;

        [JavascriptInterface, Export("store")]
        public void Store(string json)
        {
            // Written beside the old file and then moved, so a crash never leaves half a file. On the disk before the move, or an empty battery could.
            using (var file = File.Create(app.StateFile + ".new"))
            {
                file.Write(Encoding.UTF8.GetBytes(json));
                file.Flush(flushToDisk: true);
            }
            File.Move(app.StateFile + ".new", app.StateFile, overwrite: true);
        }

        /// <summary>The page has read the photo, or everything is being deleted.</summary>
        [JavascriptInterface, Export("forgetPhoto")]
        public void ForgetPhoto() => PhotoProvider.FileFor(app).Delete();

        [JavascriptInterface, Export("save")]
        public void Save(string name, string text) => app.RunOnUiThread(() => app.AskWhereToSave(name, text));

        [JavascriptInterface, Export("share")]
        public void Share(string text) => app.RunOnUiThread(() => app.StartActivity(Intent.CreateChooser(new Intent(Intent.ActionSend).SetType("text/plain")!.PutExtra(Intent.ExtraText, text)!, (string?)null)));

        [JavascriptInterface, Export("addWidget")]
        public bool AddWidget()
        {
            var preview = new Bundle();
            preview.PutParcelable(AppWidgetManager.ExtraAppwidgetPreview, Widget.View(app));
            return AppWidgetManager.GetInstance(app)!.RequestPinAppWidget(Widget.Component(app), preview, null);
        }
    }
}
