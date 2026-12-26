using Codex.Domain.Charts;
using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Charts;

public class FollowAlongTests
{
    // Four beats to a bar, half a second to a beat: a bar every two seconds.
    private static FollowAlong Sung(ChartPart part = ChartPart.Piano) => FollowAlong.Of(ChartSamples.Sung(), ChartSamples.Words(), part);

    [Fact]
    public void EachChordIsARowWithTheWordsUnderIt()
    {
        var rows = Sung().Rows;
        Assert.Equal("Intro", rows[0].Section);
        Assert.Equal([0, 1], rows[0].Bars.Select(bar => bar.Bar)); // nobody sings the intro, so it is bars
        Assert.Equal(["G", "D", "Em", "C"], rows.Skip(1).Take(4).Select(row => row.Name));
        Assert.Equal(["one two three four", "five six more eight", "nine ten one two", "three four five six"], rows.Skip(1).Take(4).Select(row => row.Text));
        Assert.Equal([4.0, 6.0, 8.0, 10.0], rows.Skip(1).Take(4).Select(row => row.At));
        Assert.Equal(rows.Select(row => row.At).Order(), rows.Select(row => row.At));
    }

    [Theory]
    [InlineData(0.0, 0, 0, 0)]
    [InlineData(2.1, 0, 1, 0)]
    [InlineData(5.6, 1, 2, 3)]
    [InlineData(6.0, 2, 3, 0)]
    [InlineData(500, 8, 9, 3)]
    public void TheRowTheBarAndTheBeatFollowTheSong(double time, int row, int bar, int beat)
    {
        var now = Sung().At(time);
        Assert.Equal((bar, beat), (now.Bar, now.Beat));
        Assert.Equal(row, Math.Min(now.Row, 8));
        Assert.True(now.Started);
    }

    [Fact]
    public void TheChordPlayingIsNamedWithItsNotes()
    {
        var follow = Sung();
        var card = follow.Card(follow.At(8.2));
        Assert.Equal(("Now", "Em"), (card.Label, card.Name));
        Assert.Equal(["B", "E", "G"], card.Line.Split(' ').Order());
        Assert.NotNull(card.Position);
        Assert.Null(card.Shape);
    }

    [Fact]
    public void BeforeTheFirstBeatTheFirstChordIsComingUp()
    {
        var chart = ChartSamples.Sung();
        chart = chart with { Grid = chart.Grid with { Beats = [.. chart.Grid.Beats.Select(beat => beat + 3)] } };
        var follow = FollowAlong.Of(chart, Lyrics.None, ChartPart.Piano);
        var now = follow.At(1);
        Assert.False(now.Started);
        Assert.Equal((-1, -1), (now.Row, now.Bar));
        Assert.Equal(("First chord", "G"), (follow.Card(now).Label, follow.Card(now).Name));
    }

    [Fact]
    public void ABarTheRoomDrownedOutSaysSo()
    {
        var chart = ChartSamples.Sung();
        chart = chart with { BlankBars = [1], Chords = [.. chart.Chords.Where(chord => chord.Beat != 4)] };
        var follow = FollowAlong.Of(chart, ChartSamples.Words(), ChartPart.Guitar);
        var card = follow.Card(follow.At(2.5));
        Assert.Equal(ChartPages.BarNotHeard, card.Name);
        Assert.Equal(["G", ChartPages.BarNotHeard], follow.Rows[0].Bars.Select(follow.NamesIn));
        Assert.Null(card.Shape);
    }

    [Fact]
    public void TheGuitarShowsItsShapeAndItsCapo()
    {
        var chart = ChartSamples.Sung() with { Capo = 2 };
        var follow = FollowAlong.Of(chart, ChartSamples.Words(), ChartPart.Guitar);
        var card = follow.Card(follow.At(0));
        Assert.Equal(("F", "Capo on fret 2"), (card.Name, card.Line));
        Assert.NotNull(card.Shape);
        Assert.Equal("F", follow.Rows[1].Name);
    }

    [Fact]
    public void TheAltoReadsItsOwnNotesAndHasNoKeyboard()
    {
        var follow = Sung(ChartPart.AltoSax);
        var card = follow.Card(follow.At(0));
        Assert.Equal("E", card.Name);
        Assert.Equal(["B", "E", "G♯"], card.Line.Split(' ').Order());
        Assert.Null(card.Position);
    }

    /// <summary>The recording can't be moved, so playing with it is in its own key whatever the pages were moved to.</summary>
    [Fact]
    public void AMovedChartIsFollowedInTheRecordingsKey()
    {
        var chart = ChartSamples.Sung() with { Moved = 3, Capo = 4 };
        var recorded = ChartPages.AsRecorded(chart);
        Assert.Equal((0, null), (recorded.Moved, recorded.Capo));

        var follow = FollowAlong.Of(chart, ChartSamples.Words(), ChartPart.Piano);
        Assert.Equal(("Now, in the recording’s key", "G"), (follow.Card(follow.At(0)).Label, follow.Card(follow.At(0)).Name));

        var stayed = ChartSamples.Sung() with { Capo = 4 };
        Assert.Same(stayed, ChartPages.AsRecorded(stayed));
    }

    [Fact]
    public void ASongWithNoTimedWordsShowsItsBars()
    {
        var follow = FollowAlong.Of(ChartSamples.Sung(), Lyrics.None, ChartPart.Piano);
        Assert.All(follow.Rows, row => Assert.NotEmpty(row.Bars));
        Assert.Equal(Enumerable.Range(0, 10), follow.Rows.SelectMany(row => row.Bars).Select(bar => bar.Bar));
        Assert.Equal(["Intro", "Verse 1", "Chorus"], follow.Rows.Select(row => row.Section).OfType<string>());
        Assert.Equal(1, follow.At(5).Row);
    }

    [Theory]
    [InlineData(-0.5, -1)]
    [InlineData(0.0, 0)]
    [InlineData(0.49, 1)] // a hair early still counts, so the band never lags a rounded clock
    [InlineData(0.6, 1)]
    [InlineData(99, 39)]
    public void TheBeatAtATime(double time, int beat) => Assert.Equal(beat, ChartSamples.Sung().Grid.BeatAt(time));

    [Fact]
    public void AScoreHasABandForEachBar()
    {
        var chart = ChartSamples.Sung() with { Bass = [.. Enumerable.Range(0, 10).Select(bar => new LineNote(bar * 16, 16, 43))] };
        var systems = ScoreEngraver.Engrave(ScoreParts.Bass(chart), 40, (text, kind) => text.Length * ScoreEngraver.Size(kind) * 0.5);
        Assert.True(systems.Count > 1);
        foreach (var system in systems)
        {
            foreach (var bar in system.Bars)
            {
                var band = system.BandOf(bar.Bar)!.Value;
                Assert.Equal((bar.Left * system.Scale, bar.Right * system.Scale), (band.Left, band.Right));
                Assert.InRange(band.Top, 0, band.Bottom - (4 * system.Scale));
                Assert.InRange(band.Bottom, 0, system.Height * system.Scale);
            }
            Assert.Null(system.BandOf(system.Until));
        }
    }
}
