using Storyworthtelling.Maui.Diagnostics;
using global::Android.App;
using global::Android.Runtime;
using Microsoft.Maui;
using Microsoft.Maui.Hosting;

// Declare permissions via assembly attributes so MAUI's manifest merger
// always includes them, even if the XML manifest is partially overwritten.
[assembly: UsesPermission(global::Android.Manifest.Permission.Internet)]
[assembly: UsesPermission(global::Android.Manifest.Permission.ReceiveBootCompleted)]
[assembly: UsesPermission(global::Android.Manifest.Permission.WakeLock)]
[assembly: UsesPermission("android.permission.POST_NOTIFICATIONS")]
// The undo request asks whether Post is installed before it sends; this head's XML manifest is not merged, so package
// visibility is declared here.
[assembly: UsesPermission(global::Android.Manifest.Permission.QueryAllPackages)]
[assembly: UsesPermission("android.permission.REQUEST_IGNORE_BATTERY_OPTIMIZATIONS")]

namespace Foreword.Android.Platforms.Android;

// The launcher icon is set here, not in Platforms/Android/AndroidManifest.xml: this head does not set
// <SingleProject>true</SingleProject>, so MAUI never wires that XML manifest into the build (the same
// reason the permissions above are declared as assembly attributes). Setting Icon/RoundIcon on
// [Application] bakes android:icon into the generated manifest, and the mipmap resources under
// Resources/ (the active resource prefix) resolve it. Regenerate the icon via Tools/IconStudio.
[Application(Icon = "@mipmap/ic_launcher", RoundIcon = "@mipmap/ic_launcher_round")]
public class MainApplication : MauiApplication
{
    public MainApplication(IntPtr handle, JniHandleOwnership ownership)
        : base(handle, ownership)
    {
    }

    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

    public override void OnCreate()
    {
        // Every route a fault can take goes to crash.log and to the file log the weekly upload carries (audit 08 §19).
        MauiCrashHooks.Install((title, detail) => CrashLogger.Log($"{title}:\n{detail}"));

        base.OnCreate();
    }

    // The head's own crash.log, shown and shared from Settings.
    private static class CrashLogger
    {
        private const string LogTag = "Foreword";

        internal static void Log(string message)
        {
            global::Android.Util.Log.Error(LogTag, message);
            try
            {
                var path = global::System.IO.Path.Combine(
                    global::Android.App.Application.Context.FilesDir!.AbsolutePath,
                    "crash.log");
                global::System.IO.File.AppendAllText(
                    path,
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}]\n{message}\n\n---\n\n");
            }
            catch { }
        }
    }
}
