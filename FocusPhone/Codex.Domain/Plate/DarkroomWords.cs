using Storyworthtelling.Time;

namespace Codex.Domain.Plate;

/// <summary>
/// What a Darkroom cell says to a screen reader (DESIGN.md §17, audit W9.3, report 10 §7): what it is, when it was
/// taken, and whether it is chosen. Plate holds the only copy, and a cull ends in a send or a delete, so "chosen" must
/// be heard as well as seen.
/// </summary>
public static class DarkroomWords
{
    public static string Cell(DarkroomItem item, bool chosen, DateTime now)
    {
        if (item.Kind == DarkroomKind.Burst)
        {
            var burst = BurstWords.Cell(item, now);
            return chosen ? burst + ", chosen" : burst;
        }

        var what = item.Kind switch
        {
            DarkroomKind.Scan => "Scan",
            DarkroomKind.Video when item.Length > TimeSpan.Zero => $"Video, {Quantities.Clip(item.Length)}",
            DarkroomKind.Video => "Video",
            _ => "Photo",
        };
        var line = $"{what}, {RelativeTime.Format(item.CapturedAt, now)}";
        return chosen ? line + ", chosen" : line;
    }

    /// <summary>The line under an open video's heading: who sent it through Post, if anyone, and when it came.</summary>
    public static string Origin(DarkroomItem item) =>
        item.From.Length > 0
            ? $"From Post · {item.From} · {TimeFormats.Clock12(item.CapturedAt)}"
            : TimeFormats.Clock12(item.CapturedAt);

    /// <summary>
    /// The line under the developing tray: when the print in it came, or who sent it, and what a tap does; while
    /// choosing, only that a tap chooses.
    /// </summary>
    public static string Tray(DarkroomItem item, bool newest, bool choosing)
    {
        if (choosing)
        {
            return "Tap a print to choose it.";
        }

        if (item.Kind == DarkroomKind.Burst)
        {
            return BurstWords.Tray(item);
        }

        var video = item.Kind == DarkroomKind.Video;
        var when = video && item.From.Length > 0
            ? $"From Post · {item.From}"
            : TimeFormats.Clock12(item.CapturedAt) + (newest ? " · the newest" : string.Empty);
        return $"{when}. Tap it to {(video ? "play" : "open")} it.";
    }

    /// <summary>
    /// The line under the Darkroom's heading: how much waits, none of it backed up, or how much is chosen; after a send
    /// through Post, where the last ones went (board 11, <see cref="SendWords.Sent"/>) in place of the backup note.
    /// </summary>
    public static string Status(int waiting, int chosen, bool choosing, string? lastSent = null) =>
        choosing
            ? $"{Quantities.Number(chosen)} chosen"
            : $"{Quantities.Number(waiting)} waiting · {lastSent ?? "nothing backed up"}";
}
