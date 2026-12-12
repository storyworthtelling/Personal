using Android.Content;
using Codex.Domain.Post;
using Codex.Domain.Timeline;

namespace Post;

/// <summary>
/// The phone's copy of <see cref="MessagesReads"/>: the reads Post owes Google Messages (Phase 2,
/// release 1). Every change is read, made and written under one lock; the Messages calls themselves
/// (<see cref="Drain"/>) run outside it.
/// </summary>
internal static class MessagesReadBook
{
    private const string PreferencesName = "messagesReads"; // not copy: a preferences file name
    private const string Key = "book";                        // not copy: a preferences key
    private const string Source = "Bridge";                   // not copy: a log source

    private static readonly object Gate = new();
    private static readonly object Draining = new();

    /// <summary>
    /// The owner saw these messages (a thread opened in Post, or read on the wrist): each Messages
    /// conversation among them is owed a read through its newest, and asked at once when the bridge is
    /// up. Network on the drain, so off the UI thread.
    /// </summary>
    public static void Seen(Context context, IEnumerable<TimelineItem> seen) =>
        Owe(context, MessagesReads.For(seen));

    /// <summary>Owes these reads and asks Messages for what is owed. Off the UI thread.</summary>
    public static void Owe(Context context, IReadOnlyList<MessagesRead> reads)
    {
        if (reads.Count == 0)
        {
            return;
        }
        var owed = Change(context, book =>
        {
            var now = DateTimeOffset.UtcNow;
            return reads.Count(read => book.Owe(read, now));
        });
        if (owed > 0)
        {
            Drain(context, GmBridgeClient.Shared(context));
        }
    }

    /// <summary>
    /// Asks Messages for every owed read, oldest first, stopping when the bridge drops. Network: off
    /// the UI thread. One pass at a time, so two never ask Messages for the same read.
    /// </summary>
    public static void Drain(Context context, GmBridgeClient bridge)
    {
        if (!bridge.IsConnected || !Monitor.TryEnter(Draining))
        {
            return;
        }
        try
        {
            var outstanding = Change(context, book => book.Outstanding(DateTimeOffset.UtcNow));
            var outcomes = new List<(MessagesRead Read, MessagesReadOutcome Outcome)>();
            foreach (var read in outstanding)
            {
                var outcome = bridge.TryMarkRead(read.ConversationId, read.MessageId);
                outcomes.Add((read, outcome));
                if (outcome == MessagesReadOutcome.NotConnected)
                {
                    break;
                }
            }
            var letGo = Change(context, book =>
            {
                foreach (var (read, outcome) in outcomes)
                {
                    book.Record(read, outcome);
                }
                return book.LetGo(DateTimeOffset.UtcNow);
            });

            var landed = outcomes.Count(entry => entry.Outcome == MessagesReadOutcome.Marked);
            var refused = outcomes.Count(entry => entry.Outcome == MessagesReadOutcome.Refused);
            var waiting = outstanding.Count - landed - refused;
            if (MessagesReads.Line(landed, refused, waiting, letGo) is { } line)
            {
                if (refused + letGo > 0)
                {
                    PostDiagnostics.LogWarning(Source, line);
                }
                else
                {
                    PostDiagnostics.LogText(Source, line);
                }
            }
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning(Source, "Owed Messages reads could not be carried out", e);
        }
        finally
        {
            Monitor.Exit(Draining);
        }
    }

    private static T Change<T>(Context context, Func<MessagesReads, T> change)
    {
        lock (Gate)
        {
            var preferences = context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;
            var book = MessagesReads.Read(preferences.GetString(Key, null));
            var result = change(book);
            preferences.Edit()!.PutString(Key, book.Write())!.Commit();
            return result;
        }
    }
}
