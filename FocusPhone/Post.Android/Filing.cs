using Android.Content;
using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Codex.Ui;

namespace Post;

/// <summary>
/// Filing, carried out. The rules are pure and tested in <see cref="Tombstones"/> and
/// <see cref="GhostArchive"/>; this is the part that touches the disk and the source.
///
/// The order matters and is the whole point: the ghost is written and the tombstone raised
/// FIRST, so the item is out of the Mailbox and safe in the archive before anything is
/// asked of the network. A filing must never depend on a delete landing — on a phone the
/// delete often will not land for a while, and an owner watching a message sit there while
/// the network is consulted concludes filing does not work.
/// </summary>
internal static class Filing
{
    /// <summary>
    /// Files an item: ghost kept, tombstone raised, item out of the live cache. Returns
    /// immediately; the source delete is owed and retried by the sync.
    /// </summary>
    /// <param name="holdFor">How long the act can still be undone (the phone's undo window unless
    /// given); Google Messages is not asked to delete before it closes.</param>
    public static void File(Context context, TimelineItem item, DateTimeOffset now, TimeSpan? holdFor = null)
    {
        using var database = TimelineDatabase.Open(context);

        database.Filing.SaveGhost(new Ghost(item, now));

        var tombstones = database.Filing.LoadTombstones();
        tombstones.Mark(item.SourceId, now);
        database.Filing.SaveTombstones(tombstones);

        database.Cache.Delete(item.Kind, item.SourceId);

        // Calls and texts are read LIVE from their provider on every Mailbox reload rather than
        // mirrored into the SQL cache the way mail is, so deleting from Cache alone did nothing
        // for them — the very next reload read the row straight back out of the provider and the
        // correspondence never actually left the Mailbox. Hidden is the same suppression
        // MailboxArea already applies for a permanent per-message delete (list and open
        // correspondence alike); applying it here too is what makes a filed call/text
        // actually disappear until PostSync's retry loop (see PostSync.DeleteAtSourceAsync)
        // deletes it at the source for real.
        if (item.Kind != TimelineItemKind.Email)
        {
            database.Hidden.Hide(item.Kind, item.SourceId);
        }

        // Filing a text deletes it in Google Messages too (Phase 2, release 1): a bridge message is
        // owed there at once, and a text caught from Messages' notification waits for the bridge's copy.
        if (!MessagesDeleteBook.Owe(context, item.SourceId, holdFor ?? DogEar.UndoWindow(context)))
        {
            MessagesDeleteBook.Await(context, item);
        }
    }

    /// <summary>
    /// Hides the duplicate copies of a message that was just filed (see
    /// <see cref="NearDuplicateCollapser.Twins"/>). They are not filed themselves — the ghost
    /// already holds the message — only kept from standing in for it. Nothing is owed at the
    /// source for them, except a bridge copy, which is Messages' own record of the message.
    /// </summary>
    public static void HideTwins(Context context, IEnumerable<TimelineItem> twins)
    {
        var holdFor = DogEar.UndoWindow(context);
        using var database = TimelineDatabase.Open(context);
        foreach (var twin in twins)
        {
            database.Cache.Delete(twin.Kind, twin.SourceId);
            if (twin.Kind != TimelineItemKind.Email)
            {
                database.Hidden.Hide(twin.Kind, twin.SourceId);
            }
            // The bridge's copy of a filed text is Messages' own record of it, so it is deleted there.
            MessagesDeleteBook.Owe(context, twin.SourceId, holdFor);
        }
    }

    /// <summary>
    /// Takes something back out of Filed. What returns is the ghost — the source original
    /// is already gone, or is on its way to being — so it goes back into the live cache as
    /// itself, and its tombstone is withdrawn so reconcile stops suppressing it.
    /// </summary>
    public static TimelineItem? Unfile(Context context, string sourceId) => Unfile(context, [sourceId]).FirstOrDefault();

    /// <summary>The same for a whole correspondence, in one go: the undo's tap waits for it.</summary>
    public static IReadOnlyList<TimelineItem> Unfile(Context context, IReadOnlyList<string> sourceIds)
    {
        using var database = TimelineDatabase.Open(context);

        var items = database.Filing.Unfile(sourceIds, DateTimeOffset.UtcNow);
        database.Cache.Upsert(items);
        foreach (var item in items)
        {
            database.Hidden.Unhide(item.Kind, item.SourceId);
            MessagesDeleteBook.Withdraw(context, item.SourceId);
        }
        return items;
    }
}
