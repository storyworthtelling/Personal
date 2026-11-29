namespace Watch.Domain.Wave;

/// <summary>
/// Now playing's places (A19, A72; mock: screens-r1.html, Wave, round 2: Now playing, Paused, Turning the crown, Next track,
/// Playing on the phone, A streamed track with the phone away), each a fraction of the face's radius from its top, as
/// <c>DashLayout</c> is Dash's. The wave itself is the kit's (<see cref="Kit.WaveGeometry"/>): its span, stroke and heights.
/// </summary>
public static class WaveLayout
{
    /// <summary>The time at the top (mock: <c>topTime</c>).</summary>
    public const double TimeCentre = 0.13;

    /// <summary>The wave's resting line (mock: y = R × 0.9).</summary>
    public const double WaveCentre = 0.9;

    /// <summary>The title, under the wave (mock: R × 1.34).</summary>
    public const double TitleCentre = 1.34;

    /// <summary>The artist, or an episode's show (mock: R × 1.5).</summary>
    public const double ArtistCentre = 1.5;

    /// <summary>The quiet line (mock: R × 1.74).</summary>
    public const double LineCentre = 1.74;

    /// <summary>While the crown turns the wave sits a little lower (mock: Turning the crown, R × 0.92) …</summary>
    public const double CrownWaveCentre = 0.92;

    /// <summary>… and the title takes the artist's place (mock: R × 1.5), the artist hidden.</summary>
    public const double CrownTitleCentre = 1.5;

    /// <summary>The height the wave had before the crown turned, a thin faint line under the new one (mock: width R × 0.012).</summary>
    public const double GhostStroke = 0.012;

    /// <summary>How wide a title or an artist may run, centred.</summary>
    public const double TextWidth = 1.5;

    /// <summary>How wide the quiet line may run, centred: the face is narrower down there.</summary>
    public const double LineWidth = 1.3;

    /// <summary>How long after the last detent the screen keeps the crown's look.</summary>
    public static readonly TimeSpan CrownHold = TimeSpan.FromSeconds(1);

    /// <summary>How long an edge's mark stays lit after its tap (mock: Next track, the right mark in Wave's glass).</summary>
    public static readonly TimeSpan MarkHold = TimeSpan.FromMilliseconds(Design.WatchTokens.Motion.FadeMs);
}
