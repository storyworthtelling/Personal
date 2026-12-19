using Android.Content;
using Codex.Domain.Post;

namespace Post;

/// <summary>
/// When Post began failing to hand statements to Index, kept across a restart so the Mailbox can say so once it has gone on a day
/// (<see cref="IndexHandoff.Notice"/>). A statement handed over forgets it. Prefs <c>indexHand</c>.
/// </summary>
internal static class IndexHandStore
{
    private const string PreferencesName = "indexHand";
    private const string FailingSinceKey = "failingSince";
    private static readonly object Gate = new();

    public static DateTimeOffset? FailingSince(Context context)
    {
        var ticks = Prefs(context).GetLong(FailingSinceKey, 0);
        return ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
    }

    public static void Record(Context context, bool kept, DateTimeOffset now)
    {
        lock (Gate)
        {
            var since = JunkMail.FailingSince(FailingSince(context), kept ? 0 : 1, now);
            Prefs(context).Edit()!.PutLong(FailingSinceKey, since?.UtcTicks ?? 0)!.Commit();
        }
    }

    private static ISharedPreferences Prefs(Context context) =>
        context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;
}
