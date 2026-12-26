using System.Text.Json;
using System.Text.Json.Serialization;
using Storyworthtelling.Time;

namespace Folio.Domain.Outlines;

/// <summary>The five things an outline is read for, in the order they are read and printed.</summary>
public enum OutlinePart
{
    Structure,
    Arcs,
    Pace,
    Market,
    Continuity,
}

/// <summary>How a part stands: it holds, it needs work, or it breaks.</summary>
public enum OutlineStanding
{
    Good,
    Work,
    Broken,
}

/// <summary>One thing the reading found, under its own short heading.</summary>
public sealed record OutlinePoint(string Heading, string Text);

/// <summary>One thing for the author to look at, and where in the outline it is. A pointer, never written prose.</summary>
public sealed record OutlineLook(string Action, string Where);

/// <summary>The tension an outline plans for one chapter, 0 to 1, with a few words on what drives it.</summary>
public sealed record OutlineBeat(string Label, double Tension, string Driver);

/// <summary>A run of chapters the pace sags over, by their place in the beats from 1, and why in a few words.</summary>
public sealed record OutlineSag(int From, int To, string Why);

/// <summary>One part of an outline's reading (the Folio card, boards 9 and 10).</summary>
public sealed record OutlineRead(OutlinePart Part, OutlineStanding Standing, string Line, string Assessment)
{
    public IReadOnlyList<OutlinePoint> Points { get; init; } = [];
    public IReadOnlyList<OutlineLook> LookAt { get; init; } = [];

    /// <summary>Pace only: the planned tension, chapter by chapter.</summary>
    public IReadOnlyList<OutlineBeat> Beats { get; init; } = [];

    /// <summary>Pace only: where it sags, as the read judged it. A quiet opening is not a sag.</summary>
    public IReadOnlyList<OutlineSag> Sags { get; init; } = [];

    /// <summary>What the last outline was asked to look at that this one has put right.</summary>
    public IReadOnlyList<string> Fixed { get; init; } = [];
}

public static class OutlineParts
{
    public static IReadOnlyList<OutlinePart> All { get; } = Enum.GetValues<OutlinePart>();

    /// <summary>The first part not yet read, or null when all five are.</summary>
    public static OutlinePart? Next(IEnumerable<OutlinePart> read)
    {
        var done = read.ToHashSet();
        foreach (var part in All)
        {
            if (!done.Contains(part))
                return part;
        }
        return null;
    }
}

/// <summary>The one-word verdicts and the line on what moved.</summary>
public static class OutlineWords
{
    public static string Verdict(OutlinePart part, OutlineStanding standing) => (part, standing) switch
    {
        (OutlinePart.Market, OutlineStanding.Good) => "Sells",
        (_, OutlineStanding.Good) => "Holds",
        (OutlinePart.Structure, OutlineStanding.Work) => "Loose",
        (OutlinePart.Arcs, OutlineStanding.Work) => "Thin",
        (OutlinePart.Pace, OutlineStanding.Work) => "Sags",
        (OutlinePart.Market, OutlineStanding.Work) => "Narrow",
        (OutlinePart.Continuity, OutlineStanding.Work) => "Slips",
        (OutlinePart.Pace, _) => "Stalls",
        (OutlinePart.Market, _) => "Hard to sell",
        _ => "Breaks",
    };

    /// <summary>How a part moved since the outline before: "Up from Sags".</summary>
    public static string Moved(OutlinePart part, OutlineStanding before, OutlineStanding now)
    {
        if (before == now)
            return "No change since the last outline";
        // Declared best first, so a smaller value is a better standing.
        return $"{(now < before ? "Up" : "Down")} from {Verdict(part, before)}";
    }
}

/// <summary>What the desk's folder says while an outline is read (board 8).</summary>
public static class OutlineProgress
{
    // A single-spaced outline page; Folio reads text, so its pages are an estimate from the words.
    private const int WordsAPage = 450;

    public static string Pages(int words) =>
        Quantities.Count(Math.Max(1, (int)Math.Round(words / (double)WordsAPage)), "page");

    /// <summary>"Reading for pace, 3 of 5", or that the reading is being printed.</summary>
    public static string Step(IReadOnlyCollection<OutlinePart> read) => OutlineParts.Next(read) is { } next
        ? $"Reading for {Name(next)}, {read.Count + 1} of {OutlineParts.All.Count}"
        : "Printing the reading";

    /// <summary>"Structure and arcs read; pace, market and continuity to go."</summary>
    public static string Detail(IReadOnlyCollection<OutlinePart> read)
    {
        if (read.Count == 0)
            return "Nothing read yet.";
        var left = OutlineParts.All.Where(part => !read.Contains(part)).ToList();
        if (left.Count == 0)
            return "All five parts read.";
        var done = Joined(OutlineParts.All.Where(read.Contains));
        return $"{char.ToUpperInvariant(done[0])}{done[1..]} read; {Joined(left)} to go.";
    }

    private static string Name(OutlinePart part) => part.ToString().ToLowerInvariant();

    private static string Joined(IEnumerable<OutlinePart> parts)
    {
        var names = parts.Select(Name).ToList();
        return names.Count == 1 ? names[0] : $"{string.Join(", ", names[..^1])} and {names[^1]}";
    }
}

/// <summary>How a reading is stored on its outline: JSON, enum names as words. Damage reads as nothing read.</summary>
public static class OutlineReadingCodec
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string Write(IReadOnlyList<OutlineRead> reads) => JsonSerializer.Serialize(reads, Options);

    public static IReadOnlyList<OutlineRead> Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];
        try
        {
            return JsonSerializer.Deserialize<List<OutlineRead>>(json, Options) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
