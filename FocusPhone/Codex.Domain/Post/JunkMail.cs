using Codex.Domain.Timeline;

namespace Codex.Domain.Post;

/// <summary>
/// Junk no longer stays in the Mailbox (Phase 2, release 1). Mail judged marketing, by the
/// rules, by Claude or by the owner's long press, goes to the source's trash on the sort pass
/// (Gmail keeps it there 30 days, so a misjudged message can still be found) and out of the
/// cache behind it. A trash that fails is tried again on every pass; one that has failed for
/// a day becomes a dog-ear, so junk never piles up at the source unseen.
/// </summary>
public static class JunkMail
{
    /// <summary>How long trashing may keep failing before the Mailbox says so.</summary>
    public static readonly TimeSpan QuietFor = TimeSpan.FromDays(1);

    public static bool IsJunk(MailClass? kind) => kind == MailClass.Marketing;

    /// <summary>The mail senders in a correspondence, each once, in order: what the long press's "Marketing" teaches.</summary>
    public static IReadOnlyList<string> SendersOf(IEnumerable<TimelineItem> items) =>
        items.Where(item => item.Kind == TimelineItemKind.Email)
            .Select(item => (item.FromAddress ?? item.ContactKey).Trim())
            .Where(address => address.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>When trashing junk began failing: kept from the first failure, forgotten on a pass that trashed everything.</summary>
    public static DateTimeOffset? FailingSince(DateTimeOffset? previous, int failed, DateTimeOffset now) =>
        failed == 0 ? null : previous ?? now;

    /// <summary>The dog-ear for junk that will not reach the trash, once it has failed for <see cref="QuietFor"/>.</summary>
    public static (string Title, string Detail)? Notice(DateTimeOffset? failingSince, DateTimeOffset now) =>
        failingSince is { } since && now - since >= QuietFor
            ? ("Junk mail isn’t reaching the trash.",
               "Post keeps it out of the Mailbox and tries again on every sync. Diagnostics has the details.")
            : null;
}
