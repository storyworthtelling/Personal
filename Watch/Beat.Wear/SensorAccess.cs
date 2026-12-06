using Android;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Watch.Domain.Beat;

namespace Beat.Wear;

/// <summary>
/// The sensor permissions a session needs (P14 D4, W-7.1.4): the heart, which is <c>BODY_SENSORS</c> up to Android 15 and
/// <c>health.READ_HEART_RATE</c> from Android 16 (which replaces it for an app that targets 36; the manifest caps the first at
/// 35), and steps a minute (<c>ACTIVITY_RECOGNITION</c>), only on foot. Asked on Today's screen as Start is tapped; a refusal
/// still lets the session run, without what was refused, and says so in one sentence.
/// </summary>
internal static class SensorAccess
{
    /// <summary>The request code Today's screen asks with.</summary>
    public const int Request = 41;

    // Android 16's own name for the heart's permission (HealthPermissions.ReadHeartRate), spelled out so the Android 15 head
    // reads the same.
    private const string ReadHeartRate = "android.permission.health.READ_HEART_RATE"; // not copy: a permission's name

    public static string Heart => Build.VERSION.SdkInt >= (BuildVersionCodes)36 ? ReadHeartRate : Manifest.Permission.BodySensors;

    public static string Steps => Manifest.Permission.ActivityRecognition;

    /// <summary>
    /// The session's notification and Ongoing Activity (release D fix round, part 2): asked with the sensors, since a foreground
    /// service's notice needs it from Android 13; a refusal still runs the session, foreground, without the notice drawn.
    /// </summary>
    public static string Notices => Manifest.Permission.PostNotifications;

    /// <summary>What the kind needs that is not yet held.</summary>
    public static string[] Missing(Context context, BeatKind kind)
    {
        var wanted = HealthPlan.NeedsSteps(kind) ? new[] { Heart, Steps, Notices } : [Heart, Notices];
        return wanted.Where(permission => context.CheckSelfPermission(permission) != Permission.Granted).ToArray();
    }

}
