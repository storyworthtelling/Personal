namespace Codex.Domain.Post;

/// <summary>
/// The twine tied round a bundle on the desk (the owner's approved mock-up, Dec 2026), in place of the tape band: a thin
/// string across the bundle, a little past both edges, wandering a few pixels either side of its line, and knotted
/// off-centre. Its wander and its knot come from the bundle's own key, so a bundle is tied the same way every time.
/// Units are whatever the caller draws in; the line itself is at y = 0.
/// </summary>
public static class Twine
{
    /// <summary>How far the string wanders either side of its line.</summary>
    public const float MostWander = 1.6f;

    private const int Segments = 24;

    public static IReadOnlyList<(float X, float Y)> Path(float width, string key)
    {
        var seed = Seed(key);
        var phase = seed % 628 / 100f;
        var reach = width * 0.03f;
        var points = new List<(float X, float Y)>(Segments + 1);
        for (var i = 0; i <= Segments; i++)
        {
            var x = -reach + ((width + (2 * reach)) * i / Segments);
            var y = MostWander * MathF.Sin((x / width * 2.6f * MathF.PI) + phase) * 0.9f;
            points.Add((x, y));
        }

        return points;
    }

    /// <summary>Where along the string the knot is tied.</summary>
    public static float Knot(float width, string key) => width * (0.58f + (Seed(key) % 997 / 997f * 0.2f));

    private static uint Seed(string key)
    {
        // FNV-1a: string.GetHashCode changes between launches, and a bundle must not be retied.
        var hash = 2166136261u;
        foreach (var ch in key)
        {
            hash = (hash ^ ch) * 16777619u;
        }

        return hash;
    }
}
