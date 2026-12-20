namespace Storyworthtelling.Paper;

/// <summary>
/// The suite's post-it tint: pale at a fixed lightness whatever the source hue, its chroma capped
/// rather than scaled so a vivid colour is muted and never shifted, and a hairline edge a fixed step
/// deeper (Index's D127). Shared here so Foreword's notes are the same paper as Index's; Index keeps
/// its decimal copy for its money guard, held equal by <c>PostItTintParityTests</c>.
/// </summary>
public static class PostItTints
{
    public const double Lightness = 0.94;

    public const double MaxChroma = 0.045;

    public const double EdgeStep = 0.10;

    /// <summary>The tint for a source colour, or the yellow post-it when there is none or it will not read.</summary>
    public static string From(string? sourceHex)
    {
        if (string.IsNullOrWhiteSpace(sourceHex))
        {
            return MaterialTokens.PostItHex;
        }

        try
        {
            var normalized = sourceHex.StartsWith('#') ? sourceHex : "#" + sourceHex;
            var (_, chroma, hue) = Oklch.FromHex(normalized);
            return Oklch.ToHex(Lightness, Math.Min(chroma, MaxChroma), hue);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or OverflowException)
        {
            return MaterialTokens.PostItHex;
        }
    }

    /// <summary>The hairline edge: the same hue a step deeper, as Index draws it (Folio's desk keeps its own registered edge).</summary>
    public static string Edge(string tintHex)
    {
        var (l, c, h) = Oklch.FromHex(tintHex);
        return Oklch.ToHex(Math.Max(0, l - EdgeStep), c, h);
    }
}
