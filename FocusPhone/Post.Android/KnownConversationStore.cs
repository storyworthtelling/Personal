using Android.Content;
using Codex.Domain.Post;

namespace Post;

/// <summary>
/// The phone's copy of <see cref="KnownConversations"/>: the Google Messages conversations the bridge has listed, kept
/// across a restart (Phase 2, release 1). Read once a process and held, since every bridge message asks it; every change
/// is made and written under one lock. A group's own name is learned as it is kept, so the Mailbox shows it.
/// </summary>
internal static class KnownConversationStore
{
    private const string PreferencesName = "bridgeConversations"; // not copy: a preferences file name
    private const string Key = "book";                              // not copy: a preferences key
    private const string Source = "Bridge";                         // not copy: a log source

    private static readonly object Gate = new();
    private static KnownConversations? held;

    public static KnownConversations Load(Context context)
    {
        lock (Gate)
        {
            return held ??= Read(context);
        }
    }

    /// <summary>Keeps what the bridge said about these conversations; a write only when something changed.</summary>
    public static void Remember(Context context, IReadOnlyCollection<BridgeConversation> conversations)
    {
        if (conversations.Count == 0)
        {
            return;
        }
        KnownConversations before;
        KnownConversations after;
        lock (Gate)
        {
            before = held ??= Read(context);
            after = conversations.Aggregate(before, (book, conversation) => book.Remember(conversation));
            if (ReferenceEquals(before, after))
            {
                return;
            }
            held = after;
            Prefs(context).Edit()!.PutString(Key, after.Write())!.Apply();
        }
        foreach (var conversation in conversations)
        {
            try
            {
                if (KnownConversations.NameOf(conversation) is { } name)
                {
                    GroupNameStore.Learn(context, GroupNames.KeyFor(BridgeMessageMapper.GroupPrefix + conversation.ConversationId), name);
                }
            }
            catch (Exception e)
            {
                PostDiagnostics.LogWarning(Source, "Could not record a group’s name from Google Messages", e); // not copy: a log line
            }
        }
    }

    private static KnownConversations Read(Context context) =>
        KnownConversations.Read(Prefs(context).GetString(Key, null));

    private static ISharedPreferences Prefs(Context context) =>
        context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;
}
