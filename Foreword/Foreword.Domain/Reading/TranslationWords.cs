using System.Globalization;
using Codex.Domain.Books;
using Storyworthtelling.Time;

namespace Foreword.Domain.Reading;

/// <summary>The words of the phone's screens once the Bible is read in Hebrew and Greek (the owner's approved boards 5 to 8).</summary>
public static class TranslationWords
{
    /// <summary>Under the chapter's name: how far it is, and when it moves on.</summary>
    public static string Where(TranslationChapter chapter) =>
        $"{(chapter.Unread ? Unopened : chapter.Progress)}\nIt moves on when every verse has a translation. Nothing is due.";

    /// <summary>"Hebrew and Septuagint, from verse 3".</summary>
    public static string Tomorrow(TranslationChapter chapter) =>
        !chapter.Unread && chapter.FirstLeft is { } verse ? $"{chapter.Text.Languages}, from verse {Quantities.Number(verse)}" : chapter.Text.Languages;

    /// <summary>"Tyndale and Alter", a name once however many of its books there are.</summary>
    public static string Names(IEnumerable<StudyBook> books) => string.Join(" and ", books.Select(book => book.Label).Distinct());

    /// <summary>"Genesis 1 · 5 of 31 verses".</summary>
    public static string Status(TranslationChapter chapter) => chapter.Unread ? Unopened
        : $"{BibleCanon.Books[chapter.Text.Book].Chapter(chapter.Text.Chapter)} · {Quantities.Number(chapter.Done)} of {Quantities.Count(chapter.Text.Verses.Count, "verse")}";

    /// <summary>The chapter's verses with something written on them.</summary>
    public static IReadOnlyList<VerseTranslation> Written(TranslationChapter chapter) =>
        [.. chapter.Written.Where(verse => verse.Chapter == chapter.Text.Chapter).OrderBy(verse => verse.Verse)];

    /// <summary>What is said under a verse: "One word to check", "Not finished", or nothing.</summary>
    public static string Under(VerseTranslation verse) => string.Join(" · ", new[]
    {
        !verse.IsRead ? "Not read yet" : verse.Typed!.Unsure.Count switch { 0 => "", 1 => "One word to check", var words => $"{Quantities.Number(words)} words to check" },
        verse.NotFinished ? "Not finished" : "",
    }.Where(said => said.Length > 0));

    /// <summary>"Verses 6 to 31 are waiting for you."</summary>
    public static string Waiting(TranslationChapter chapter)
    {
        if (chapter.Unread)
        {
            return "";
        }

        var written = Written(chapter).Select(verse => verse.Verse).ToHashSet();
        var left = Runs(chapter.Text.Verses.Select(verse => verse.Verse).Where(verse => !written.Contains(verse)));
        if (left.Count == 0)
        {
            return "Every verse has a translation.";
        }

        var said = left.Select(run => run.First == run.Last ? Number(run.First) : $"{Number(run.First)} to {Number(run.Last)}").ToList();
        var all = said.Count == 1 ? said[0] : $"{string.Join(", ", said.SkipLast(1))} and {said[^1]}";
        return left is [var only] && only.First == only.Last ? $"Verse {all} is waiting for you." : $"Verses {all} are waiting for you.";
    }

    /// <summary>The first verse with a word to check.</summary>
    public static int? ToCheck(TranslationChapter chapter) => Written(chapter).FirstOrDefault(IsToCheck)?.Verse;

    /// <summary>The verse after this one: the next with a word to check, from the top again if need be, else the next written.</summary>
    public static int? Next(TranslationChapter chapter, int verse)
    {
        var others = Written(chapter).Where(written => written.Verse != verse).ToList();
        var after = others.Where(written => written.Verse > verse).ToList();
        return (after.FirstOrDefault(IsToCheck) ?? others.FirstOrDefault(IsToCheck) ?? after.FirstOrDefault())?.Verse;
    }

    /// <summary>"Genesis 1:1–2", the verses with something written on them.</summary>
    public static string Place(TranslationChapter chapter)
    {
        var runs = Runs(Written(chapter).Select(verse => verse.Verse));
        return runs.Count == 0 ? "Nothing written yet"
            : PenPlaces.Verse(chapter.Text.Book, chapter.Text.Chapter, runs[0].First) + string.Join(", ", runs.Select((run, at) => (at == 0 ? "" : Number(run.First)) + (run.First == run.Last ? "" : $"–{Number(run.Last)}")));
    }

    /// <summary>"Written Thu, March 8".</summary>
    public static string When(VerseTranslation verse) => verse.Days.Count == 0 ? ""
        : $"{(verse.Days.Count == 1 ? "Written" : "Last written")} {verse.Days.Max(day => day.Date).ToString("ddd, MMMM d", CultureInfo.InvariantCulture)}";

    /// <summary>A book's chapters with something written in them: "Genesis 1, 31 verses".</summary>
    public static IReadOnlyList<(int Chapter, string Said)> Chapters(int book, IReadOnlyList<VerseTranslation> written) =>
        [.. written.GroupBy(verse => verse.Chapter).OrderBy(chapter => chapter.Key).Select(chapter => (chapter.Key, $"{BibleCanon.Books[book].Chapter(chapter.Key)}, {Quantities.Count(chapter.Count(), "verse")}"))];

    /// <summary>The chapter to open at: the one being translated once it is begun, else the last one written in.</summary>
    public static int Opens(IReadOnlyList<VerseTranslation> written, int here) => written.Any(verse => verse.Chapter == here) ? here
        : written.Where(verse => verse.Days.Count > 0).MaxBy(verse => verse.Days.Max(day => day.Date))?.Chapter ?? here;

    public static IReadOnlyList<string> Books { get; } = [.. BibleCanon.Books.Select(book => book.Name)];

    private const string Unopened = "What you’ve translated couldn’t be opened.";

    private static bool IsToCheck(VerseTranslation verse) => verse.Typed is { Unsure.Count: > 0 };

    private static string Number(int value) => Quantities.Number(value);

    private static List<(int First, int Last)> Runs(IEnumerable<int> verses)
    {
        var runs = new List<(int First, int Last)>();
        foreach (var verse in verses)
        {
            if (runs.Count > 0 && runs[^1].Last == verse - 1)
            {
                runs[^1] = (runs[^1].First, verse);
            }
            else
            {
                runs.Add((verse, verse));
            }
        }

        return runs;
    }
}
