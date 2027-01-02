using System.Globalization;

namespace Codex.Domain.Books;

/// <summary>One book in the Library, as Drive has it.</summary>
/// <param name="Shelf">The series or the author, or empty for a book on its genre's own shelf.</param>
public sealed record ShelvedBook(string Id, string Name, string Genre, string Shelf);

/// <param name="Depth">0 for a genre, 1 for a shelf, 2 for a book.</param>
public sealed record LibraryRow(int Depth, string Text, bool JustIn);

/// <summary>
/// Where a book goes in Drive (owner's ruling): its genre, then the series where several authors share one, otherwise the
/// author.
/// </summary>
public static class LibraryShelf
{
    public const string Folder = "Library";

    // What the folder and each book in it are known by, wherever the owner moves them. Properties every app can read, since
    // Foreword looks for the books too. Frozen.
    // not copy: Drive properties
    public const string FolderMark = "plate.library";
    public const string BookKey = "swtLibrary";
    public const string BookMark = "book";
    public const string GenreKey = "swtGenre";
    public const string ShelfKey = "swtShelf";

    public const string Unsorted = "Unsorted";

    /// <summary>The folders from the top of My Drive down.</summary>
    public static IReadOnlyList<string> Folders(BookCard card) =>
        [.. new[] { Folder, card.Genre.Length > 0 ? card.Genre : Unsorted, ShelfOf(card) }.Where(name => name.Length > 0)];

    public static string ShelfOf(BookCard card) => card.OnSeriesShelf ? card.Series : card.Author.Length > 0 ? BookWords.Filed(card.Author) : "";

    /// <summary>"2 · The Harbor Winter · Mara Lind" in a series of several authors, and the title alone on an author's own shelf.</summary>
    public static string NameOf(BookCard card)
    {
        var title = card.Title.Length > 0 ? card.Title : "A scanned book";
        var volume = card.Volume is { } number && card.Series.Length > 0 ? $"{number.ToString(CultureInfo.InvariantCulture)} · " : "";
        return $"{volume}{title}{(card.OnSeriesShelf && card.Author.Length > 0 ? $" · {card.Author}" : "")}";
    }

    /// <summary>The Library written out: genres and shelves by name, a series in its order.</summary>
    public static IReadOnlyList<LibraryRow> Rows(IEnumerable<ShelvedBook> books, string? justIn)
    {
        var rows = new List<LibraryRow>();
        foreach (var genre in books.GroupBy(book => book.Genre, StringComparer.OrdinalIgnoreCase).OrderBy(genre => genre.Key, StringComparer.OrdinalIgnoreCase))
        {
            rows.Add(new LibraryRow(0, genre.Key, false));
            foreach (var shelf in genre.GroupBy(book => book.Shelf, StringComparer.OrdinalIgnoreCase).OrderBy(shelf => shelf.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (shelf.Key.Length > 0)
                {
                    rows.Add(new LibraryRow(1, shelf.Key, false));
                }
                rows.AddRange(shelf.OrderBy(book => VolumeOf(book.Name)).ThenBy(book => book.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(book => new LibraryRow(2, book.Name, book.Id == justIn)));
            }
        }
        return rows;
    }

    private static int VolumeOf(string name) => int.TryParse(name.Split(" · ")[0], NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : int.MaxValue;
}
