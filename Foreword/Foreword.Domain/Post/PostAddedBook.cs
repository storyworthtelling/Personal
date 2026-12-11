using System.Text.Json;

namespace Foreword.Domain.Post;

/// <summary>
/// One thing Post put on a calendar or Index changed from a statement, as a plain line, with the id of the change it comes from and
/// which app's list it belongs to (each app's list replaces only its own).
/// </summary>
public sealed record PostAddedLine(string Id, string Text, string Source = PostAddedSources.Post);

/// <summary>The changes a printed page offered a box for, in the order of its numbers (the first is box 1).</summary>
public sealed record ShownPostLines(DateOnly Date, IReadOnlyList<string> Ids);

public static class PostAddedSources
{
    // not copy: wire names of the two senders
    public const string Post = "post";
    public const string Index = "index";

    public static bool Known(string? source) => source is Post or Index;
}

/// <summary>
/// What Post has told this phone it added or changed, waiting for the next morning's page. Post sends its whole recent list each
/// time, so a new list replaces what is waiting (an undone change drops out) and a line already printed is never waiting again.
/// </summary>
public sealed record PostAddedBook(IReadOnlyList<PostAddedLine> Pending, IReadOnlyDictionary<string, DateTimeOffset> PrintedIds, ShownPostLines? LastShown = null)
{
    public const int MostPending = 40;
    public const int MostText = 120;
    public static readonly TimeSpan KeepPrinted = TimeSpan.FromDays(30);

    public static PostAddedBook Empty { get; } = new([], new Dictionary<string, DateTimeOffset>());

    public PostAddedBook Accept(IReadOnlyList<PostAddedLine> lines, DateTimeOffset now) => Accept(PostAddedSources.Post, lines, now);

    /// <summary>A sender's new list replaces what that sender had waiting and leaves the other's alone.</summary>
    public PostAddedBook Accept(string source, IReadOnlyList<PostAddedLine> lines, DateTimeOffset now) => this with
    {
        Pending = [.. Pending.Where(line => line.Source != source), .. lines
            .Select(line => line with { Source = source })
            .Where(line => !string.IsNullOrWhiteSpace(line.Id) && !string.IsNullOrWhiteSpace(line.Text) && !PrintedIds.ContainsKey(line.Id))
            .DistinctBy(line => line.Id)
            .Take(MostPending)
            .Select(line => line with { Text = line.Text.Length <= MostText ? line.Text : line.Text[..(MostText - 1)] + "…" })],
    };

    public PostAddedBook Printed(IEnumerable<string> ids, DateTimeOffset now)
    {
        var done = ids.ToHashSet();
        var printed = new Dictionary<string, DateTimeOffset>(PrintedIds);
        foreach (var id in done)
        {
            printed[id] = now;
        }

        return this with { Pending = Pending.Where(line => !done.Contains(line.Id)).ToList(), PrintedIds = printed };
    }

    /// <summary>The numbered boxes a page carried, so the next morning's read of that page knows which change each one meant.</summary>
    public PostAddedBook Shown(DateOnly date, IReadOnlyList<string> undoableIds) => this with { LastShown = new ShownPostLines(date, undoableIds) };

    public ShownPostLines? ShownOn(DateOnly date) => LastShown is { } shown && shown.Date == date ? shown : null;

    /// <summary>Forgotten once its page has been read, so a page is never read twice.</summary>
    public PostAddedBook ReadBack() => this with { LastShown = null };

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
