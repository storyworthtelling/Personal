using System.Globalization;

namespace Codex.Domain.Plate;

/// <summary>What the editor's tools and its status line say (the Plate card's approved boards 1 to 4), in words.</summary>
public static class EditWords
{
    public static string Straighten(double degrees) => degrees switch
    {
        0 => "level",
        < 0 => $"{Degrees(-degrees)} to the left",
        _ => $"{Degrees(degrees)} to the right",
    };

    public static string Exposure(int steps) => Track(steps, "brighter", "darker");

    public static string Contrast(int steps) => Track(steps, "more", "less");

    public static string Warmth(int steps) => Track(steps, "warm", "cool");

    /// <summary>What has been done, and that nothing is written until Send; "As taken" while nothing has.</summary>
    public static string Status(PhotoEdit edit)
    {
        var done = new List<string>();
        if (!edit.Crop.IsWhole)
        {
            done.Add("cropped");
        }
        if (edit.QuarterTurns != 0)
        {
            done.Add("turned");
        }
        if (edit.Straighten != 0)
        {
            done.Add("straightened");
        }
        if (edit.Exposure != 0)
        {
            done.Add(edit.Exposure > 0 ? "lighter" : "darker");
        }
        if (edit.Contrast != 0)
        {
            done.Add(edit.Contrast > 0 ? "more contrast" : "less contrast");
        }
        if (edit.Tint != 0)
        {
            done.Add(edit.Tint > 0 ? "warmer" : "cooler");
        }
        if (edit.Filter != PhotoFilter.None)
        {
            done.Add(PhotoEdit.NameOf(edit.Filter).ToLowerInvariant());
        }

        if (done.Count == 0)
        {
            return "As taken";
        }

        var said = string.Join(", ", done);
        return $"{char.ToUpperInvariant(said[0])}{said[1..]} · not saved until you send";
    }

    private static string Track(int steps, string up, string down) => steps switch
    {
        0 => "as taken",
        > 0 => $"{up} {steps}",
        _ => $"{down} {-steps}",
    };

    // A half degree keeps its point; a whole one does not. Not a count: a degree reading like the clock's time.
    private static string Degrees(double degrees) =>
        degrees.ToString(degrees % 1 == 0 ? "0" : "0.0", CultureInfo.InvariantCulture) + "°";
}
