using Codex.Domain.Timeline;

namespace Codex.Domain.Post;

/// <summary>
/// Junk no longer stays in the Mailbox (Phase 2, release 1). Marketing mail used to wait a
/// day in a section of its own; now it leaves the Mailbox the moment it is judged and goes
/// to the source's trash behind it (<see cref="JunkMail"/>). A message the reading pass has
/// not yet judged (<see cref="TimelineItem.MailClass"/> is null) stays, as it always has.
/// </summary>
public static class MailboxSections
{
    public static List<TimelineItem> WithoutJunk(IEnumerable<TimelineItem> items) =>
        items.Where(item => !JunkMail.IsJunk(item.MailClass)).ToList();
}
