using Android.Content;
using Codex.Domain.Post;
using Codex.Infrastructure.Post;
using Codex.Ui;
using Codex.Ui.Voice;
using Storyworthtelling.Diagnostics;

namespace Post;

/// <summary>
/// Requests found in messages, asked first (Release 2, the owner's approved board 10). Each sync reads the recent incoming texts
/// and people's mail that may ask something (<see cref="FoundAsks.ShouldRead"/>), at most <see cref="FoundAsks.MostAPass"/> a
/// pass, through Claude's fast tier; a task or an invitation found waits in <see cref="AskBookStore"/> until the Mailbox puts
/// it on the Waiting page. An invitation's day is read for what it already holds. Nothing is added to Foreword or the calendar
/// here. No key or no sign-in reads nothing and marks nothing; a failed call is tried again on a later pass. Never throws: a
/// sync that dies here would stop mail arriving. One line a pass, counts only.
/// </summary>
internal static class FoundAskPass
{
    private static readonly SemaphoreSlim OnePass = new(1, 1);

    public static async Task RunAsync(Context context)
    {
        if (!await OnePass.WaitAsync(0))
        {
            return;
        }

        try
        {
            await ReadAsync(context);
        }
        catch (Exception e)
        {
            HeadLog.Quiet("FoundAsks", "The pass stopped", e);
        }
        finally
        {
            OnePass.Release();
        }
    }

    private static async Task ReadAsync(Context context)
    {
        var now = DateTimeOffset.UtcNow;
        var book = AskBookStore.Load(context).Prune(now);
        List<Codex.Domain.Timeline.TimelineItem> due;
        using (var database = TimelineDatabase.Open(context))
        {
            due = [.. database.Cache.LoadRecent(200)
                .Where(item => book.Unread(item.SourceId) && FoundAsks.ShouldRead(item, now))
                .Take(FoundAsks.MostAPass)];
        }

        if (due.Count == 0 || !VoiceGoogleAccount.IsSignedIn)
        {
            AskBookStore.Save(context, book);
            return;
        }

        var options = VoiceOptionsAccess.ForHead(MailAccess.Account().GetAccessToken, "Post");
        await options.RefreshAsync(CancellationToken.None);
        if (string.IsNullOrWhiteSpace(options.Value.ApiKey))
        {
            AskBookStore.Save(context, book);
            return;
        }

        var client = new FoundAskClient(MailAccess.Shared, options, HeadCredentialHealth.Store(), line => HeadLog.Warn("FoundAsks", line));
        var today = DateOnly.FromDateTime(DateTime.Now);
        int found = 0, failed = 0;
        foreach (var item in due)
        {
            using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var from = ContactNameResolver.DisplayName(context, item.ContactKey);
            var mail = item.Kind == Codex.Domain.Timeline.TimelineItemKind.Email;
            var (read, ask) = await client.ReadAsync(from, MessageWork.WordsOf(item)!, today, mailOnly: mail, budget.Token);
            if (!read)
            {
                failed++;
                continue;
            }

            if (ask is null)
            {
                book = book.ReadNothing(item.SourceId, now);
                continue;
            }

            found++;
            book = book.Found(ask with
            {
                Id = FoundAsks.IdFor(item.SourceId),
                SourceId = item.SourceId,
                ContactKey = item.ContactKey,
                FoundAt = now,
                Clashed = ask.Work.Kind == WorkKind.Event ? ClashOn(context, ask.Work) : null,
            }, now);
        }

        // Saved under the store's lock against what an answer on the Waiting page did meanwhile.
        AskBookStore.Merge(context, book);
        HeadLog.Info("FoundAsks", $"FOUND ASKS read {due.Count - failed}, {found} found, {failed} failed");
    }

    // Null means nobody could look: the page then says the day hasn't been checked, never that it is clear.
    private static bool? ClashOn(Context context, WorkReading work)
    {
        try
        {
            return ProposedDate.From(new ProposedEvent(work.Title, work.Day!.Value, work.At), CalendarAccess.Day(context, work.Day!.Value)).Clashed;
        }
        catch (Exception e)
        {
            HeadLog.Quiet("FoundAsks", "The day wasn’t read", e);
            return null;
        }
    }
}

/// <summary>The asks waiting and the messages already read, kept in prefs <c>foundAsks</c> under one lock.</summary>
internal static class AskBookStore
{
    private const string PreferencesName = "foundAsks";
    private const string BookKey = "book";
    private static readonly object Gate = new();

    public static AskBook Load(Context context)
    {
        lock (Gate)
        {
            return AskBookCodec.Decode(Prefs(context).GetString(BookKey, null));
        }
    }

    public static void Save(Context context, AskBook book)
    {
        lock (Gate)
        {
            Prefs(context).Edit()!.PutString(BookKey, AskBookCodec.Encode(book))!.Commit();
        }
    }

    /// <summary>A pass's book, keeping whatever was answered while it read: an ask gone from the stored book stays gone.</summary>
    public static void Merge(Context context, AskBook pass)
    {
        lock (Gate)
        {
            var stored = AskBookCodec.Decode(Prefs(context).GetString(BookKey, null));
            var answered = pass.Waiting.Where(ask => stored.Waiting.All(waiting => waiting.Id != ask.Id) && !stored.Unread(ask.SourceId))
                .Select(ask => ask.Id).ToHashSet(StringComparer.Ordinal);
            var merged = pass with { Waiting = [.. pass.Waiting.Where(ask => !answered.Contains(ask.Id))] };
            Prefs(context).Edit()!.PutString(BookKey, AskBookCodec.Encode(merged))!.Commit();
        }
    }

    /// <summary>The owner answered an ask: added, or not now. It leaves the Waiting page for good.</summary>
    public static void Answer(Context context, string id)
    {
        lock (Gate)
        {
            var book = AskBookCodec.Decode(Prefs(context).GetString(BookKey, null)).Answered(id, DateTimeOffset.UtcNow);
            Prefs(context).Edit()!.PutString(BookKey, AskBookCodec.Encode(book))!.Commit();
        }
    }

    private static ISharedPreferences Prefs(Context context) =>
        context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;
}
