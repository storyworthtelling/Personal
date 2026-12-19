using Codex.Domain.Design;

namespace Codex.Domain.Post;

/// <summary>A point on the screen, in pixels, y growing downward.</summary>
public sealed record FlightPoint(float X, float Y);

/// <summary>What the bundle is doing.</summary>
public enum FlightKind
{
    /// <summary>Filed: stamped, folded into a plane, flown into the Filed tab.</summary>
    File,

    /// <summary>The filing taken back from the dog-ear: flown back and unfolded.</summary>
    Undo,

    /// <summary>Deleted: lifted off the page, with no plane.</summary>
    Delete,
}

/// <summary>One beat of the motion.</summary>
public enum FlightPhase
{
    Stamp,
    Fold,
    Fly,
    FlyBack,
    Unfold,
    Lift,
}

/// <summary>A beat and how long it lasts.</summary>
public sealed record FlightStep(FlightPhase Phase, int DurationMs);

/// <summary>
/// Filing as a paper airplane (Phase 2 design, the owner's approved mock-up): a Filed stamp lands on the bundle
/// (Quick), the bundle folds along its creases into a plane (Ink), and the plane flies in an arc into the Filed tab
/// (Standard). Undo flies it back (Standard) and unfolds it (Ink). Delete lifts the bundle off the page with no
/// plane (Standard). With animations turned off nothing moves: the screen simply changes.
/// </summary>
public static class FilingFlight
{
    // How far above the higher end the arc's control point sits, as a share of the flight's length.
    private const float LiftShare = 0.25f;

    /// <summary>The beats of one motion, in order; none when the person has turned animations off.</summary>
    public static IReadOnlyList<FlightStep> Steps(FlightKind kind, bool reduced = false)
    {
        if (reduced)
        {
            return [];
        }

        return kind switch
        {
            FlightKind.File =>
            [
                new FlightStep(FlightPhase.Stamp, DesignTokens.Motion.QuickMs),
                new FlightStep(FlightPhase.Fold, DesignTokens.Motion.InkMs),
                new FlightStep(FlightPhase.Fly, DesignTokens.Motion.StandardMs),
            ],
            FlightKind.Undo =>
            [
                new FlightStep(FlightPhase.FlyBack, DesignTokens.Motion.StandardMs),
                new FlightStep(FlightPhase.Unfold, DesignTokens.Motion.InkMs),
            ],
            _ => [new FlightStep(FlightPhase.Lift, DesignTokens.Motion.StandardMs)],
        };
    }

    /// <summary>
    /// Where the plane is at <paramref name="t"/> (0 to 1) of its flight from <paramref name="from"/> to
    /// <paramref name="to"/>: a curve that always climbs above both ends and never leaves the top of the screen. The
    /// same path flown backwards is the way back.
    /// </summary>
    public static FlightPoint Arc(FlightPoint from, FlightPoint to, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        var control = Control(from, to);
        var u = 1f - t;
        return new FlightPoint(
            u * u * from.X + 2 * u * t * control.X + t * t * to.X,
            u * u * from.Y + 2 * u * t * control.Y + t * t * to.Y);
    }

    /// <summary>The plane's heading at <paramref name="t"/>, in degrees clockwise from pointing right.</summary>
    public static float Heading(FlightPoint from, FlightPoint to, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        var control = Control(from, to);
        var dx = 2 * (1 - t) * (control.X - from.X) + 2 * t * (to.X - control.X);
        var dy = 2 * (1 - t) * (control.Y - from.Y) + 2 * t * (to.Y - control.Y);
        return (float)(Math.Atan2(dy, dx) * 180 / Math.PI);
    }

    // Symmetric in its ends, so the way back is the same path. The lift clears half the height between the ends
    // plus a share of the length, which keeps the middle of the curve above both. The curve's highest point is
    // (ab - c²) / (a - 2c + b) for ends at heights a and b and a control at c, so a control no higher than
    // -√(ab) keeps it on the screen; a little short of that leaves room for rounding.
    private static FlightPoint Control(FlightPoint from, FlightPoint to)
    {
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        var length = (float)Math.Sqrt(dx * dx + dy * dy);
        var lift = Math.Abs(dy) / 2 + LiftShare * length;
        var ceiling = -0.9f * (float)Math.Sqrt(Math.Max(0f, from.Y) * Math.Max(0f, to.Y));
        return new FlightPoint((from.X + to.X) / 2, Math.Max(ceiling, Math.Min(from.Y, to.Y) - lift));
    }
}

/// <summary>
/// The bundle's outline as it folds into a paper airplane, in its own box (0 to 1 each way): flat it is the bundle's
/// four corners, folded the plane's nose, wing, tail and the notch under it, each corner travelling straight to its
/// place. The crease runs from the tail notch to the nose.
/// </summary>
public static class PaperPlane
{
    /// <summary>The folded plane, corner for corner with the flat bundle: tail, nose, wing tip, tail notch.</summary>
    public static readonly IReadOnlyList<FlightPoint> Folded =
    [
        new(0.05f, 0.35f),
        new(1f, 0.1f),
        new(0.45f, 0.95f),
        new(0.3f, 0.55f),
    ];

    private static readonly IReadOnlyList<FlightPoint> Flat = [new(0, 0), new(1, 0), new(1, 1), new(0, 1)];

    private static readonly FlightPoint Centre = new(0.5f, 0.5f);

    /// <summary>The outline at <paramref name="folded"/> (0 flat, 1 a plane).</summary>
    public static IReadOnlyList<FlightPoint> Outline(float folded)
    {
        folded = Math.Clamp(folded, 0f, 1f);
        return Flat.Zip(Folded, (flat, plane) => Between(flat, plane, folded)).ToList();
    }

    /// <summary>The centre crease at <paramref name="folded"/>: nothing on the flat bundle, tail notch to nose on the plane.</summary>
    public static (FlightPoint From, FlightPoint To) Crease(float folded)
    {
        folded = Math.Clamp(folded, 0f, 1f);
        return (Between(Centre, Folded[3], folded), Between(Centre, Folded[1], folded));
    }

    private static FlightPoint Between(FlightPoint a, FlightPoint b, float t) =>
        t switch
        {
            0f => a,
            1f => b,
            _ => new FlightPoint(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t),
        };
}
