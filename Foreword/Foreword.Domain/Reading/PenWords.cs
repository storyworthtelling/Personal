using System.Globalization;
using Foreword.Domain.Prayer;
using Storyworthtelling.Time;

namespace Foreword.Domain.Reading;

/// <summary>One row of the phone's notes screen: a note, or a day's marks on the words of one part of the reading.</summary>
/// <param name="Strokes">None for marks, which mean nothing away from their words.</param>
public sealed record PenRow(string Title, string About, IReadOnlyList<PenStroke> Strokes, IReadOnlyList<string> Ids);

/// <summary>A chapter that has notes, and how many: "3 notes and 2 marks".</summary>
public sealed record PenChapter(int Book, int Chapter, string Name, string About);

/// <summary>The words of the notes screen (the owner's approved board 12).</summary>
public static class PenWords
{
    /// <summary>"3 notes on one chapter".</summary>
    public static string Line(IReadOnlyList<PenNote> notes)
    {
        var chapters = notes.Select(note => (note.Book, note.Chapter)).Distinct().Count();
        return notes.Count == 0 ? "What you write on the reading pages is kept here"
            : $"{Said(notes)} on {(chapters == 1 ? "one chapter" : Quantities.Count(chapters, "chapter"))}";
    }

    /// <summary>Why the notes can't be shown, or null when they can.</summary>
    public static string? Trouble(PrayerArchiveStatus status) => status switch
    {
        PrayerArchiveStatus.WrongPassphrase => "Your notes wouldn’t open with the passphrase in Settings.",
        PrayerArchiveStatus.Corrupt => "Your notes in Drive couldn’t be read. Nothing was changed.",
        _ => null,
    };

    /// <summary>The chapters with something written on them, the one last written on first.</summary>
    public static IReadOnlyList<PenChapter> Chapters(IReadOnlyList<PenNote> notes) => [.. notes.GroupBy(note => (note.Book, note.Chapter))
        .OrderByDescending(chapter => chapter.Max(note => note.Date))
        .Select(chapter => new PenChapter(chapter.Key.Book, chapter.Key.Chapter, PenPlaces.Verse(chapter.Key.Book, chapter.Key.Chapter, 0), Said([.. chapter])))];

    /// <summary>"1 Corinthians 14, 3 notes".</summary>
    public static string Choice(PenChapter chapter) => $"{chapter.Name}, {chapter.About}";

    /// <summary>One chapter's, in the order they were written, the marks of each day after its notes.</summary>
    public static IReadOnlyList<PenRow> Rows(IReadOnlyList<PenNote> notes, PenChapter chapter) => [.. notes.Where(note => note.Book == chapter.Book && note.Chapter == chapter.Chapter)
        .GroupBy(note => note.Date).OrderBy(day => day.Key)
        .SelectMany(day => day.Where(note => !note.OnText).OrderBy(note => note.Kind == PenKind.Commentary).ThenBy(note => note.At.Verse).ThenBy(note => note.At.Nth)
            .Select(note => new PenRow(note.Place, Day(note.Date), note.Strokes, [note.Id]))
            .Concat(day.Where(note => note.OnText).GroupBy(note => (note.Kind, note.Source)).Select(marks => new PenRow(
                Quantities.Count(marks.Count(), "mark on the words", "marks on the words"), marks.Key.Kind == PenKind.Commentary ? $"{marks.Key.Source} · {Day(day.Key)}" : Day(day.Key), [], [.. marks.Select(mark => mark.Id)]))))];

    private static string Said(IReadOnlyList<PenNote> notes)
    {
        var (written, marks) = (notes.Count(note => !note.OnText), notes.Count(note => note.OnText));
        return marks == 0 ? Quantities.Count(written, "note") : written == 0 ? Quantities.Count(marks, "mark") : $"{Quantities.Count(written, "note")} and {Quantities.Count(marks, "mark")}";
    }

    private static string Day(DateOnly date) => date.ToString("ddd, MMM d, yyyy", CultureInfo.InvariantCulture);
}
