using Watch.Domain.Beat;

namespace Watch.Tests.Beat;

/// <summary>Beat's ids (P14 D1): a planned session by a digest of Constitution's key, worked out apart in Python; the wrist's own by shape.</summary>
public class BeatIdsTests
{
    [Theory]
    [InlineData("invented-plan-key", "w8f26bdc698f971d5")]
    [InlineData("another-key", "w644802ea0e8e2975")]
    public void AWorkoutIsADigestOfItsKey(string key, string id)
    {
        Assert.Equal(id, BeatIds.Workout(key));
        Assert.True(BeatIds.IsWorkout(id));
    }

    [Fact]
    public void TheSameKeyIsTheSameId()
    {
        Assert.Equal(BeatIds.Workout("invented-plan-key"), BeatIds.Workout("invented-plan-key"));
        Assert.NotEqual(BeatIds.Workout("invented-plan-key"), BeatIds.Workout("invented-plan-key "));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("w0123456789abcde")]
    [InlineData("w0123456789abcdef0")]
    [InlineData("w0123456789ABCDEF")]
    [InlineData("t0123456789abcdef")]
    [InlineData("sam-tuesday-strength")]
    public void AWorkoutIdHasItsShape(string? id)
    {
        Assert.False(BeatIds.IsWorkout(id));
    }

    [Theory]
    [InlineData("beat-1", true)]
    [InlineData("s", true)]
    [InlineData("Beat-1", false)]
    [InlineData("beat 1", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void TheWristNamesItsOwnSessions(string? id, bool act)
    {
        Assert.Equal(act, BeatIds.IsAct(id));
    }

    [Fact]
    public void AnActIsAtMostSixtyFour()
    {
        Assert.True(BeatIds.IsAct(new string('a', 64)));
        Assert.False(BeatIds.IsAct(new string('a', 65)));
    }
}
