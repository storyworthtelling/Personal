using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>Whether TIDAL's own app can play a chosen song behind Score, judged from what its media session says.</summary>
public class TidalAppTestTests
{
    private static readonly DateTimeOffset Asked = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    private static TidalAppReading Playing(double at, string title = "Harbour Light", double? length = 214) =>
        new(title, true, at, length);

    private static Track Song(string id, double seconds, TrackAvailability availability = TrackAvailability.Streaming) =>
        new(id, "Harbour Light", "Mara Lind", "Tides", "Mara Lind", 1, 1, "Folk", TimeSpan.FromSeconds(seconds),
            Availability: availability);

    [Fact]
    public void ASongPlayedPastAPreviewsLengthIsWhole()
    {
        var watch = new TidalAppWatch("Harbour Light", Asked);

        Assert.Null(watch.Observe(null, Asked.AddSeconds(1)));
        Assert.Null(watch.Observe(Playing(1), Asked.AddSeconds(3)));
        Assert.Null(watch.Observe(Playing(29), Asked.AddSeconds(31)));
        Assert.Equal(TidalAppOutcome.Whole, watch.Observe(Playing(36), Asked.AddSeconds(38)));
        Assert.Equal(TimeSpan.FromSeconds(3), watch.Took);
        Assert.Equal(214, watch.Length);
    }

    [Fact]
    public void ASongPickedUpInTheMiddleStillHasToPlayThatLong()
    {
        var watch = new TidalAppWatch("Harbour Light", Asked);

        Assert.Null(watch.Observe(Playing(90), Asked.AddSeconds(1)));
        Assert.Null(watch.Observe(Playing(92), Asked.AddSeconds(3)));
        Assert.Equal(90, watch.StartedFrom);
    }

    [Fact]
    public void AClipThatEndsOrMovesOnIsCutShort()
    {
        var ended = new TidalAppWatch("Harbour Light", Asked);
        ended.Observe(Playing(1, length: 30), Asked.AddSeconds(1));
        Assert.Null(ended.Observe(new TidalAppReading("Harbour Light", false, 30, 30), Asked.AddSeconds(31)));
        Assert.Equal(TidalAppOutcome.CutShort,
            ended.Observe(new TidalAppReading("Harbour Light", false, 30, 30), Asked.AddSeconds(60)));

        var movedOn = new TidalAppWatch("Harbour Light", Asked);
        movedOn.Observe(Playing(1), Asked.AddSeconds(1));
        Assert.Equal(TidalAppOutcome.CutShort, movedOn.Observe(Playing(1, "Low Water"), Asked.AddSeconds(31)));
    }

    [Fact]
    public void AnotherSongOrNothingIsSaidOnceTheWaitIsOver()
    {
        var wrong = new TidalAppWatch("Harbour Light", Asked);
        Assert.Null(wrong.Observe(Playing(3, "Low Water"), Asked.AddSeconds(5)));
        Assert.Equal(TidalAppOutcome.WrongSong, wrong.Observe(Playing(13, "Low Water"), Asked.AddSeconds(15)));

        var silent = new TidalAppWatch("Harbour Light", Asked);
        Assert.Equal(TidalAppOutcome.Ignored,
            silent.Observe(new TidalAppReading("Harbour Light", false, 0, 214), Asked.AddSeconds(15)));
        Assert.Null(silent.Took);
    }

    [Theory]
    [InlineData("Harbour Light", "harbour light", true)]
    [InlineData("Harbour Light", "Harbour Light (feat. Ivo Penn)", true)]
    [InlineData("Harbour Light - Live", "Harbour Light", true)]
    [InlineData("Harbour Light", "Harbour Lights", false)]
    [InlineData("Harbour Light", null, false)]
    public void TheTitleIsMatchedAsTidalWritesIt(string wanted, string? shown, bool same) =>
        Assert.Equal(same, TidalAppWatch.IsTheSong(wanted, shown));

    [Fact]
    public void TheTestTakesTheLastSavedTidalSongThatIsLongEnough()
    {
        var chosen = TidalAppTest.Choose(
        [
            Song("tidal:11", 200), Song("tidal:12", 214), Song("tidal:13", 40),
            Song("tidal:14", 300, TrackAvailability.Unavailable), Song("drive-1", 300, TrackAvailability.Local),
        ]);

        Assert.Equal("tidal:12", chosen?.Id);
        Assert.Equal("https://tidal.com/track/12", TidalAppTest.Link(chosen!));
        Assert.Null(TidalAppTest.Choose([]));
    }

    [Fact]
    public void OnlyAWholeSongWithNothingOverScoreIsOutOfSight()
    {
        var hidden = new TidalAppAttempt(TidalAppRequest.Search, TidalAppOutcome.Whole, Covered: false);
        var seen = hidden with { Covered = true };
        var ignored = new TidalAppAttempt(TidalAppRequest.Link, TidalAppOutcome.Ignored, Covered: false);

        Assert.StartsWith("It works.", TidalAppTest.Verdict([ignored, hidden]));
        Assert.Contains("doesn’t stay out of sight", TidalAppTest.Verdict([ignored, seen]));
        Assert.Contains("opening TIDAL", TidalAppTest.Verdict([ignored]));
        Assert.Contains("even when opened",
            TidalAppTest.Verdict([ignored, ignored with { Request = TidalAppRequest.InFront }]));
        Assert.Equal("Asked for by its name, the song played on past a preview’s length. Nothing came up over Score.",
            TidalAppTest.Words(hidden));
    }

    [Fact]
    public void EveryReasonItCantGoOnIsSaid()
    {
        foreach (var reach in Enum.GetValues<TidalAppReach>())
        {
            Assert.Equal(TidalAppTest.IsReached(reach), TidalAppTest.Problem(reach) is null);
        }
    }

    [Fact]
    public void TheLogSaysWhatHappenedAndNeverTheSong()
    {
        Assert.Equal("TIDAL APP reached directly (links no, searches yes, seeking yes)",
            TidalAppTest.ReachLine(TidalAppReach.Direct, false, true, true));
        Assert.Equal("TIDAL APP not reached: no notification access",
            TidalAppTest.ReachLine(TidalAppReach.NoAccess, false, false, false));
        Assert.Equal("TIDAL APP search: whole, started after 3 s at 1 s of 214 s, covered no",
            TidalAppTest.AttemptLine(new(TidalAppRequest.Search, TidalAppOutcome.Whole, false, TimeSpan.FromSeconds(3), 1.2, 214)));
        Assert.Equal("TIDAL APP in front: ignored, came back no",
            TidalAppTest.AttemptLine(new(TidalAppRequest.InFront, TidalAppOutcome.Ignored, true, CameBack: false)));
    }
}
