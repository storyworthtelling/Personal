using Codex.Domain.Charts;
using Xunit;

namespace Codex.Tests.Charts;

public class BeatFinderTests
{
    private const int Rate = 22_050;
    private static readonly string[] Verse = ["Ab", "Eb/G", "Fm7", "Db", "Ab", "Eb", "Db", "Eb7", "Ab", "Eb/G", "Fm7", "Db"];

    [Theory]
    [InlineData(72, 4)]
    [InlineData(92, 4)]
    [InlineData(118, 4)]
    [InlineData(132, 4)]
    [InlineData(96, 3)]
    public void EveryBeatAndBarIsFoundWhereItFalls(double bpm, int beatsInBar)
    {
        var song = new InventedSong { Chords = Verse, Bpm = bpm, BeatsInBar = beatsInBar };

        var grid = BeatFinder.Find(song.Sound(Rate), Rate, song.Notes())!;

        Assert.Equal(beatsInBar, grid.BeatsInBar);
        Assert.InRange(grid.BeatsPerMinute, bpm * 0.985, bpm * 1.015);
        for (var bar = 1; bar < Verse.Length - 1; bar++)
        {
            var at = song.Lead + (bar * beatsInBar * song.Beat);
            Assert.Contains(Enumerable.Range(0, grid.Bars), found => Math.Abs(grid.BarStart(found) - at) < 0.07);
        }
        Assert.InRange(grid.Bars, Verse.Length, Verse.Length + 1);
    }

    [Fact]
    public void ABandThatDriftsIsFollowed()
    {
        // Speeds up from 88 to 100 across the song: one fixed tempo would be bars out by the end.
        var (beats, at) = (new List<double>(), 0.3);
        for (var beat = 0; beat < 96; beat++)
        {
            beats.Add(at);
            at += 60 / (88 + (beat * 12 / 95.0));
        }
        var sound = new float[(int)((at + 0.5) * Rate)];
        foreach (var beat in beats)
        {
            for (var i = 0; i < 2000; i++)
            {
                sound[(int)(beat * Rate) + i] += (float)(0.5 * Math.Exp(-i / 300.0) * Math.Sin(i * 0.2));
            }
        }

        var grid = BeatFinder.Find(sound, Rate, [])!;

        Assert.All(beats.Skip(2).SkipLast(2), beat => Assert.True(grid.Beats.Min(found => Math.Abs(found - beat)) < 0.05));
        Assert.InRange(grid.Beats.Count, 95, 102);
    }

    [Fact]
    public void SilenceHasNoBeat() => Assert.Null(BeatFinder.Find(new float[Rate * 20], Rate, []));

    [Fact]
    public void ATimeIsAPlaceInTheBeats()
    {
        var grid = new InventedSong { Chords = ["C", "G"], Bpm = 60, Lead = 1 }.Grid();
        Assert.Equal(2.5, grid.PlaceOf(3.5), 6);
        Assert.Equal(3.5, grid.TimeAt(2.5), 6);
        Assert.Equal(-0.5, grid.PlaceOf(0.5), 6);
        Assert.Equal(2, grid.Bars);
    }
}
