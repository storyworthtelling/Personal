using Folio.Domain.Analysis;

namespace Folio.Domain.Reading;

/// <summary>
/// The round table is held only when the readers' average score reaches <see cref="MinimumAverage"/>
/// (owner's ruling). Unscored reads are left out; with no scores there is no average, so no table.
/// </summary>
public static class RoundTableGate
{
    public const double MinimumAverage = 6.5;

    public static bool Allows(IEnumerable<Review> readers)
    {
        var scores = readers.Where(read => read.Score is >= 1 and <= 10).Select(read => read.Score).ToList();
        return scores.Count > 0 && scores.Average() >= MinimumAverage;
    }
}
