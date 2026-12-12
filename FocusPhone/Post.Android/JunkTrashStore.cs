using Android.Content;
using Codex.Domain.Post;

namespace Post;

/// <summary>
/// When trashing junk began failing, kept across a restart so the Mailbox can say so once it
/// has failed for a day (<see cref="JunkMail.Notice"/>). Prefs <c>junkTrash</c>.
/// </summary>
internal static class JunkTrashStore
{
    private const string PreferencesName = "junkTrash";
    private const string FailingSinceKey = "failingSince";

    public static DateTimeOffset? FailingSince(Context context)
    {
        var ticks = Prefs(context).GetLong(FailingSinceKey, 0);
        return ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
    }

    public static void Record(Context context, int failed, DateTimeOffset now)
    {
        var since = JunkMail.FailingSince(FailingSince(context), failed, now);
        Prefs(context).Edit()!.PutLong(FailingSinceKey, since?.UtcTicks ?? 0)!.Apply();
    }

    private static ISharedPreferences Prefs(Context context) =>
        context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;
}
