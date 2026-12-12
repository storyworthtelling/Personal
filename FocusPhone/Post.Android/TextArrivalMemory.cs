using Android.Content;
using Codex.Domain.Post;
using Codex.Domain.Timeline;

namespace Post;

/// <summary>
/// The texts Post has alerted for lately, across both routes a text arrives by (the bridge and
/// Messages' notification), so one text buzzes once (<see cref="ArrivalAlerts"/>). The two routes
/// run on different threads, so a claim is read, decided and written under one lock. On this
/// phone only, and a fingerprint of the words, never the words; losing it costs a repeat buzz.
/// </summary>
internal static class TextArrivalMemory
{
    private const string PreferencesName = "textArrivals";  // not copy: a preferences file name
    private const string Key = "heard";                     // not copy: a preferences key

    private static readonly object Gate = new();

    /// <summary>True, and remembered, when no route has alerted for this text yet.</summary>
    public static bool Claim(Context context, TimelineItem item)
    {
        lock (Gate)
        {
            var preferences = context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;
            var heard = ArrivalAlerts.Read(preferences.GetString(Key, null));
            var now = DateTimeOffset.UtcNow;
            if (!ArrivalAlerts.ShouldAlert(item, heard, now))
            {
                return false;
            }
            preferences.Edit()!.PutString(Key, ArrivalAlerts.Write(ArrivalAlerts.Remember(heard, item, now)))!.Commit();
            return true;
        }
    }
}
