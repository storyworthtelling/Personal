using Folio.Domain.Markup;
using Folio.Domain.Readiness;
using TextChapter = Folio.Domain.Text.ChapterSpan;

namespace Folio.Domain.Revising;

/// <summary>
/// One mark as the phone lists it (the Folio card, board 4): the report's own mark or chapter note, which
/// chapter it is in, how severe, who raised it, what it says, and the passage it is on.
///
/// <para><see cref="Start"/> and <see cref="End"/> index the read draft's stored text, as the report's marks do.
/// A note about a whole chapter (<see cref="OnAPassage"/> false) has the chapter's list offset there and no
/// passage.</para>
/// </summary>
public sealed record PhoneMark(string Key, int Chapter, ReadinessTier Severity, string Who, string Note, int Start, int End)
{
    /// <summary>Whether it is on a passage, which the fix screen opens, rather than about the whole chapter.</summary>
    public bool OnAPassage { get; init; } = true;

    /// <summary>The marked words, as the list quotes them (cut at a word, <see cref="MarkWords.Passage"/>).</summary>
    public string Passage { get; init; } = string.Empty;
}

/// <summary>Which marks the list shows: the tiers whose chips are on (none on is every tier), or only the settled ones.</summary>
public sealed record MarkFilter(IReadOnlySet<ReadinessTier> Tiers, bool SettledOnly)
{
    public static MarkFilter All { get; } = new(new HashSet<ReadinessTier>(), false);

    /// <summary>The one tier on, when exactly one is, which the fix screen's "Mark 1 of 9 must" names.</summary>
    public ReadinessTier? OnlyTier => Tiers.Count == 1 ? Tiers.First() : null;
}

/// <summary>How many marks there are, of each tier, and how many are settled.</summary>
public sealed record MarkCounts(int Total, int Must, int Should, int Could, int Settled)
{
    public static MarkCounts Of(IReadOnlyList<PhoneMark> marks, IReadOnlySet<string> settled) => new(
        marks.Count,
        marks.Count(mark => mark.Severity == ReadinessTier.Must),
        marks.Count(mark => mark.Severity == ReadinessTier.Should),
        marks.Count(mark => mark.Severity == ReadinessTier.Consider),
        marks.Count(mark => settled.Contains(mark.Key)));
}

/// <summary>
/// The report's marks laid out for the phone (board 4): the same marks and chapter notes the report prints
/// (<see cref="MarkSource"/>), in reading order, each chapter's notes first as the report prints them at its head.
/// The marks for what to keep (<see cref="ReadinessTier.Great"/>) are left off: nothing is to be fixed there.
/// </summary>
public static class MarkList
{
    /// <summary>The longest passage the list quotes before cutting it.</summary>
    public const int PassageLength = 90;

    public static IReadOnlyList<PhoneMark> From(MarkedReport marked, string manuscript, IReadOnlyList<TextChapter> chapters)
    {
        ArgumentNullException.ThrowIfNull(marked);
        manuscript ??= string.Empty;
        var listed = new List<(int Order, PhoneMark Mark)>();
        var keys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var list in marked.ChapterNotes)
        {
            foreach (var note in list.Notes.Where(note => note.Severity != ReadinessTier.Great))
            {
                listed.Add((0, new PhoneMark(
                    Unique(keys, note.FindingKey, $"c{list.Chapter}-{listed.Count}"), list.Chapter, note.Severity,
                    MarkWords.Who(note.Source, note.Label), note.Text, list.Offset, list.Offset)
                {
                    OnAPassage = false,
                }));
            }
        }

        foreach (var mark in marked.Marks.Where(mark => mark.Severity != ReadinessTier.Great))
        {
            var start = Math.Clamp(mark.StartOffset, 0, manuscript.Length);
            var end = Math.Clamp(mark.EndOffset, start, manuscript.Length);
            var words = end > start ? manuscript[start..end] : Following(manuscript, start);
            listed.Add((1, new PhoneMark(
                Unique(keys, mark.FindingKey, $"m{start}-{end}"), ChapterOf(chapters, start), mark.Severity,
                MarkWords.Who(mark.Provenance, mark.Label), mark.Reason, start, end)
            {
                Passage = MarkWords.Passage(words, PassageLength),
            }));
        }

        return [.. listed
            .OrderBy(entry => entry.Mark.Chapter)
            .ThenBy(entry => entry.Order)
            .ThenBy(entry => entry.Mark.Start)
            .Select(entry => entry.Mark)];
    }

    /// <summary>The marks the chips let through, in the list's order.</summary>
    public static IReadOnlyList<PhoneMark> Filter(IReadOnlyList<PhoneMark> marks, MarkFilter filter, IReadOnlySet<string> settled) =>
        [.. marks.Where(mark =>
            (filter.Tiers.Count == 0 || filter.Tiers.Contains(mark.Severity))
            && (!filter.SettledOnly || settled.Contains(mark.Key)))];

    /// <summary>
    /// The next mark to fix after <paramref name="after"/> (the first, when null): open, and on a passage, since
    /// a note about a whole chapter has no passage to open.
    /// </summary>
    public static PhoneMark? NextOpen(IReadOnlyList<PhoneMark> marks, string? after, IReadOnlySet<string> settled)
    {
        var from = after is null ? 0 : marks.ToList().FindIndex(mark => mark.Key == after) + 1;
        return marks.Skip(Math.Max(from, 0)).FirstOrDefault(mark => mark.OnAPassage && !settled.Contains(mark.Key));
    }

    /// <summary>What a chapter is headed: its own heading line, as the chapter list reads it.</summary>
    public static string Heading(int chapter, IReadOnlyList<TextChapter> chapters) =>
        chapters.FirstOrDefault(span => span.Number == chapter)?.Label is { Length: > 0 } label ? label : $"Chapter {chapter}";

    private static int ChapterOf(IReadOnlyList<TextChapter> chapters, int offset) =>
        chapters.FirstOrDefault(chapter => offset >= chapter.StartOffset && offset < chapter.EndOffset)?.Number
        ?? (chapters.Count > 0 && offset >= chapters[^1].EndOffset ? chapters[^1].Number : 0);

    // A point mark (a caret) quotes the words that follow it.
    private static string Following(string manuscript, int at) =>
        manuscript[at..Math.Min(manuscript.Length, at + PassageLength + 20)];

    private static string Unique(HashSet<string> keys, string key, string fallback)
    {
        var chosen = string.IsNullOrEmpty(key) ? fallback : key;
        var candidate = chosen;
        for (var n = 2; !keys.Add(candidate); n++)
            candidate = $"{chosen}-{n}";
        return candidate;
    }
}

/// <summary>Every sentence the marks list and the fix screen say (boards 1, 4 and 5).</summary>
public static class MarkWords
{
    /// <summary>"Edie Torial · continuity": who raised it, then what kind of note.</summary>
    public static string Who(string provenance, string label)
    {
        var kind = string.IsNullOrWhiteSpace(label) ? string.Empty : char.ToLowerInvariant(label[0]) + label[1..];
        return string.IsNullOrWhiteSpace(provenance) ? kind
            : string.IsNullOrEmpty(kind) ? provenance
            : $"{provenance} · {kind}";
    }

    /// <summary>The words, on one line, cut at the last whole word inside <paramref name="most"/> characters.</summary>
    public static string Passage(string words, int most)
    {
        var line = string.Join(' ', (words ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (line.Length <= most)
            return line;
        var cut = line.LastIndexOf(' ', Math.Min(most - 1, line.Length - 1));
        return (cut > 0 ? line[..cut] : line[..most]).TrimEnd(',', ';', ':', '—', '-') + "…";
    }

    /// <summary>"41 marks, 6 settled".</summary>
    public static string Summary(MarkCounts counts) =>
        $"{Storyworthtelling.Time.Quantities.Count(counts.Total, "mark")}, {Storyworthtelling.Time.Quantities.Number(counts.Settled)} settled";

    /// <summary>"9 must, 18 should, 14 could".</summary>
    public static string Tiers(MarkCounts counts) =>
        $"{Storyworthtelling.Time.Quantities.Number(counts.Must)} must, {Storyworthtelling.Time.Quantities.Number(counts.Should)} should, {Storyworthtelling.Time.Quantities.Number(counts.Could)} could";

    /// <summary>"Draft 3 · 41 marks, 6 settled", the line under the list's header.</summary>
    public static string Quiet(int draft, MarkCounts counts) => $"Draft {draft} · {Summary(counts)}";

    /// <summary>"Mark 1 of 9 must", or "Mark 4 of 41" when more than one tier is shown.</summary>
    public static string Position(int index, int total, MarkFilter filter) =>
        filter.OnlyTier is { } tier && !filter.SettledOnly
            ? $"Mark {Storyworthtelling.Time.Quantities.Number(index + 1)} of {Storyworthtelling.Time.Quantities.Number(total)} {TierWord(tier)}"
            : $"Mark {Storyworthtelling.Time.Quantities.Number(index + 1)} of {Storyworthtelling.Time.Quantities.Number(total)}";

    /// <summary>"Settled in the Doc, 15 Dec", in place of a settled mark's passage.</summary>
    public static string Settled(DateTimeOffset at, TimeZoneInfo zone) =>
        $"Settled in the Doc, {TimeZoneInfo.ConvertTime(at, zone):d MMM}";

    /// <summary>The chip's word for a tier: must, should, could.</summary>
    public static string TierWord(ReadinessTier tier) => tier switch
    {
        ReadinessTier.Must => "must",
        ReadinessTier.Should => "should",
        _ => "could",
    };
}
