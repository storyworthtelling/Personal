using System.Text.Json;

namespace Foreword.Domain.Post;

/// <summary>One thing Post put on a calendar, as a plain line, with the id of the change it comes from.</summary>
public sealed record PostAddedLine(string Id, string Text);

/// <summary>
/// What Post has told this phone it added or changed, waiting for the next morning's page. Post sends its whole recent list each
/// time, so a new list replaces what is waiting (an undone change drops out) and a line already printed is never waiting again.
/// </summary>
public sealed record PostAddedBook(IReadOnlyList<PostAddedLine> Pending, IReadOnlyDictionary<string, DateTimeOffset> PrintedIds)
{
    public const int MostPending = 40;
    public const int MostText = 120;
    public static readonly TimeSpan KeepPrinted = TimeSpan.FromDays(30);

    public static PostAddedBook Empty { get; } = new([], new Dictionary<string, DateTimeOffset>());

    public PostAddedBook Accept(IReadOnlyList<PostAddedLine> lines, DateTimeOffset now) => this with
    {
        Pending = lines
            .Where(line => !string.IsNullOrWhiteSpace(line.Id) && !string.IsNullOrWhiteSpace(line.Text) && !PrintedIds.ContainsKey(line.Id))
            .DistinctBy(line => line.Id)
            .Take(MostPending)
            .Select(line => line with { Text = line.Text.Length <= MostText ? line.Text : line.Text[..(MostText - 1)] + "…" })
            .ToList(),
    };

    public PostAddedBook Printed(IEnumerable<string> ids, DateTimeOffset now)
    {
        var done = ids.ToHashSet();
        var printed = new Dictionary<string, DateTimeOffset>(PrintedIds);
        foreach (var id in done)
        {
            printed[id] = now;
        }

        return new(Pending.Where(line => !done.Contains(line.Id)).ToList(), printed);
    }

    public PostAddedBook Prune(DateTimeOffset now) =>
        this with { PrintedIds = PrintedIds.Where(pair => now - pair.Value <= KeepPrinted).ToDictionary(pair => pair.Key, pair => pair.Value) };
}

public static class PostAddedBookCodec
{
    public static string Encode(PostAddedBook book) => JsonSerializer.Serialize(book);

    /// <summary>The book, or an empty one for nothing or something unreadable: the worst a lost book does is print a line twice.</summary>
    public static PostAddedBook Decode(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
        {
            return PostAddedBook.Empty;
        }

        try
        {
            return JsonSerializer.Deserialize<PostAddedBook>(stored) ?? PostAddedBook.Empty;
        }
        catch (JsonException)
        {
            return PostAddedBook.Empty;
        }
    }
}
