namespace Watch.Domain.Beat;

/// <summary>
/// Where Beat's screens place their lines (P14 D3; mock: Today's workout, A set, Rest, Done): the centre of each, as a fraction
/// of the screen's radius from its top, as the mockup draws it. The glyph and the time at the head are Dash's own places.
/// </summary>
public static class BeatLayout
{
    public const double GlyphTop = 0.2;

    public const double GlyphSide = 0.18;

    public const double TimeCentre = 0.13;

    public const double TodayTitle = 0.64;

    public const double TodaySummary = 0.84;

    public const double StartCentre = 1.2;

    public const double StartWidth = 0.7;

    public const double PillHeight = 0.2;

    public const double TodayChange = 1.5;

    /// <summary>The quiet line on Today, under the change.</summary>
    public const double TodayQuiet = 1.68;

    public const double SetName = 0.4;

    public const double SetLine = 0.58;

    public const double SetBig = 0.92;

    public const double SetUnit = 1.16;

    public const double SetPrompt = 1.48;

    public const double RestHeading = 0.52;

    public const double RestClock = 0.82;

    public const double RestNext = 1.14;

    /// <summary>Stop, which no mockup draws: a quiet word at the foot of a set and a rest.</summary>
    public const double Stop = 1.7;

    public const double DoneTitle = 0.66;

    public const double DoneSummary = 0.84;

    public const double DoneLine = 1.18;
}
