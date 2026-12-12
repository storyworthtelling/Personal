using System.Text.Json;
using System.Text.Json.Serialization;
using Foreword.Domain.Models;

namespace Foreword.Domain.Brief;

/// <summary>One newsletter Post handed over. <see cref="Id"/> is Post's digest, never its source id.</summary>
public sealed record Newsletter(string Id, string Title, string From, DateTimeOffset Received, string Body);

/// <summary>
/// Post's newsletters, kept on this phone until a morning brief prints them (Phase 2, release 1). Each is kept once by its id
/// (a printed one is remembered a week, so one Post offers again is not printed twice), at most a week, and only the newest
/// <see cref="MostWaiting"/>. Immutable; <c>NewsletterFile</c> keeps it.
/// </summary>
public sealed record NewsletterShelf(IReadOnlyList<Newsletter> Waiting, IReadOnlyDictionary<string, DateTimeOffset> PrintedIds)
{
    /// <summary>The brief's section, and the folio's word for it.</summary>
    public const string Section = "Newsletters";

    public const int MostWaiting = 8;

    public static readonly TimeSpan Keep = TimeSpan.FromDays(7);

    public static NewsletterShelf Empty { get; } = new([], new Dictionary<string, DateTimeOffset>());

    public NewsletterShelf Accept(Newsletter letter, DateTimeOffset now)
    {
        if (PrintedIds.ContainsKey(letter.Id) || Waiting.Any(kept => kept.Id == letter.Id))
        {
            return Prune(now);
        }

        return (this with { Waiting = [.. Waiting, letter] }).Prune(now);
    }

    public NewsletterShelf Printed(IEnumerable<string> ids, DateTimeOffset? now = null)
    {
        var when = now ?? DateTimeOffset.UtcNow;
        var printed = new Dictionary<string, DateTimeOffset>(PrintedIds);
        var gone = ids.ToHashSet(StringComparer.Ordinal);
        foreach (var id in gone)
        {
            printed[id] = when;
        }
        return this with { Waiting = Waiting.Where(letter => !gone.Contains(letter.Id)).ToList(), PrintedIds = printed };
    }

    /// <summary>Lets go of what is past a week and keeps the newest few, oldest first.</summary>
    public NewsletterShelf Prune(DateTimeOffset now) => this with
    {
        Waiting = Waiting
            .Where(letter => now - letter.Received < Keep)
            .OrderByDescending(letter => letter.Received)
            .Take(MostWaiting)
            .OrderBy(letter => letter.Received)
            .ToList(),
        PrintedIds = PrintedIds.Where(pair => now - pair.Value < Keep).ToDictionary(pair => pair.Key, pair => pair.Value),
    };

    /// <summary>A newsletter on the page: a story in its own section, its paragraphs split at blank lines.</summary>
    public static ArticleContent AsArticle(Newsletter letter) => new()
    {
        Title = letter.Title,
        Byline = $"From {letter.From} · {letter.Received.ToLocalTime():dddd}",
        Section = Section,
        Body =
        [
            .. letter.Body
                .Replace("\r\n", "\n", StringComparison.Ordinal)
                .Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(paragraph => new TextBlock { Text = paragraph }),
        ],
    };
}

/// <summary>The shelf's file. One that will not read is an empty shelf: the worst that costs is a newsletter not printed.</summary>
public static class NewsletterShelfCodec
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private sealed record Stored(
        [property: JsonPropertyName("waiting")] List<Newsletter>? Waiting,
        [property: JsonPropertyName("printed")] Dictionary<string, DateTimeOffset>? Printed);

    public static string Encode(NewsletterShelf shelf) =>
        JsonSerializer.Serialize(new Stored([.. shelf.Waiting], new Dictionary<string, DateTimeOffset>(shelf.PrintedIds)), Options);

    public static NewsletterShelf Decode(string text)
    {
        try
        {
            var stored = JsonSerializer.Deserialize<Stored>(text, Options);
            return stored is null
                ? NewsletterShelf.Empty
                : new NewsletterShelf(
                    (stored.Waiting ?? []).Where(letter => letter is { Id: not null, Title: not null, From: not null, Body: not null }).ToList(),
                    stored.Printed ?? []);
        }
        catch (JsonException)
        {
            return NewsletterShelf.Empty;
        }
    }
}
