using System.Text.Json;

namespace Codex.Domain.Books;

/// <summary>A held book and its pages' readings, written down. What doesn't read back is null, never a guess.</summary>
public static class HeldBookCodec
{
    private sealed record StoredBook(string Id, DateTime StartedAt, BookCard Card, List<HeldPage> Pages, DriveScan? Scan = null);

    // One word to a row, since a study Bible has a million of them.
    private sealed record StoredPage(double Width, double Height, List<StoredLine> Lines, List<double[]>? Pictures, List<double[]>? Rules = null);

    private sealed record StoredLine(double Size, double Foot, double Capital, bool Guessed, List<string[]> Words, List<double[]> Boxes);

    public static string Write(HeldBook book) =>
        JsonSerializer.Serialize(new StoredBook(book.Id, book.StartedAt, book.Card, [.. book.Pages], book.Scan));

    public static HeldBook? Read(string? text) =>
        Parse<StoredBook>(text) is { Id.Length: > 0, Card: { Title: not null, Author: not null, Genre: not null, Series: not null }, Pages: { } pages } stored
        && pages.All(page => page is { Id.Length: > 0, Numbers: not null })
            ? new HeldBook(stored.Id, stored.StartedAt, stored.Card, pages, stored.Scan is { File: not null, Name: not null } ? stored.Scan : null)
            : null;

    public static string WritePage(ReadPage page) => JsonSerializer.Serialize(new StoredPage(page.Width, page.Height,
        page.Lines.Select(line => new StoredLine(line.Size, line.Foot, line.CapitalFoot, line.SizeGuessed,
            line.Words.Select(word => new[] { word.Text, word.Lead, word.Trail }).ToList(),
            line.Words.Select(word => new[] { word.Box.Left, word.Box.Top, word.Box.Right, word.Box.Bottom, word.Sure }).ToList())).ToList(),
        page.Pictures.Select(picture => new[] { picture.Left, picture.Top, picture.Right, picture.Bottom }).ToList(),
        page.Rules.Select(rule => new[] { rule.Left, rule.LeftAt, rule.Right, rule.RightAt }).ToList()));

    public static ReadPage? ReadPage(string? text)
    {
        if (Parse<StoredPage>(text) is not { Lines: { } lines } stored
            || lines.Any(line => line is not { Words.Count: > 0, Boxes: not null } || line.Words.Count != line.Boxes.Count
                || line.Words.Any(word => word is not { Length: 3 }) || line.Boxes.Any(box => box is not { Length: 5 }))
            || (stored.Pictures ?? []).Concat(stored.Rules ?? []).Any(four => four is not { Length: 4 }))
        {
            return null;
        }
        return new ReadPage(stored.Width, stored.Height,
            lines.Select(line => new ReadLine(
                line.Words.Zip(line.Boxes, (word, box) => new ReadWord(word[0], new Box(box[0], box[1], box[2], box[3]), word[1], word[2], box[4])).ToList(),
                line.Size, line.Foot, line.Capital, line.Guessed)).ToList(),
            (stored.Pictures ?? []).Select(picture => new Box(picture[0], picture[1], picture[2], picture[3])).ToList())
        {
            Rules = (stored.Rules ?? []).Select(rule => new PageRule(rule[0], rule[1], rule[2], rule[3])).ToList(),
        };
    }

    private static T? Parse<T>(string? text) where T : class
    {
        try
        {
            return string.IsNullOrWhiteSpace(text) ? null : JsonSerializer.Deserialize<T>(text);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
