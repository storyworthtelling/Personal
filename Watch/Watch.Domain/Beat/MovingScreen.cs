using System.Globalization;

namespace Watch.Domain.Beat;

/// <summary>One reading on the run screen: the value, its unit, and whether it is the heart, drawn in Beat's colour.</summary>
public sealed record MovingColumn(string Value, string Unit, bool Lit);

/// <summary>The run screen (mock: A run): how long it has gone, then the readings side by side.</summary>
public sealed record MovingScreen(string Elapsed, IReadOnlyList<MovingColumn> Columns)
{
    /// <summary>A reading not yet in.</summary>
    public const string Dash = "–";

    /// <summary>
    /// A run, a walk, the treadmill, a ride or a row (P14 D4, W-7.1.4, A23, A29): on foot, cadence, heart rate and distance;
    /// a ride and a row, heart rate and distance (no pedalling or stroke rate to show). Live heart rate is the only Body value the
    /// watch shows, and only during a session.
    /// </summary>
    public static MovingScreen Of(BeatKind kind, TimeSpan elapsed, int? cadence, int? heart, int metres)
    {
        var columns = new List<MovingColumn>();
        if (HealthPlan.OnFoot(kind))
        {
            columns.Add(new MovingColumn(Whole(cadence), BeatWords.Spm, false));
        }
        columns.Add(new MovingColumn(Whole(heart), BeatWords.Bpm, true));
        columns.Add(new MovingColumn(Kilometres(metres), BeatWords.Km, false));
        return new MovingScreen(Clock(elapsed), columns);
    }

    /// <summary>Kilometres to a tenth, rounded half away from zero: 50 m is "0.1".</summary>
    public static string Kilometres(int metres) =>
        (Math.Round(Math.Max(0, metres) / 100m, MidpointRounding.AwayFromZero) / 10m).ToString("0.0", CultureInfo.InvariantCulture);

    /// <summary>Where each column's centre sits across the screen, as a fraction of the radius from its left (mock: 0.5, 1, 1.5).</summary>
    public static IReadOnlyList<double> Centres(int count) => count switch
    {
        3 => [0.5, 1.0, 1.5],
        2 => [0.75, 1.25],
        1 => [1.0],
        _ => throw new ArgumentOutOfRangeException(nameof(count), count, "The run screen has one to three columns."),
    };

    // "24:10", "1:05:09": whole seconds gone, rounded down.
    private static string Clock(TimeSpan elapsed)
    {
        var seconds = (int)Math.Floor(Math.Max(0, elapsed.TotalSeconds));
        return seconds >= 3600
            ? $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}"
            : $"{seconds / 60}:{seconds % 60:00}";
    }

    private static string Whole(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? Dash;
}

/// <summary>Ease off, the one buzz with words (A24; mock: Ease off): the words, and the heart rate under them once it is in.</summary>
public sealed record EaseOffScreen(string Title, string? Line)
{
    /// <summary>How long Ease off stays over the session unless tapped away. Chosen, not measured.</summary>
    public static readonly TimeSpan Shown = TimeSpan.FromSeconds(10);

    public static EaseOffScreen Of(int? heart) => new(BeatWords.EaseOff, SessionScreen.Heart(heart));
}
