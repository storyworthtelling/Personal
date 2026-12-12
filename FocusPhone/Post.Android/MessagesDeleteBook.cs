using Android.Content;
using Codex.Domain.Post;
using Codex.Domain.Timeline;

namespace Post;

/// <summary>
/// The phone's copy of <see cref="MessagesDeletes"/>: what Post owes Google Messages, and the caught
/// texts waiting for the bridge's copy (Phase 2, release 1). Every change is read, made and written
/// under one lock; the Messages calls themselves (<see cref="Drain"/>) run outside it.
/// </summary>
internal static class MessagesDeleteBook
{
    private const string PreferencesName = "messagesDeletes"; // not copy: a preferences file name
    private const string Key = "book";                          // not copy: a preferences key
    private const string Source = "Bridge";                     // not copy: a log source

    private static readonly object Gate = new();
    private static readonly object Draining = new();

    /// <summary>
    /// Owes the delete of a bridge message, not asked of Messages before <paramref name="holdFor"/>
    /// has passed (the act's undo window); false for any other id.
    /// </summary>
    public static bool Owe(Context context, string sourceId, TimeSpan holdFor = default)
    {
        var now = DateTimeOffset.UtcNow;
        return Change(context, book => book.Owe(sourceId, now, now + holdFor));
    }

    /// <summary>Keeps a caught text the owner filed or deleted until the bridge brings its copy.</summary>
    public static bool Await(Context context, TimelineItem item) =>
        Change(context, book => book.Await(item, DateTimeOffset.UtcNow));

    /// <summary>The arrived bridge messages that stand for a caught text already gone; each is now owed.</summary>
    public static IReadOnlyList<TimelineItem> Claim(Context context, IReadOnlyList<TimelineItem> arrived) =>
        Change(context, book => book.Claim(arrived, DateTimeOffset.UtcNow));

    /// <summary>A filing taken back owes Messages nothing.</summary>
    public static void Withdraw(Context context, string sourceId) =>
        Change(context, book =>
        {
            book.Withdraw(sourceId);
            return true;
        });

    /// <summary>
    /// Asks Messages for every owed delete, oldest first, stopping when the bridge drops. Network:
    /// off the UI thread. One pass at a time, so two never ask Messages for the same message.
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
            var outcomes = new List<(string Id, MessagesDeleteOutcome Outcome)>();
            foreach (var messageId in outstanding)
            {
                var outcome = bridge.TryDelete(messageId) switch
                {
                    BridgeDeleteResult.Deleted => MessagesDeleteOutcome.Deleted,
                    BridgeDeleteResult.NotConnected => MessagesDeleteOutcome.NotConnected,
                    _ => MessagesDeleteOutcome.Refused,
                };
                outcomes.Add((messageId, outcome));
                if (outcome == MessagesDeleteOutcome.NotConnected)
                {
                    break;
                }
            }
            var letGo = Change(context, book =>
            {
                foreach (var (id, outcome) in outcomes)
                {
                    book.Record(id, outcome);
                }
                return book.LetGo(DateTimeOffset.UtcNow);
            });

            var landed = outcomes.Count(entry => entry.Outcome == MessagesDeleteOutcome.Deleted);
            var refused = outcomes.Count(entry => entry.Outcome == MessagesDeleteOutcome.Refused);
            var waiting = outstanding.Count - landed - refused;
            if (MessagesDeletes.Line(landed, refused, waiting, letGo) is { } line)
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
            PostDiagnostics.LogWarning(Source, "Owed Messages deletes could not be carried out", e);
        }
        finally
        {
            Monitor.Exit(Draining);
        }
    }

    private static T Change<T>(Context context, Func<MessagesDeletes, T> change)
    {
        lock (Gate)
        {
            var preferences = context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;
            var book = MessagesDeletes.Read(preferences.GetString(Key, null));
            var result = change(book);
            preferences.Edit()!.PutString(Key, book.Write())!.Commit();
            return result;
        }
    }
}
