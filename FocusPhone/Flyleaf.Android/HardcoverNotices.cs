using Android.Content;
using Android.Widget;
using Codex.Ui;

namespace Flyleaf;

/// <summary>
/// The shelf's dog-ear when Hardcover has logged policy refusals since the owner last looked (plan §6.4): its count
/// comes from Hardcover's state, and opening Admin marks it seen (prefs <c>hardcover-notices</c>).
/// </summary>
public static class HardcoverNotices
{
    private const string PrefsName = "hardcover-notices";
    private const string SeenKey = "refusals-seen";
    private const string NoticeKey = "hardcover-refusals";

    public static void Show(Context context, FrameLayout root, Action openAdmin)
    {
        if (PolicyManager.IsDeviceOwner(context) || !HardcoverLink.HoldsTheLockdown(context) || HardcoverLink.Read(context) is not { } view)
        {
            DogEar.SetNotice(context, root, NoticeKey, null);
            return;
        }
        var seen = Prefs(context).GetInt(SeenKey, 0);
        if (view.PolicyRefusals <= seen)
        {
            DogEar.SetNotice(context, root, NoticeKey, null);
            return;
        }
        DogEar.SetNotice(context, root, NoticeKey,
            new DogEar.Notice("Hardcover couldn’t apply part of the lockdown.", "Its policy log says what, in Admin.",
                DogEar.Hues.Problem, "Open Admin", openAdmin));
    }

    public static void Seen(Context context)
    {
        if (HardcoverLink.Read(context) is { } view)
        {
            Prefs(context).Edit()!.PutInt(SeenKey, view.PolicyRefusals)!.Apply();
        }
    }

    private static ISharedPreferences Prefs(Context context) =>
        (context.ApplicationContext ?? context).GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
}
