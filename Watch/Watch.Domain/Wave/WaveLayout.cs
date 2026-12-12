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

    /// <summary>
    /// Library, between the time and the wave's highest crest (Phase 2, release 1): the landing page's way into Browse, where it
    /// can be seen. No mock draws it; nothing else on Now playing moved for it.
    /// </summary>
    public const double LibraryCentre = 0.36;

    /// <summary>How wide Library's pill may run, centred.</summary>
    public const double LibraryWidth = 0.8;

    /// <summary>How tall Library's pill is drawn (its touch target is the kit's whole one).</summary>
    public const double LibraryHeight = 0.16;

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

    // ---- P14 C4: Browse, Up next and the Undo ring ----

    /// <summary>Browse's first row (mock: Browse, R × 0.4) …</summary>
    public const double BrowseFirst = 0.4;

    /// <summary>… and one every R × 0.22 after it.</summary>
    public const double BrowsePitch = 0.22;

    /// <summary>A list's heading (mock: Podcasts, "Up next" at R × 0.3).</summary>
    public const double ListTitleCentre = 0.3;

    /// <summary>A list's first row (mock: Podcasts, R × 0.62) …</summary>
    public const double ListFirst = 0.62;

    /// <summary>… and one every R × 0.36 after it.</summary>
    public const double ListPitch = 0.36;

    /// <summary>How wide a row's quieter line may run (mock: Podcasts, fitted to R × 1.4).</summary>
    public const double ListWidth = 1.4;

    /// <summary>The Undo ring's glyph (mock: Filed, with Undo, as Dash draws it).</summary>
    public const double UndoGlyphCentre = 0.62;

    /// <summary>What was removed, under the ring.</summary>
    public const double UndoTitleCentre = 1.18;

    /// <summary>"Tap to undo", under that.</summary>
    public const double UndoPromptCentre = 1.4;

    // ---- P14 C5: the Now playing tile (mock: Tile: Now playing) ----

    /// <summary>The wave's resting line on the tile (mock: y = R × 0.95).</summary>
    public const double TileWaveCentre = 0.95;

    /// <summary>The title under it (mock: R × 1.42), or the sentence when nothing shows.</summary>
    public const double TileTitleCentre = 1.42;

    /// <summary>Where it plays, under the title (no mock draws it: the place line's own, a step lower).</summary>
    public const double TileLineCentre = 1.6;

    /// <summary>How wide the title may run (mock: fitted to R × 1.2).</summary>
    public const double TileTextWidth = 1.2;

    /// <summary>The top of the wave's own tap, which pauses or plays; above and below it a tap opens Now playing.</summary>
    public const double TileBandTop = 0.5;

    /// <summary>The bottom of the wave's own tap.</summary>
    public const double TileBandBottom = 1.34;
}
