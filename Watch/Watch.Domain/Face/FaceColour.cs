using Watch.Domain.Design;

namespace Watch.Domain.Face;

/// <summary>
/// The face's colours at a point of the hour (WD §4.1, §10): <paramref name="turn"/> is <see cref="HourShape.Hue"/>,
/// the minute as degrees round the hour (0 at the top, 360 back at it). The shape's colour runs round the painter's
/// wheel (<see cref="WatchTokens.Face.Wheel"/>), a stop every ten minutes, eased between stops on a half cosine and
/// mixed in OKLCH the shorter way round the hue wheel, as the approved mock-up's <c>color-mix(in oklch, …)</c> does.
/// The colours are true, so a yellow minute is lighter than a blue one.
/// </summary>
public static class FaceColour
{
    private const double FullTurn = 360;

    /// <summary>The body of the lit glass shape: the wheel's colour itself.</summary>
    public static Oklch Glass(double turn)
    {
        var stops = WatchTokens.Face.Wheel;
        var segment = Normalise(turn) / FullTurn * stops.Count;
        var index = (int)Math.Floor(segment) % stops.Count;
        var through = segment - Math.Floor(segment);
        var eased = (1 - Math.Cos(Math.PI * through)) / 2;
        var from = stops[index];
        var to = stops[(index + 1) % stops.Count];
        return new Oklch(Mix(from.L, to.L, eased), Mix(from.C, to.C, eased), MixHue(from.H, to.H, eased));
    }

    /// <summary>The thin bright rim round a lit shape, and two o'clock's line: the colour mixed with white.</summary>
    public static Oklch Rim(double turn)
    {
        var glass = Glass(turn);
        var share = WatchTokens.Face.RimWhiteShare;
        return new Oklch(Mix(glass.L, 1, share), glass.C * (1 - share), glass.H);
    }

    /// <summary>The after-noon ring: the rim's colour, drawn at <see cref="WatchTokens.Face.RingAlpha"/>.</summary>
    public static Oklch Ring(double turn) => Rim(turn);

    /// <summary>The date: the shape's colour mixed mostly with grey, so it is the shape's hue at low saturation.</summary>
    public static Oklch Date(double turn)
    {
        var glass = Glass(turn);
        var share = WatchTokens.Face.DateGreyShare;
        return new Oklch(Mix(glass.L, WatchTokens.Face.DateGrey.L, share), glass.C * (1 - share), glass.H);
    }

    /// <summary>The always-on outline: a third of the lit rim's lightness (WD §2, §10).</summary>
    public static Oklch AlwaysOn(double turn)
    {
        var rim = Rim(turn);
        return new Oklch(rim.L * WatchTokens.Face.AlwaysOnShare, WatchTokens.Face.AlwaysOnChroma, rim.H);
    }

    /// <summary>The always-on after-noon ring: a third of the lit ring's lightness.</summary>
    public static Oklch AlwaysOnRing(double turn)
    {
        var ring = Ring(turn);
        return new Oklch(ring.L * WatchTokens.Face.AlwaysOnShare, WatchTokens.Face.AlwaysOnChroma, ring.H);
    }

    private static double Mix(double from, double to, double share) => from + (to - from) * share;

    /// <summary>Along the shorter way round the hue wheel, so purple turns back to red through magenta.</summary>
    private static double MixHue(double from, double to, double share)
    {
        var difference = Normalise(to - from);
        if (difference > FullTurn / 2)
        {
            difference -= FullTurn;
        }
        return Normalise(from + difference * share);
    }

    private static double Normalise(double degrees)
    {
        var wrapped = degrees % FullTurn;
        return wrapped < 0 ? wrapped + FullTurn : wrapped;
    }
}
