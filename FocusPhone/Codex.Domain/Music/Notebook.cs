using Codex.Domain.Design;

namespace Codex.Domain.Music;

/// <summary>
/// Score paper: where the staves' lines fall down a page, in pixels. Five lines to a stave, staves repeating at
/// <see cref="DesignTokens.Notebook.StavePeriodDp"/>; a stave that would be cut off at the foot is left off whole.
/// </summary>
public static class ScorePaper
{
    public const int LinesPerStave = 5;

    public static IReadOnlyList<float> Lines(float heightPx, float pxPerDp)
    {
        var lines = new List<float>();
        var staveHeight = (LinesPerStave - 1) * DesignTokens.Notebook.StaveLineGapDp * pxPerDp;
        for (var top = DesignTokens.Notebook.StaveTopDp * pxPerDp;
             top + staveHeight < heightPx;
             top += DesignTokens.Notebook.StavePeriodDp * pxPerDp)
        {
            for (var line = 0; line < LinesPerStave; line++)
            {
                lines.Add(top + (line * DesignTokens.Notebook.StaveLineGapDp * pxPerDp));
            }
        }
        return lines;
    }
}

/// <summary>
/// A picture taped onto the notebook. Its tilt comes from what it is (an album's key), so the same cover always
/// lies the same way and two covers seldom lie alike.
/// </summary>
public static class Clipping
{
    public static float Tilt(string? key)
    {
        // FNV-1a: string.GetHashCode is randomised per process, and a cover must not move between launches.
        var hash = 2166136261u;
        foreach (var ch in key ?? string.Empty)
        {
            hash = (hash ^ ch) * 16777619u;
        }

        var min = DesignTokens.Notebook.ClippingTiltMinDegrees;
        var max = DesignTokens.Notebook.ClippingTiltMaxDegrees;
        var magnitude = min + ((hash >> 1) % 1000 / 999f * (max - min));
        return (hash & 1) == 0 ? magnitude : -magnitude;
    }
}

/// <summary>Playing's words: where it comes from, and where you are in it.</summary>
public static class PlayingWords
{
    public static string? From(string? album) =>
        string.IsNullOrWhiteSpace(album) ? null : "From " + album.Trim();

    /// <summary>"1:42 of 4:05 · song 3 of 11": the clock, then the place in the queue when there is more than one. A
    /// radio grows as it plays, so its place is "song 2 of the radio" (board 4).</summary>
    public static string Where(TimeSpan position, TimeSpan duration, int index, int count, bool podcast,
        bool radio = false)
    {
        var clock = duration > TimeSpan.Zero
            ? $"{PlaybackTimeline.Elapsed(position)} of {PlaybackTimeline.Elapsed(duration)}"
            : PlaybackTimeline.Elapsed(position);
        if (count <= 1 || index < 0 || index >= count)
        {
            return clock;
        }

        var noun = podcast ? "episode" : "song"; // not copy: a noun the line is built around
        if (radio && !podcast)
        {
            return $"{clock} · song {index + 1} of the radio";
        }

        return $"{clock} · {noun} {index + 1} of {count}";
    }
}

/// <summary>What Playing shows under "Up next": the few after the one playing, never wrapping round.</summary>
public static class UpNext
{
    public const int Shown = 3;

    public static IReadOnlyList<int> Indexes(int current, int count)
    {
        if (current < 0)
        {
            return [];
        }

        return [.. Enumerable.Range(current + 1, Math.Max(0, Math.Min(Shown, count - current - 1)))];
    }
}
