using Codex.Domain.Books;
using Storyworthtelling.Time;

namespace Foreword.Domain.Reading;

/// <summary>What is scanned for one chapter, and which day each book is read on.</summary>
/// <param name="ChapterPages">How long the chapter itself is, or 0 when it isn't scanned.</param>
/// <param name="Days">The commentaries that say something about it.</param>
/// <param name="Silent">The ones about its book of the Bible that say nothing about this chapter.</param>
/// <param name="Unplaced">Commentaries nothing in them says what they are about.</param>
public sealed record ChapterPlan(ReadingPlace Place, StudyBook? Bible, int ChapterPages, TwoDays Days, IReadOnlyList<StudyBook> Silent, IReadOnlyList<StudyBook> Unplaced)
{
    public bool HasDay(int day) => (day == 1 && ChapterPages > 0) || Days.On(day).Count > 0;

    public int Pages(int day) => (day == 1 ? ChapterPages : 0) + Days.On(day).Sum(book => book.Pages);

    public IEnumerable<StudyBook> Commentaries => Days.One.Concat(Days.Two).Select(book => book.Book).Concat(Silent);
}

/// <summary>One row of a day on the commentaries screen.</summary>
/// <param name="Id">The book, which can be moved, or null for the Bible and for one that isn't scanned.</param>
public sealed record StudyRow(string? Id, string Name, string About, int Pages);

/// <summary>The words of the phone's reading screens (the owner's approved boards 8 to 11).</summary>
public static class ReadingWords
{
    private const string NotScanned = "Not scanned yet";

    private static readonly int FirstOfTheNew = BibleCanon.Books.ToList().FindIndex(book => book.Name == "Matthew"); // not copy: a name

    /// <summary>The line under where the owner is.</summary>
    public static string Where(ChapterPlan plan)
    {
        var moves = "It moves on when you check Read Bible.";
        return (plan.HasDay(1), plan.HasDay(2)) switch
        {
            (true, true) => $"{(plan.Place.Day == 1 ? "Day one" : "Day two")} of two. {moves}",
            (false, false) => $"Nothing is scanned for it yet, so nothing prints. Scan it in Plate, or change your place.",
            _ => $"One day’s reading. {moves}",
        };
    }

    /// <summary>"Wright, 9 pages · Tyndale, Newer, 14 pages".</summary>
    public static string Day(ChapterPlan plan, int day)
    {
        var books = plan.Days.On(day).Select(book => $"{Name(book.Book)}, {Quantities.Count(book.Pages, "page")}");
        return string.Join(" · ", day == 1 && plan.ChapterPages > 0 ? books.Prepend($"The chapter, {Quantities.Count(plan.ChapterPages, "page")}") : books);
    }

    /// <summary>The status line of the commentaries screen.</summary>
    public static string Status(ChapterPlan plan)
    {
        var missing = Missing(plan).Count + (plan.ChapterPages == 0 ? 1 : 0);
        return missing == 0 ? "Everything is scanned" : $"{Quantities.Number(missing)} not scanned yet";
    }

    public static IReadOnlyList<StudyRow> Rows(ChapterPlan plan, int day)
    {
        var rows = new List<StudyRow>();
        if (day == 1)
        {
            rows.Add(new StudyRow(null, plan.Bible?.Title ?? "Your Bible", plan.ChapterPages == 0 ? NotScanned : $"The text and its notes, {Quantities.Count(plan.ChapterPages, "page")}", plan.ChapterPages));
        }

        var missing = Missing(plan);
        rows.AddRange(missing.Where(kind => kind == (day == 1 ? CommentaryKind.McKnight : CommentaryKind.Wright)).Select(kind => new StudyRow(null, kind.ToString(), NotScanned, 0)));
        rows.AddRange(plan.Days.On(day).Select(book => new StudyRow(book.Book.Id, Name(book.Book), Which(plan, book.Book) + Quantities.Count(book.Pages, "page"), book.Pages)));
        rows.AddRange(missing.Where(kind => day == 2 && kind == CommentaryKind.Tyndale).Select(kind => new StudyRow(null, kind.ToString(), NotScanned, 0)));
        return rows;
    }

    /// <summary>The books about this part of the Bible that have nothing to print for the chapter.</summary>
    public static IReadOnlyList<StudyRow> SilentRows(ChapterPlan plan) =>
        [.. plan.Silent.Select(book => new StudyRow(null, Name(book), $"Nothing found on chapter {Quantities.Number(plan.Place.Chapter)}", 0))];

    // McKnight and Wright wrote on the New Testament; a Tyndale there is for every book.
    private static List<CommentaryKind> Missing(ChapterPlan plan)
    {
        var held = plan.Commentaries.Select(book => book.Kind).ToHashSet();
        CommentaryKind[] wanted = plan.Place.Book >= FirstOfTheNew ? [CommentaryKind.McKnight, CommentaryKind.Wright, CommentaryKind.Tyndale] : [CommentaryKind.Tyndale];
        return [.. wanted.Where(kind => !held.Contains(kind))];
    }

    private static string Name(StudyBook book) => book is { Kind: CommentaryKind.Tyndale, Surname.Length: > 0 } ? $"{book.Label}, {book.Surname}" : book.Label;

    private static string Which(ChapterPlan plan, StudyBook book)
    {
        if (book.Kind != CommentaryKind.Tyndale)
        {
            return "";
        }

        var all = plan.Days.One.Concat(plan.Days.Two).Select(held => held.Book).Where(held => held.Kind == CommentaryKind.Tyndale).ToList();
        return all.Count == 1 ? "The only one, "
            : all.Count == 2 && all.All(held => held.Written is not null) ? all.All(held => held.Written >= book.Written) ? "The older one, " : "The newer one, "
            : book.Written is { } year ? $"From {year.ToString(System.Globalization.CultureInfo.InvariantCulture)}, " : "";
    }
}
