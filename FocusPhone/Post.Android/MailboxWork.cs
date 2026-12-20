using Android.Views;
using Android.Widget;
using Codex.Domain.Design;
using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Codex.Infrastructure.Post;
using Codex.Ui;
using Codex.Ui.Voice;
using Storyworthtelling.Diagnostics;

namespace Post;

/// <summary>
/// A message turned into a task, an event or a chore (Release 2, the owner's approved boards 8 and 9). The long press offers
/// the three; Claude reads the message back (<see cref="MessageWorkClient"/>); the read-back card lists what it read, and
/// Change edits any line before Add. A task or chore goes to Foreword (<see cref="MessageWorkCourier"/>); an event goes onto
/// the calendar Foreword prints (<see cref="CalendarAccess"/>). Success is the card closing; a failure is a dog-ear.
/// </summary>
public sealed partial class MailboxArea
{
    private Microsoft.Extensions.Options.IOptions<Storyworthtelling.Voice.VoiceOptions>? workOptions;

    // The long press's three ways to make a message into work, for anything with words in it.
    private void AddWorkActions(List<CardAction> actions, TimelineItem item)
    {
        if (MessageWork.WordsOf(item) is null)
        {
            return;
        }

        actions.Add(new CardAction("Make it a task", () => BeginWork(WorkKind.Task, item),
            Detail: "Foreword’s tasks, on the day it’s due"));
        actions.Add(new CardAction("Add to the calendar", () => BeginWork(WorkKind.Event, item),
            Detail: "An event on your calendar"));
        actions.Add(new CardAction("Make it a chore", () => BeginWork(WorkKind.Chore, item),
            Detail: "On the shared list for either of you"));
    }

    private void BeginWork(WorkKind kind, TimelineItem item)
    {
        var words = MessageWork.WordsOf(item)!;
        var from = item.Incoming ? ContactNameResolver.DisplayName(Host, item.ContactKey) : "the owner"; // not copy: a model prompt
        var today = DateOnly.FromDateTime(DateTime.Now);
        ActionCard.ShowBody(Host, Overlay, WorkHeading(kind), null, PaperUi.StatusLine(Host, "Reading the message"));
        Task.Run(async () =>
        {
            var reading = await ReadWorkAsync(kind, from, words, today);
            Host.RunOnUiThread(() => ShowWork(reading, item.SourceId));
        });
    }

    private async Task<WorkReading> ReadWorkAsync(WorkKind kind, string from, string words, DateOnly today)
    {
        try
        {
            if (workOptions is null || string.IsNullOrWhiteSpace(workOptions.Value.ApiKey))
            {
                var options = Codex.Ui.Voice.VoiceOptionsAccess.ForHead(MailAccess.Account().GetAccessToken, "Post");
                await options.RefreshAsync(CancellationToken.None);
                workOptions = options;
            }

            using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var client = new MessageWorkClient(MailAccess.Shared, workOptions, HeadCredentialHealth.Store(),
                line => HeadLog.Warn("MessageWork", line));
            return await client.ReadAsync(kind, from, words, today, budget.Token);
        }
        catch (Exception e)
        {
            HeadLog.Quiet("MessageWork", "The message wasn’t read", e);
            return MessageWork.Read(kind, null, words, today);
        }
    }

    // Board 9: what was read, a line each, then Change and Add.
    private void ShowWork(WorkReading reading, string sourceId, Action? landed = null)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var rows = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        foreach (var (label, value) in MessageWork.Rows(reading, today))
        {
            rows.AddView(Rule());
            var line = new LinearLayout(Host) { Orientation = Orientation.Horizontal };
            var pad = PaperTheme.Dp(Host, DesignTokens.Space.X3);
            line.SetPadding(0, pad, 0, pad);
            line.AddView(PaperUi.Secondary(Host, label), new LinearLayout.LayoutParams(PaperTheme.Dp(Host, DesignTokens.Space.X24), ViewGroup.LayoutParams.WrapContent));
            line.AddView(PaperUi.Body(Host, value), new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
            rows.AddView(line);
        }
        rows.AddView(Rule());

        var detail = reading.Read
            ? (reading.Kind == WorkKind.Event ? "Read from the message. Change anything before it goes on your calendar."
                : "Read from the message. Change anything before it goes to Foreword.")
            : "Change anything before it’s added.";
        var add = reading.Kind switch
        {
            WorkKind.Event when reading.Day is null => new CardButton("Choose a day", () => ChangeDay(reading, sourceId, landed), Primary: true),
            WorkKind.Event => new CardButton("Add to the calendar", () => AddEvent(reading, landed), Primary: true),
            _ => new CardButton("Add to Foreword", () => SendWork(reading, sourceId, landed), Primary: true),
        };
        ActionCard.ShowBody(Host, Overlay, WorkHeading(reading.Kind), detail, rows,
            new CardButton("Change", () => ChangeWork(reading, sourceId, landed)), add);
    }

    private void ChangeWork(WorkReading reading, string sourceId, Action? landed = null)
    {
        var actions = new List<CardAction>
        {
            new("The words", () => ActionCard.AskText(Host, Overlay, "The words", null, "What it says", reading.Title, "Keep", typed =>
            {
                var words = typed.Trim();
                if (words.Length == 0)
                {
                    return "Write a few words first, or tap away to leave them.";
                }
                Host.RunOnUiThread(() => ShowWork(reading with { Title = words }, sourceId, landed));
                return null;
            })),
        };
        if (reading.Kind != WorkKind.Chore)
        {
            actions.Add(new CardAction("The day", () => ChangeDay(reading, sourceId, landed)));
        }
        if (reading.Kind == WorkKind.Task)
        {
            actions.Add(new CardAction("When", () => ActionCard.Show(Host, Overlay, "When", null,
                [.. Enum.GetValues<WorkBand>().Select(band => new CardAction(MessageWork.BandWords(band),
                    () => ShowWork(reading with { Band = band }, sourceId, landed)))])));
        }
        if (reading.Kind == WorkKind.Event)
        {
            actions.Add(new CardAction("The time", () => ActionCard.AskText(Host, Overlay, "The time", "Leave it blank for all day.", "7:00 pm",
                null, "Keep", typed =>
                {
                    if (typed.Trim().Length == 0)
                    {
                        Host.RunOnUiThread(() => ShowWork(reading with { At = null }, sourceId, landed));
                        return null;
                    }
                    if (MessageWork.ParseTime(typed) is not { } at)
                    {
                        return "That time didn’t read. Try 7:00 pm.";
                    }
                    Host.RunOnUiThread(() => ShowWork(reading with { At = at }, sourceId, landed));
                    return null;
                })));
        }
        if (reading.Kind != WorkKind.Event)
        {
            actions.Add(new CardAction("Minutes", () => ActionCard.Show(Host, Overlay, "Minutes", null,
                [.. MessageWork.MinutesOnOffer.Select(minutes => new CardAction(Storyworthtelling.Time.Quantities.Minutes(minutes),
                    () => ShowWork(reading with { Minutes = minutes }, sourceId, landed)))])));
        }

        ActionCard.Show(Host, Overlay, "Change", reading.Title, [.. actions]);
    }

    private void ChangeDay(WorkReading reading, string sourceId, Action? landed = null)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        ActionCard.Show(Host, Overlay, "The day", null,
            [.. MessageWork.DaysOnOffer(today)
                .Where(day => day is not null || reading.Kind != WorkKind.Event)
                .Select(day => new CardAction(MessageWork.DayWords(day, today), () => ShowWork(reading with { Day = day }, sourceId, landed)))]);
    }

    private void AddEvent(WorkReading reading, Action? landed = null)
    {
        ActionCard.Dismiss(Overlay);
        var written = false;
        try
        {
            written = MessageWork.AsEvent(reading) is { } proposal && CalendarAccess.Write(Host, proposal);
        }
        catch (Exception e)
        {
            HeadLog.Quiet("MessageWork", "The event wasn’t written", e);
        }

        FieldNotesStore.Record(Host, notes => notes.WithCalendarWrite(written));
        if (written)
        {
            landed?.Invoke();
        }
        DogEar.SetNotice(Host, Overlay, NoticeKeys.Work, written ? null : new DogEar.Notice(
            "That didn’t reach your calendar.",
            "Post couldn’t write to it. There may be no calendar it’s allowed to add to.",
            PaperTheme.ProblemMark));
    }

    private void SendWork(WorkReading reading, string sourceId, Action? landed = null)
    {
        ActionCard.Dismiss(Overlay);
        var what = reading.Kind == WorkKind.Chore ? "chore" : "task";
        var before = MessageWorkCourier.Send(Host, MessageWork.Payload(reading, sourceId), kept => Host.RunOnUiThread(() =>
        {
            DogEar.SetNotice(Host, Overlay, NoticeKeys.Work, kept ? null : new DogEar.Notice(
                $"The {what} didn’t reach Foreword.",
                "Foreword didn’t keep it. Try again from the message’s long press.",
                PaperTheme.ProblemMark));
            if (kept)
            {
                landed?.Invoke();
            }
        }));
        if (before is { } outcome)
        {
            DogEar.SetNotice(Host, Overlay, NoticeKeys.Work, new DogEar.Notice(
                outcome == ContractSendOutcome.ReceiverAbsent ? "Foreword isn’t on this phone." : $"The {what} didn’t reach Foreword.",
                outcome == ContractSendOutcome.ReceiverAbsent
                    ? $"The {what} needs Foreword to keep it."
                    : "Post couldn’t send it. Diagnostics has the details.",
                PaperTheme.ProblemMark));
        }
    }

    // The keys of the asks behind the fold now, so an answered one is taken away.
    private readonly HashSet<string> askKeys = new(StringComparer.Ordinal);

    // Board 10: each request found in a message waits on the Waiting page as its own row, with Add, Change and Not now.
    // Nothing reaches Foreword or the calendar until Add (or Add on the read-back after Change).
    private void ShowFoundAsks()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var waiting = AskBookStore.Load(Host).Prune(DateTimeOffset.UtcNow).Waiting;
        var keys = waiting.Select(ask => NoticeKeys.Asked + ask.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var gone in askKeys.Where(key => !keys.Contains(key)).ToList())
        {
            DogEar.SetNotice(Host, Overlay, gone, null);
            askKeys.Remove(gone);
        }

        foreach (var ask in waiting)
        {
            var key = NoticeKeys.Asked + ask.Id;
            void Answered()
            {
                AskBookStore.Answer(Host, ask.Id);
                ShowFoundAsks();
            }

            DogEar.SetNotice(Host, Overlay, key, new DogEar.Notice(
                AskWords.Headline(ContactNameResolver.DisplayName(Host, ask.ContactKey)),
                AskWords.Detail(ask, today),
                PaperTheme.PostMark,
                AskWords.Add(ask),
                () =>
                {
                    if (ask.Work.Kind == WorkKind.Event)
                    {
                        AddEvent(ask.Work, Answered);
                    }
                    else
                    {
                        SendWork(ask.Work, ask.SourceId, Answered);
                    }
                },
                ask.FoundAt,
                [
                    new DogEar.NoticeAct("Change", () => ShowWork(ask.Work, ask.SourceId, Answered)),
                    new DogEar.NoticeAct("Not now", Answered),
                ]));
            askKeys.Add(key);
        }
    }

    private static string WorkHeading(WorkKind kind) => kind switch
    {
        WorkKind.Event => "Add to the calendar",
        WorkKind.Chore => "Make it a chore",
        _ => "Make it a task",
    };

    private View Rule()
    {
        var rule = new View(Host);
        rule.SetBackgroundColor(PaperTheme.Hairline);
        rule.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Math.Max(1, PaperTheme.Dp(Host, 1)));
        return rule;
    }
}
