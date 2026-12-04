using Watch.Domain.Wave;
using Watch.Tests.Guard;

namespace Watch.Tests.Wave;

/// <summary>
/// A track near a tempo, chosen as Score's Workout chooses (A84, A21; Score's <c>TempoPool</c>): half and double time count,
/// within six beats a minute, the closest first, then by id; a track nobody measured stays out.
/// </summary>
public class TempoMatchTests
{
    private static readonly string ScoresPool = Path.Combine(WatchFiles.RepoRoot(), "FocusPhone", "Codex.Domain", "Music", "TempoPool.cs");

    [Fact]
    public void TheToleranceIsScores()
    {
        Assert.Equal(6, TempoMatch.Tolerance);
        Assert.Contains($"public const int Tolerance = {TempoMatch.Tolerance};", File.ReadAllText(ScoresPool), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(160, 160, 0)]
    [InlineData(80, 160, 0)]
    [InlineData(170, 85, 0)]
    [InlineData(118, 120, 2)]
    [InlineData(100, 160, 40)]
    public void HalfAndDoubleTimeCount(int bpm, int target, int distance)
    {
        Assert.Equal(distance, TempoMatch.Distance(bpm, target));
    }

    [Fact]
    public void AnUnmeasuredTrackHasNoDistance()
    {
        Assert.Null(TempoMatch.Distance(0, 120));
        Assert.Null(TempoMatch.Distance(-4, 120));
    }

    [Theory]
    [InlineData(80, 160, 160)]
    [InlineData(118, 120, 118)]
    [InlineData(170, 90, 85)]
    [InlineData(0, 120, 0)]
    public void ATracksTempoIsTakenAtTheTimeNearestTheStep(int bpm, int target, int effective)
    {
        Assert.Equal(effective, TempoMatch.Effective(bpm, target));
    }

    [Fact]
    public void TheClosestIsPickedThenByItsId()
    {
        TempoTrack[] queued = [new("t3333333333333333", 158), new("t2222222222222222", 81), new("t1111111111111111", 159), new("t0000000000000000", 0)];

        Assert.Equal("t2222222222222222", TempoMatch.Pick(queued, 162)!.Id);
        Assert.Equal("t1111111111111111", TempoMatch.Pick([new("t3333333333333333", 158), new("t1111111111111111", 162)], 160)!.Id);
    }

    [Fact]
    public void NothingNearIsNothing()
    {
        Assert.Null(TempoMatch.Pick([new("t1111111111111111", 120), new("t2222222222222222", 0)], 160));
        Assert.Null(TempoMatch.Pick([], 160));
    }
}
