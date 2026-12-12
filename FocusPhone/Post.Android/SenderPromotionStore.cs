using Android.Content;
using Codex.Domain.Post;

namespace Post;

/// <summary>
/// The senders the owner has corrected Post about: promoted to a person, or marked as
/// marketing from the long press. Both are permanent, so this outlives everything else about
/// a message — including the message.
/// </summary>
internal static class SenderPromotionStore
{
    private const string PreferencesName = "senderPromotions";
    private const string PromotedKey = "promoted";
    private const string MarketingKey = "marketing";
    private static readonly object Gate = new();

    public static SenderPromotions Load(Context context)
    {
        var prefs = Prefs(context);
        return SenderPromotions.From(
            prefs.GetStringSet(PromotedKey, null) ?? [],
            prefs.GetStringSet(MarketingKey, null) ?? []);
    }

    public static void Save(Context context, SenderPromotions promotions) =>
        Prefs(context).Edit()!
            .PutStringSet(PromotedKey, promotions.All.ToList())!
            .PutStringSet(MarketingKey, promotions.Marketing.ToList())!
            .Apply();

    /// <summary>One read-change-write under a lock, so the long press and its undo cannot lose each other's change.</summary>
    public static void Change(Context context, Action<SenderPromotions> change)
    {
        lock (Gate)
        {
            var corrections = Load(context);
            change(corrections);
            Save(context, corrections);
        }
    }

    private static ISharedPreferences Prefs(Context context) =>
        context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;
}
