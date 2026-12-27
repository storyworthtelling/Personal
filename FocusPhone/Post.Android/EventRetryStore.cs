using Android.Content;
using Codex.Domain.Post;

namespace Post;

/// <summary>The messages whose events are still to land (<see cref="EventRetries"/>), kept across a restart. Prefs <c>eventRetries</c>.</summary>
internal static class EventRetryStore
{
    private const string PreferencesName = "eventRetries";
    private const string TriesKey = "tries";

    /// <summary>The message's events failed: whether to leave it unjudged so the next sync tries again.</summary>
    public static bool AskAgain(Context context, string sourceId)
    {
        var (next, again) = Load(context).Failed(sourceId);
        Save(context, next);
        return again;
    }

    public static void Landed(Context context, string sourceId)
    {
        var held = Load(context);
        var next = held.Landed(sourceId);
        if (next.Stored != held.Stored)
        {
            Save(context, next);
        }
    }

    private static EventRetries Load(Context context) => EventRetries.Parse(Prefs(context).GetString(TriesKey, null));

    private static void Save(Context context, EventRetries retries) => Prefs(context).Edit()!.PutString(TriesKey, retries.Stored)!.Apply();

    private static ISharedPreferences Prefs(Context context) =>
        context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;
}
