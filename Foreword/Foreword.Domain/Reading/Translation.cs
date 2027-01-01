using System.Globalization;
using Storyworthtelling.Time;

namespace Foreword.Domain.Reading;

/// <summary>What the owner wrote on one verse's lines on one day, in points from the corner of the lines.</summary>
public sealed record VerseInk(int Book, int Chapter, int Verse, DateOnly Date, IReadOnlyList<PenStroke> Strokes)
{
    public override string ToString() => VerseTranslation.Withheld;
}

/// <summary>
/// The owner's translation of a verse, in their own hand. It is changed by striking and writing again, so what was written
/// each day is added to the rest.
/// </summary>
/// <param name="NotFinished">The owner said so, which keeps the chapter on it.</param>
public sealed record VerseTranslation(int Chapter, int Verse, IReadOnlyList<VerseInk> Days, bool NotFinished = false)
{
    public const string Withheld = "[a translation, withheld]"; // not copy: what a log would say

    /// <summary>What it says as text, once it has been read or typed.</summary>
    public TypedVerse? Typed { get; init; }

    /// <summary>Nothing was written on it since its text was made.</summary>
    public bool IsRead => Typed is { } typed && typed.Strokes >= Strokes.Count();

    public IEnumerable<PenStroke> Strokes => Days.SelectMany(day => day.Strokes);

    public bool IsDone => !NotFinished && Days.Any(day => day.Strokes.Count > 0);

    public override string ToString() => Withheld;

    /// <summary>A book's translations with a page's ink among them. A day can have two sheets, and a sheet can be read twice, so each stroke is added once.</summary>
    public static IReadOnlyList<VerseTranslation> With(IReadOnlyList<VerseTranslation> verses, IEnumerable<VerseInk> ink)
    {
        var held = verses.ToList();
        foreach (var day in ink)
        {
            var at = held.FindIndex(verse => verse.Chapter == day.Chapter && verse.Verse == day.Verse);
            if (at < 0)
            {
                held.Add(new VerseTranslation(day.Chapter, day.Verse, [day]));
            }
            else
            {
                var before = held[at].Days.FirstOrDefault(each => each.Date == day.Date)?.Strokes ?? [];
                var all = day with { Strokes = [.. before, .. day.Strokes.ExceptBy(before.Select(Shape), Shape)] };
                held[at] = held[at] with { Days = [.. held[at].Days.Where(each => each.Date != day.Date).Append(all).OrderBy(each => each.Date)] };
            }
        }

        return [.. held.OrderBy(verse => verse.Chapter).ThenBy(verse => verse.Verse)];
    }

    // To the tenth of a point Drive keeps.
    private static string Shape(PenStroke stroke) =>
        string.Join(' ', stroke.Points.Select(point => string.Create(CultureInfo.InvariantCulture, $"{MathF.Round(point.X / 0.1f):0},{MathF.Round(point.Y / 0.1f):0}")));
}

/// <summary>A chapter in its own languages with what the owner has translated of it.</summary>
/// <param name="Written">Their translations of the whole book of the Bible.</param>
public sealed record TranslationChapter(InterlinearChapter Text, IReadOnlyList<VerseTranslation> Written)
{
    /// <summary>The translations couldn't be opened this morning, so nothing is known of what is done.</summary>
    public bool Unread { get; init; }

    public VerseTranslation? Of(int verse) => Written.FirstOrDefault(held => held.Chapter == Text.Chapter && held.Verse == verse);

    public int Done => Text.Verses.Count(verse => Of(verse.Verse) is { IsDone: true });

    public bool IsDone => !Unread && Done == Text.Verses.Count;

    /// <summary>The first verse left to translate.</summary>
    public int? FirstLeft => Text.Verses.FirstOrDefault(verse => Of(verse.Verse) is not { IsDone: true })?.Verse;

    /// <summary>"2 of 31 verses translated".</summary>
    public string Progress => $"{Quantities.Number(Done)} of {Quantities.Count(Text.Verses.Count, "verse")} translated";

    /// <summary>Its line in the contents.</summary>
    public string About => Unread ? Text.Languages : $"{Text.Languages} · {Progress}";
}

/// <summary>Finds the translations among a page's pen strokes, by the lines they stand on and nothing else.</summary>
public static class TranslationReader
{
    public static IReadOnlyList<VerseInk> Read(PrintedReading printed, IEnumerable<PenPage> pages) =>
    [
        .. from page in pages
           from block in printed.Pages.FirstOrDefault(lines => lines.Page == page.Page)?.Blocks ?? []
           let strokes = page.Strokes.Where(stroke => stroke.Points.Count > 0 && block.Holds(PenReader.Box.Of(stroke.Points).Middle)).ToList()
           where strokes.Count > 0 && !IsATouch(strokes)
           select new VerseInk(block.Book, block.Chapter, block.Verse, printed.Date,
               [.. strokes.Select(stroke => stroke with { Points = [.. PenReader.Drawn(stroke.Points).Select(point => new PenPoint(point.X - block.Left, point.Y - block.Top))] })]),
    ];

    private static bool IsATouch(List<PenStroke> strokes) =>
        strokes.Select(stroke => PenReader.Box.Of(stroke.Points)).Aggregate((a, b) => a.With(b)) is { Width: < PenReader.Speck, Height: < PenReader.Speck };
}
