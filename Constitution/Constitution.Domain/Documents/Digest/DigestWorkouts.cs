using System.Globalization;
using Constitution.Domain.Workouts;
using Storyworthtelling.Time;

namespace Constitution.Domain.Documents;

/// <summary>A day's square on the digest: filled for a done day, open for a skip, nothing on a rest day.</summary>
public enum DigestMark
{
    None,
    Filled,
    Open,
}

public sealed record DigestDay(DateOnly Day, DigestMark Mark, DigestSession? Session);

public sealed record DigestWorkoutsSummary(
    int Done, int Planned, int DoneMinutes, int PlannedMinutes, IReadOnlyList<DigestDay> Days, string Headline, IReadOnlyList<string> Moved)
{
    /// <summary>The watch beside the ink (P14 W-8.1.2), printed under "Watch and page".</summary>
    public IReadOnlyList<string> Watch { get; init; } = [];
}

/// <summary>
/// Page 1 of the Saturday digest (C-2.6.1, book p.10): done against planned as a count and minutes, the week day by
/// day, and what moved in sentences. A count and minutes only: no streak, no percentage, no comparison with anyone.
/// A planned session that was not read (nothing came back for it) shows an open square and is not counted done; the
/// digest does not call it a skip, it just does not claim it. Under it, "Watch and page": where the watch and the ink disagree, a calm
/// line each (P14 W-8.1.2), as many as the page holds and then a count of the rest; the ink stays the record.
/// </summary>
public static class DigestWorkouts
{
    public static DigestWorkoutsSummary Summarise(DigestWorkoutWeek week)
    {
        ArgumentNullException.ThrowIfNull(week);
        var days = new List<DigestDay>();
        for (var offset = 0; offset < 7; offset++)
        {
            var day = week.WeekStart.AddDays(offset);
            var session = week.Sessions.FirstOrDefault(item => item.Day == day);
            var mark = session is null ? DigestMark.None : session.Outcome == SessionOutcome.Done ? DigestMark.Filled : DigestMark.Open;
            days.Add(new DigestDay(day, mark, session));
        }

        var done = week.Sessions.Where(item => item.Outcome == SessionOutcome.Done).ToList();
        var doneMinutes = done.Sum(item => item.PlannedMinutes);
        var plannedMinutes = week.Sessions.Sum(item => item.PlannedMinutes);
        var headline = string.Create(
            CultureInfo.InvariantCulture,
            $"{done.Count} of {week.Sessions.Count} workouts done · {doneMinutes} of {plannedMinutes} minutes");
        return new DigestWorkoutsSummary(done.Count, week.Sessions.Count, doneMinutes, plannedMinutes, days, headline, week.Moved) { Watch = week.WatchLines };
    }

    public static InkPageLayout Page(DigestWorkoutsSummary summary, DateOnly saturday, int number, int pages)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var draft = new PageDraft("Workouts");
        draft.Kicker($"Saturday digest · {number} of {pages}");
        draft.Line(PrintedRole.Strong, PageDraft.Left, 96f, PageDraft.ColumnWidth, summary.Headline, name: "headline");

        var baseline = 140f;
        var filled = 0;
        var open = 0;
        foreach (var day in summary.Days.Where(item => item.Mark != DigestMark.None))
        {
            var session = day.Session!;
            var name = day.Mark == DigestMark.Filled ? $"mark-filled-{++filled}" : $"mark-open-{++open}";
            var role = day.Mark == DigestMark.Filled ? PrintedRole.MarkFilled : PrintedRole.MarkOpen;
            draft.Add(new PrintedItem(name, role, new InkRect(PageDraft.Left, baseline - 11f, 12f, 12f), null, null));
            draft.Line(PrintedRole.Label, PageDraft.Left + 20f, baseline, 40f, day.Day.ToString("ddd", CultureInfo.InvariantCulture));
            var text = $"{session.Name} · {session.PlannedMinutes} min" + (string.IsNullOrWhiteSpace(session.RatingSummary) ? "" : $" · {session.RatingSummary}");
            draft.Line(PrintedRole.Body, PageDraft.Left + 66f, baseline, PageDraft.ColumnWidth - 66f, text);
            baseline += 30f;
        }

        if (summary.Moved.Count > 0)
        {
            baseline += 14f;
            draft.Line(PrintedRole.Label, PageDraft.Left, baseline, PageDraft.ColumnWidth, "What moved");
            baseline += 20f;
            var moved = 0;
            foreach (var sentence in summary.Moved)
            {
                foreach (var line in PageText.Wrap(sentence, PageText.BodyColumnChars))
                {
                    draft.Line(PrintedRole.Body, PageDraft.Left, baseline, PageDraft.ColumnWidth, line, name: $"moved-{++moved}");
                    baseline += 16f;
                }
            }
        }

        baseline = WatchAndPage(draft, summary.Watch, baseline);

        PageDraft.RequireRoom(baseline, PageDraft.NotesBottom - 20f, "The digest’s workouts page");
        draft.NotesColumn();
        draft.Footer("Digest", saturday.ToDateTime(TimeOnly.MinValue), number, pages);
        return draft.ToLayout();
    }

    private const float LineStep = 16f;

    // The watch's lines fill what room is left above the notes margin's foot; past it, one line counts the rest. Words only.
    private static float WatchAndPage(PageDraft draft, IReadOnlyList<string> sentences, float baseline)
    {
        if (sentences.Count == 0)
        {
            return baseline;
        }

        var floor = PageDraft.NotesBottom - 20f;
        var top = baseline + 14f + 20f;
        if (top + LineStep > floor)
        {
            return baseline;
        }

        draft.Line(PrintedRole.Label, PageDraft.Left, baseline + 14f, PageDraft.ColumnWidth, "Watch and page");
        baseline = top;
        var printed = 0;
        var used = 0;
        foreach (var sentence in sentences)
        {
            var lines = PageText.Wrap(sentence, PageText.BodyColumnChars);
            var rest = sentences.Count - used - 1;
            var room = rest > 0 ? floor - LineStep : floor;
            if (baseline + LineStep * lines.Count > room)
            {
                break;
            }

            foreach (var line in lines)
            {
                draft.Line(PrintedRole.Body, PageDraft.Left, baseline, PageDraft.ColumnWidth, line, name: $"watch-{++printed}");
                baseline += LineStep;
            }

            used++;
        }

        if (used < sentences.Count)
        {
            var count = Quantities.Count(sentences.Count - used, "more difference");
            draft.Line(PrintedRole.Body, PageDraft.Left, baseline, PageDraft.ColumnWidth, $"{count} between the watch and the page.", name: $"watch-{++printed}");
            baseline += LineStep;
        }

        return baseline;
    }
}
