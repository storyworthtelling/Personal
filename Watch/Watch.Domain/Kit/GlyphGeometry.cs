namespace Watch.Domain.Kit;

/// <summary>
/// The kit's shapes as fractions (WD §3; mock: <c>glyph</c>, <c>ring</c>, "Filed, with Undo"). Glyph
/// figures are fractions of the glyph's side; ring figures are fractions of the face's radius, except
/// <see cref="UndoRingRadius"/>, which is a fraction of the undo glyph's side.
/// </summary>
public static class GlyphGeometry
{
    /// <summary>Dash: one short horizontal dash with round ends, from 0.3 to 0.7 of the side.</summary>
    public const double DashFrom = 0.3;

    public const double DashTo = 0.7;

    /// <summary>The dash's stroke: 14% of the glyph's width (WD §3).</summary>
    public const double DashStroke = 0.14;

    /// <summary>Wave: one full sine wave, one period, from 0.24 to 0.76 of the side (mock: <c>glyph</c>).</summary>
    public const double WaveFrom = 0.24;

    public const double WaveTo = 0.76;

    /// <summary>The sine's height either side of the middle, as a fraction of the side.</summary>
    public const double WaveLift = 0.14;

    /// <summary>The wave's stroke: 8% of the glyph's width (WD §3).</summary>
    public const double WaveStroke = 0.08;

    /// <summary>Straight pieces the glyph's sine is drawn with (mock: 40).</summary>
    public const int WaveSegments = 40;

    /// <summary>
    /// Beat: one heartbeat trace (mock: <c>glyph("Beat")</c>), flat, up, down through the middle and flat again, each corner
    /// as a fraction of the side across and down.
    /// </summary>
    public static readonly IReadOnlyList<(double X, double Y)> BeatTrace = [(0.22, 0.52), (0.4, 0.52), (0.47, 0.32), (0.55, 0.7), (0.61, 0.52), (0.78, 0.52)];

    /// <summary>The trace's stroke: 7.5% of the glyph's width (mock).</summary>
    public const double BeatStroke = 0.075;

    /// <summary>A glyph's glow in its own colour, as a fraction of its side.</summary>
    public const double Glow = 0.12;

    /// <summary>The undo glyph's side, as a fraction of the face's radius.</summary>
    public const double UndoGlyph = 0.5;

    /// <summary>The undo ring's radius, as a fraction of the undo glyph's side.</summary>
    public const double UndoRingRadius = 0.62;

    /// <summary>The undo ring's stroke, as a fraction of the face's radius.</summary>
    public const double UndoRingStroke = 0.014;

    /// <summary>A progress ring's radius (cadence, the rest timer), as a fraction of the face's radius.</summary>
    public const double RingRadius = 0.93;

    /// <summary>A progress ring's stroke, as a fraction of the face's radius.</summary>
    public const double RingStroke = 0.03;
}
