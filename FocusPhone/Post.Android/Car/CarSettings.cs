using Android.Content;
using Codex.Domain.Car;
using Codex.Ui;

namespace Post;

/// <summary>Android Auto's own settings. It has no launcher entry on a new phone, so its page in the phone's settings is the way in when it won't open by itself.</summary>
internal static class CarSettings
{
    private const string SettingsAction = "com.google.android.projection.gearhead.SETTINGS"; // not copy: Android Auto's own action

    public static void Open(Context context)
    {
        Intent[] ways =
        [
            new Intent(SettingsAction).SetPackage(CarGuests.AndroidAuto)!,
            new Intent(Android.Provider.Settings.ActionApplicationDetailsSettings, Android.Net.Uri.FromParts("package", CarGuests.AndroidAuto, null)),
        ];
        foreach (var way in ways)
        {
            try
            {
                context.StartActivity(way);
                return;
            }
            catch (Exception e) when (e is ActivityNotFoundException or Java.Lang.SecurityException)
            {
                HeadLog.Quiet(InTheCar.Tag, "CAR one way into Android Auto’s settings didn’t open", e);
            }
        }
    }
}
