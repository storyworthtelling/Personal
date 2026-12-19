using System.Globalization;
using Codex.Domain.Timeline;

namespace Codex.Domain.Post;

/// <summary>Someone the Rolodex can file: a person from the address book or a group, with the keys its correspondence is under.</summary>
/// <param name="Also">More words a search may find it by: a group's members.</param>
public sealed record RolodexEntry(string Id, string Name, IReadOnlyList<string> Keys, bool IsGroup = false, string? Also = null);

/// <summary>What one thread holds: when its newest piece came and how many pieces there are.</summary>
public readonly record struct Correspondence(string ThreadKey, DateTimeOffset Last, int Pieces);

/// <summary>The pieces under one address or group, as the timeline and the filed archive count them.</summary>
public readonly record struct CorrespondenceRow(string ContactKey, string? GroupId, DateTimeOffset Last, int Pieces);

/// <summary>One ruled card: its filed name, the letter tab it carries (only the first of each letter), and when they last wrote.</summary>
public sealed record RolodexCard(string Id, string Name, string Filed, string? Tab, DateTimeOffset? Last, int Pieces, bool IsGroup);

/// <summary>The Rolodex page: the Most often row and the cards, filed A to Z.</summary>
public sealed record RolodexPage(IReadOnlyList<RolodexCard> MostOften, IReadOnlyList<RolodexCard> Cards, bool Searching);

/// <summary>
/// The Rolodex (Phase 2 design, the owner's approved mock-up): by default the people and groups written with in the past
/// year, filed A to Z by surname, a thumb tab on the first card of each letter, each saying when they last wrote, under a
/// Most often row of the four written with most; a search reaches everyone in the book, with nothing beside it.
/// </summary>
public static class RolodexBook
{
    public const int MostOftenCount = 4;

    /// <summary>How far back "this year" reaches.</summary>
    public static readonly TimeSpan Year = TimeSpan.FromDays(365);

    public static RolodexPage Lay(
        IReadOnlyList<RolodexEntry> entries, IReadOnlyList<Correspondence> correspondence, string query, DateTimeOffset now)
    {
        var byKey = correspondence
            .GroupBy(thread => thread.ThreadKey, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => Combine(group), StringComparer.Ordinal);
        var words = query.Trim();

        if (words.Length > 0)
        {
            var found = entries
                .Where(entry => entry.Name.Contains(words, StringComparison.OrdinalIgnoreCase)
                    || (entry.Also?.Contains(words, StringComparison.OrdinalIgnoreCase) ?? false))
                .Select(entry => Card(entry, last: null, pieces: 0))
                .ToList();
            return new RolodexPage([], Filed(found), Searching: true);
        }

        var since = now - Year;
        var thisYear = entries
            .Select(entry => (Entry: entry, Thread: Combine(entry.Keys
                .Where(byKey.ContainsKey)
                .Select(key => byKey[key]))))
            .Where(pair => pair.Thread.Pieces > 0 && pair.Thread.Last >= since)
            .Select(pair => Card(pair.Entry, pair.Thread.Last, pair.Thread.Pieces))
            .ToList();

        var mostOften = thisYear
            .OrderByDescending(card => card.Pieces)
            .ThenByDescending(card => card.Last)
            .Take(MostOftenCount)
            .ToList();
        return new RolodexPage(mostOften, Filed(thisYear), Searching: false);
    }

    /// <summary>
    /// Folds the timeline's and the archive's rows into one per thread: a group's pieces under its group thread, a
    /// person's under their address (as <see cref="TimelineMerger"/> threads them).
    /// </summary>
    public static IReadOnlyList<Correspondence> Threads(IEnumerable<CorrespondenceRow> rows) =>
        rows
            .GroupBy(row => row.GroupId is { } group ? TimelineMerger.GroupThreadKey(group) : row.ContactKey, StringComparer.Ordinal)
            .Select(group => new Correspondence(group.Key, group.Max(row => row.Last), group.Sum(row => row.Pieces)))
            .ToList();

    /// <summary>A person's name filed by surname ("Bright, Owen"); a group, a single name, or a number stays as it is.</summary>
    public static string FiledName(string name, bool isGroup)
    {
        var trimmed = name.Trim();
        if (isGroup || trimmed.Contains(',') || !trimmed.Any(char.IsLetter))
        {
            return trimmed;
        }
        var parts = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length < 2 ? trimmed : $"{parts[^1]}, {string.Join(' ', parts[..^1])}";
    }

    /// <summary>The letter on a card's thumb tab: its filed name's first letter, or a hash for anything else.</summary>
    public static string TabLetter(string filed)
    {
        var first = filed.TrimStart().FirstOrDefault();
        return char.IsLetter(first) ? char.ToUpper(first, CultureInfo.InvariantCulture).ToString() : "#";
    }

    /// <summary>Where along the card a tab sits: each letter one step to the right of the last, back to the left once across.</summary>
    public static int TabSlot(int ordinal, int slots) => slots <= 0 ? 0 : ordinal % slots;

    private static Correspondence Combine(IEnumerable<Correspondence> threads)
    {
        var list = threads.ToList();
        return list.Count == 0
            ? default
            : new Correspondence(list[0].ThreadKey, list.Max(thread => thread.Last), list.Sum(thread => thread.Pieces));
    }

    private static RolodexCard Card(RolodexEntry entry, DateTimeOffset? last, int pieces) =>
        new(entry.Id, entry.Name, FiledName(entry.Name, entry.IsGroup), Tab: null, last, pieces, entry.IsGroup);

    private static IReadOnlyList<RolodexCard> Filed(IEnumerable<RolodexCard> cards)
    {
        var sorted = cards.OrderBy(card => card.Filed, StringComparer.Create(CultureInfo.InvariantCulture, ignoreCase: true)).ToList();
        string? previous = null;
        var tabbed = new List<RolodexCard>(sorted.Count);
        foreach (var card in sorted)
        {
            var letter = TabLetter(card.Filed);
            tabbed.Add(letter == previous ? card : card with { Tab = letter });
            previous = letter;
        }
        return tabbed;
    }
}
