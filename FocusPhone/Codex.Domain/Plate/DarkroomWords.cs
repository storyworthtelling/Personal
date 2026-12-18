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
}
