namespace Codex.Domain.Charts;

/// <summary>A key of the drawn keyboard, as shares of its width and height.</summary>
public readonly record struct PianoKey(int Pitch, bool Black, double Left, double Width);

/// <summary>
/// Where each chord sits under one hand. The first is played from its root; each after it takes whichever of its positions
/// moves the fingers least from the one before, and a chord written over another note keeps that note at the bottom.
/// </summary>
public static class PianoHands
{
    /// <summary>The keyboard drawn beside a chord: two octaves from the C below middle C.</summary>
    public const int LowestKey = 48;
    public const int WhiteKeys = 14;
    public const int HighestKey = LowestKey + 23;

    private const int Middle = 58;
    private const double BlackWidth = 0.62;

    public static IReadOnlyList<IReadOnlyList<int>> Positions(IReadOnlyList<Chord> chords)
    {
        var positions = new List<IReadOnlyList<int>>();
        foreach (var chord in chords)
        {
            var before = positions.Count == 0 ? null : positions[^1];
            var ways = Ways(chord);
            positions.Add(before is null
                ? ways.Where(way => way[0] % 12 == chord.Lowest).MinBy(way => Math.Abs(way.Average() - Middle))!
                : ways.MinBy(way => (Travel(before, way) + Travel(way, before), Math.Abs(way.Average() - Middle)))!);
        }
        return positions;
    }

    private static List<IReadOnlyList<int>> Ways(Chord chord)
    {
        var notes = chord.Steps.Select(step => (chord.Root + step) % 12).ToList();
        var bottoms = chord.Bass is { } bass ? [bass] : notes;
        var ways = new List<IReadOnlyList<int>>();
        foreach (var bottom in bottoms)
        {
            var above = notes.Where(note => note != bottom).Select(note => Spelling.Wrap(note - bottom, 12)).Order().ToList();
            for (var low = LowestKey + Spelling.Wrap(bottom - LowestKey, 12); low + above[^1] <= HighestKey; low += 12)
            {
                ways.Add([low, .. above.Select(step => low + step)]);
            }
        }
        return ways;
    }

    // How far each finger is from the nearest key held before.
    private static int Travel(IReadOnlyList<int> from, IReadOnlyList<int> to) =>
        to.Sum(key => from.Min(held => Math.Abs(held - key)));

    /// <summary>The keyboard, white keys first and the black ones over them.</summary>
    public static IReadOnlyList<PianoKey> Keyboard { get; } = Draw();

    private static List<PianoKey> Draw()
    {
        var white = new List<PianoKey>();
        var black = new List<PianoKey>();
        const double width = 1.0 / WhiteKeys;
        for (var pitch = LowestKey; pitch <= HighestKey; pitch++)
        {
            if (pitch % 12 is 1 or 3 or 6 or 8 or 10)
            {
                black.Add(new PianoKey(pitch, true, (white.Count - (BlackWidth / 2)) * width, BlackWidth * width));
            }
            else
            {
                white.Add(new PianoKey(pitch, false, white.Count * width, width));
            }
        }
        return [.. white, .. black];
    }
}
