namespace Codex.Domain.Post;

/// <summary>One of Post's own text notifications, as the system lists it.</summary>
/// <param name="Tag">The thread key it was posted under, or null for one posted before tags existed.</param>
/// <param name="Id">The notification id, needed to cancel it.</param>
/// <param name="PostedAt">When it was posted.</param>
public sealed record PostedText(string? Tag, int Id, DateTimeOffset PostedAt);

/// <summary>
/// Which of Post's text notifications no longer belong on the shelf. A text notification lights Post's
/// bookmark on Flyleaf, so it should stay exactly while its conversation is still on the desk: once the
/// Mailbox no longer holds the thread (it was filed, deleted, or dealt with), the notification goes too.
/// </summary>
public static class TextNotices
{
    /// <summary>
    /// How long a notification is left alone after it is posted. A text that has only just arrived may not
    /// be in the Mailbox's cache yet (the bridge writes it asynchronously), and it must not be dismissed the
    /// moment it lands.
    /// </summary>
    public static readonly TimeSpan Settle = TimeSpan.FromMinutes(10);

    /// <summary>The one id Post posts every text notification under; the thread is the tag.</summary>
    public const int ThreadNotificationId = 1;

    /// <summary>
    /// The notifications to cancel: those past <see cref="Settle"/> whose thread the Mailbox no longer holds.
    /// A notification with no tag predates the tagging and cannot be matched to a thread, so once it has
    /// settled it goes too (the next text reposts its thread under the new scheme).
    /// </summary>
    /// <param name="posted">Post's text notifications that the system lists.</param>
    /// <param name="mailboxKeys">Every thread key the Mailbox currently holds, raw and resolved.</param>
    /// <param name="now">The time to judge against.</param>
    public static IReadOnlyList<PostedText> Dealt(
        IEnumerable<PostedText> posted, IReadOnlySet<string> mailboxKeys, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(posted);
        ArgumentNullException.ThrowIfNull(mailboxKeys);
        return posted
            .Where(text => now - text.PostedAt >= Settle)
            .Where(text => text.Tag is null || !mailboxKeys.Contains(text.Tag))
            .ToList();
    }
}
