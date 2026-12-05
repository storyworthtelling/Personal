using Watch.Domain.Beat;

namespace Watch.Tests.Beat;

/// <summary>
/// The live readings on the wrist (P14 D4, W-7.1.4, A23, A29; mock: A run, A set, Ease off). A run shows how long it has gone,
/// then cadence, heart rate and distance side by side, the heart in Beat's colour; a ride and a row have no cadence to show; a
/// reading not yet in is a dash. A set shows "112 bpm" under its prompt once a heart rate is in. Ease off is the one buzz with
/// words, with the heart rate under it. Live heart rate is the only Body value the watch shows (A29), and only during a session.
/// </summary>
public class MovingScreenTests
{
    [Fact]
    public void ARunIsItsTimeAndThreeReadings()
    {
        var screen = MovingScreen.Of(BeatKind.Run, TimeSpan.FromSeconds(24 * 60 + 10), 168, 142, 3612);

        Assert.Equal("24:10", screen.Elapsed);
        Assert.Equal(
            [new MovingColumn("168", "spm", false), new MovingColumn("142", "bpm", true), new MovingColumn("3.6", "km", false)],
            screen.Columns);
    }

    [Fact]
    public void AnHourShowsItsHours()
    {
        Assert.Equal("1:05:09", MovingScreen.Of(BeatKind.Walk, new TimeSpan(1, 5, 9), null, null, 0).Elapsed);
        Assert.Equal("0:07", MovingScreen.Of(BeatKind.Walk, TimeSpan.FromSeconds(7.9), null, null, 0).Elapsed);
    }

    [Fact]
    public void AReadingNotYetInIsADash()
    {
        var screen = MovingScreen.Of(BeatKind.Treadmill, TimeSpan.Zero, null, null, 0);

        Assert.Equal(["–", "–", "0.0"], screen.Columns.Select(column => column.Value));
    }

    [Theory]
    [InlineData(BeatKind.Cycle)]
    [InlineData(BeatKind.Row)]
    public void ARideAndARowShowNoCadence(BeatKind kind)
    {
        var screen = MovingScreen.Of(kind, TimeSpan.FromMinutes(12), null, 131, 5049);

        Assert.Equal([new MovingColumn("131", "bpm", true), new MovingColumn("5.0", "km", false)], screen.Columns);
    }

    [Theory]
    [InlineData(0, "0.0")]
    [InlineData(49, "0.0")]
    [InlineData(50, "0.1")]
    [InlineData(12345, "12.3")]
    [InlineData(200000, "200.0")]
    public void DistanceIsKilometresToATenth(int metres, string shown)
    {
        Assert.Equal(shown, MovingScreen.Kilometres(metres));
    }

    [Fact]
    public void TheColumnsSitWhereTheMockDrawsThem()
    {
        Assert.Equal([0.5, 1.0, 1.5], MovingScreen.Centres(3));
        Assert.Equal([0.75, 1.25], MovingScreen.Centres(2));
    }

    [Fact]
    public void ASetShowsTheHeartOnceItIsIn()
    {
        Assert.Equal("112 bpm", SessionScreen.Heart(112));
        Assert.Null(SessionScreen.Heart(null));
    }

    [Fact]
    public void EaseOffIsTheWordsAndTheHeart()
    {
        var screen = EaseOffScreen.Of(176);

        Assert.Equal("Ease off", screen.Title);
        Assert.Equal("176 bpm", screen.Line);
        Assert.Null(EaseOffScreen.Of(null).Line);
        Assert.Equal(TimeSpan.FromSeconds(10), EaseOffScreen.Shown);
    }

    [Theory]
    [InlineData(SensorTrouble.HeartRefused, "Heart rate isn’t allowed, so it isn’t recorded.")]
    [InlineData(SensorTrouble.StepsRefused, "Steps aren’t allowed, so cadence isn’t recorded.")]
    [InlineData(SensorTrouble.Unavailable, "This watch can’t record this workout.")]
    public void WhyNothingIsMeasuredIsOnePlainSentence(SensorTrouble trouble, string words)
    {
        Assert.Equal(words, BeatWords.For(trouble));
    }

    [Fact]
    public void NoTroubleSaysNothing()
    {
        Assert.Null(BeatWords.For(SensorTrouble.None));
    }

    [Fact]
    public void TheRunScreensLinesAreTheMocks()
    {
        Assert.Equal(0.38, BeatLayout.MovingClock);
        Assert.Equal(0.86, BeatLayout.MovingValue);
        Assert.Equal(1.06, BeatLayout.MovingUnit);
        Assert.Equal(1.4, BeatLayout.MovingNote);
        Assert.Equal(0.92, BeatLayout.EaseOffTitle);
        Assert.Equal(1.2, BeatLayout.EaseOffLine);

        // The set's heart: the mock draws it at 1.7, where D3 put Stop, so it sits between the unit and the prompt.
        Assert.True(BeatLayout.SetHeart > BeatLayout.SetUnit && BeatLayout.SetHeart < BeatLayout.SetPrompt);
    }
}
