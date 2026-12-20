using Android.Content;
using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Codex.Ui.Voice;

namespace Post;

/// <summary>
/// Puts a letter to a whole text group in that group's correspondence (Release 2, board 12) wherever the timeline is
/// threaded (the Mailbox, an open correspondence, the watch's relay): the groups the bridge knows, the identity links
/// that already tie a person's texts to their mail, and the owner's own address, handed to <see cref="GroupLetters"/>.
/// </summary>
internal static class GroupLetterThreading
{
    /// <summary>The owner's mail address: the app password's account, else the signed-in Google account.</summary>
    public static string? OwnAddress(Context context) =>
        new AccountStore(context).GmailAddress is { Length: > 0 } address ? address
        : VoiceGoogleAccount.IsSignedIn ? VoiceGoogleAccount.Email : null;

    public static List<TimelineItem> Apply(Context context, IEnumerable<TimelineItem> items, IIdentityResolver resolver) =>
        GroupLetters.Thread(items, GroupLetters.From(KnownConversationStore.Load(context)), resolver, OwnAddress(context)).ToList();
}
