namespace Codex.Domain.Plate;

/// <summary>How the Darkroom lies on the page: the print in the tray, and the line, oldest first, with the tray's own peg empty.</summary>
/// <param name="InTray">The one print in the tray, or none when nothing waits.</param>
/// <param name="Line">Every picture and video in the order it came, oldest at the left, so a print keeps its place on the line.</param>
/// <param name="EmptyPeg">The peg on <paramref name="Line"/> whose print lies in the tray; -1 with none.</param>
public sealed record TrayLay(DarkroomItem? InTray, IReadOnlyList<DarkroomItem> Line, int EmptyPeg);

/// <summary>Where one print hangs: how far it turns on its peg and how far below the line it drops.</summary>
public readonly record struct HangingPlace(float TiltDegrees, float DropDp);

/// <summary>
/// The Darkroom as a developing tray (owner's approval of the mock-up, Dec 2026). One print lies in the tray at a time,
/// big enough to see before it is opened, the newest until another is laid there; everything else waiting hangs on a
/// line from pegs, and a tap on a hanging print lays it in the tray. A picture that has just come comes up in the tray
/// out of blank paper, once. A scan is not a print: it keeps its own row under the tray.
/// </summary>
public static class DarkroomTray
{
    /// <summary>A print hanging on the line: its width and height, its border included.</summary>
    public const int LinePrintWidthDp = 54;

    /// <summary>A hanging print's height.</summary>
    public const int LinePrintHeightDp = 72;

    /// <summary>How tall the line is, the deepest drop included.</summary>
    public const int LineHeightDp = 118;

    /// <summary>A peg's width and height.</summary>
    public const int PegWidthDp = 12;

    /// <summary>A peg's height.</summary>
    public const int PegHeightDp = 16;

    /// <summary>How tall the tray is: tall enough that the print in it is worth looking at before it is opened.</summary>
    public const int TrayHeightDp = 290;

    /// <summary>How far the print in the tray is turned.</summary>
    public const float TrayTiltDegrees = -2.5f;

    // The approved board's turns and drops, cycled along the line so neighbours never hang alike.
    private static readonly float[] Tilts = [-3f, 2f, -1.5f, 3f, -2f, 1.5f];
    private static readonly float[] Drops = [10f, 14f, 15f, 13f, 11f, 9f];

    /// <summary>
    /// Lays out <paramref name="room"/> with <paramref name="focus"/> in the tray: the print last laid there, or none
    /// for the newest. A focus that has gone (sent, deleted) falls back to the newest.
    /// </summary>
    public static TrayLay Lay(Darkroom room, string? focus)
    {
        var newestFirst = room.Grid;
        if (newestFirst.Count == 0)
        {
            return new TrayLay(null, [], -1);
        }

        var inTray = newestFirst.FirstOrDefault(item => item.Id == focus) ?? newestFirst[0];
        IReadOnlyList<DarkroomItem> line = [.. newestFirst.Reverse()];
        var peg = line.Select((item, index) => (item, index)).First(pair => pair.item.Id == inTray.Id).index;
        return new TrayLay(inTray, line, peg);
    }

    /// <summary>
    /// Whether the print in the tray comes up out of blank paper now: only the newest, and only the first time it is
    /// shown, so laying an older print in the tray or turning back to the tab never develops it again.
    /// </summary>
    public static bool ComesUp(TrayLay lay, string? lastCameUp) =>
        lay.InTray is { } print
        && lay.EmptyPeg == lay.Line.Count - 1
        && print.Id != lastCameUp;

    /// <summary>Where the print on peg <paramref name="index"/> hangs.</summary>
    public static HangingPlace Hang(int index) =>
        new(Tilts[index % Tilts.Length], Drops[index % Drops.Length]);
}
