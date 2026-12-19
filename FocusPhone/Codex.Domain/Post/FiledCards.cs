using Codex.Domain.Timeline;
using Storyworthtelling.Time;

namespace Codex.Domain.Post;

/// <summary>
/// One result on Filed as the owner's approved mock-up draws it: the piece itself on its own paper (a mail a letter or
/// parcel headed by its subject, a text a postcard of its words, a call or voicemail a manila envelope), signed with who
/// and when it was sent, stamped with the day it was filed, and a pencilled note on why
/// it matched.
/// </summary>
public sealed record FiledCard(
    Ghost Ghost,
    PieceKind Kind,
    string? Heading,
    string Words,
    string Signed,
    string Stamp,
    string Matched);

/// <summary>Lays out Filed's results (Phase 2 design, the owner's approved mock-up).</summary>
public static class FiledCards
{
    /// <summary>The stamp a piece filed at <paramref name="filedAt"/> wears: "Filed Dec 18", the year only when it isn't this one.</summary>
    public static string Stamp(DateTimeOffset filedAt, DateTimeOffset now, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var nowLocal = TimeZoneInfo.ConvertTime(now, zone).DateTime;
        return $"Filed {TimeFormats.DayShort(TimeZoneInfo.ConvertTime(filedAt, zone).DateTime, nowLocal)}";
    }

    /// <summary>
    /// The card for <paramref name="ghost"/>. <paramref name="who"/> names whoever the piece is with;
    /// <paramref name="why"/> is Claude's few words on why it fits, or the words a word match found.
    /// </summary>
    public static FiledCard For(Ghost ghost, string who, string? why, DateTimeOffset now, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(ghost);
        ArgumentNullException.ThrowIfNull(zone);
        var item = ghost.Item;
        var nowLocal = TimeZoneInfo.ConvertTime(now, zone).DateTime;
        var sent = TimeFormats.DayShort(TimeZoneInfo.ConvertTime(item.TimestampUtc, zone).DateTime, nowLocal);

        var (heading, words) = item.Kind is TimelineItemKind.Message
            ? ((string?)null, MailboxBundles.WordsOf(item))
            : (MailboxBundles.WordsOf(item), string.Empty);
        var signed = item.Incoming ? $"{who} · {sent}" : $"You to {who} · {sent}";
        return new FiledCard(
            ghost,
            MailboxBundles.KindOf(item),
            heading,
            words,
            signed,
            Stamp(ghost.FiledAtUtc, now, zone),
            string.IsNullOrWhiteSpace(why) ? "Matched what you described" : $"Matched: {why.Trim()}");
    }

    /// <summary>The line under the header once a search has found something: "3 pieces found for what you described".</summary>
    public static string Heading(int count) => $"{Quantities.Count(count, "piece")} found for what you described";
}
