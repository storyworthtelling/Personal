using Folio.Domain.Analysis;
using Folio.Domain.Reading;

namespace Folio.Tests.Reading;

/// <summary>Owner's ruling: the round table is held only for a book whose readers' average score is 6.5 or higher.</summary>
public class RoundTableGateTests
{
    private static Review Read(string persona, int score) =>
        new(persona, "v", "a", [], [], "") { Score = score };

    [Fact]
    public void AnAverageOfSixAndAHalfHoldsTheTable() =>
        Assert.True(RoundTableGate.Allows([Read("a", 6), Read("b", 7)]));

    [Fact]
    public void AnAverageBelowSixAndAHalfSkipsTheTable() =>
        Assert.False(RoundTableGate.Allows([Read("a", 6), Read("b", 6), Read("c", 7)]));

    [Fact]
    public void UnscoredReadsAreLeftOutOfTheAverage() =>
        Assert.True(RoundTableGate.Allows([Read("a", 0), Read("b", 8)]));

    [Fact]
    public void NoScoresAtAllSkipsTheTable() =>
        Assert.False(RoundTableGate.Allows([Read("a", 0)]));
}
