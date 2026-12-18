namespace Codex.Domain.Plate;

/// <summary>One sprocket hole down a film strip's edge: how far from the tile's top it starts.</summary>
public readonly record struct FilmHole(float TopDp);

/// <summary>
/// The pencilled film-strip edges on a video's tile in the Darkroom (owner's choice B, Dec 2026): a strip of ink down
/// each side, with paper holes punched evenly along it and the same margin above the first as below the last. The
/// picture between the strips stays clear.
/// </summary>
public static class FilmStrip
{
    /// <summary>How wide each strip is.</summary>
    public const float WidthDp = 11f;

    /// <summary>A hole's height; it is as wide as the strip less a margin either side.</summary>
    public const float HoleDp = 5f;

    /// <summary>The space between one hole and the next.</summary>
    public const float GapDp = 4f;

    /// <summary>The holes down a tile <paramref name="heightDp"/> tall, top to bottom.</summary>
    public static IReadOnlyList<FilmHole> Holes(float heightDp)
    {
        var pitch = HoleDp + GapDp;
        var count = (int)Math.Floor((heightDp - GapDp) / pitch);
        if (count <= 0)
        {
            return [];
        }

        var used = (count * HoleDp) + ((count - 1) * GapDp);
        var margin = (heightDp - used) / 2f;
        return [.. Enumerable.Range(0, count).Select(index => new FilmHole(margin + (index * pitch)))];
    }
}
