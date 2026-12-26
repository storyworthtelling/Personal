using Codex.Domain.Charts;
using Xunit;

namespace Codex.Tests.Charts;

public class LineFinderTests
{
    private static readonly (int Pitch, double Beats)[] Tune =
        [(0, 0.5), (75, 0.5), (80, 1), (82, 0.5), (84, 0.5), (84, 1), (84, 0.5), (82, 0.5), (79, 2), (0, 1)];

    private static readonly InventedSong Song = new() { Chords = ["Ab", "Eb/G"], Tune = Tune };

    [Fact]
    public void TheTuneIsWrittenDownInSixteenths()
    {
        var melody = LineFinder.Melody(Song.Notes(), Song.Grid());

        Assert.Equal(
            [new LineNote(2, 2, 75), new(4, 4, 80), new(8, 2, 82), new(10, 2, 84), new(12, 4, 84), new(16, 2, 84), new(18, 2, 82), new(20, 8, 79)],
            melody);
    }

    [Fact]
    public void TheBassIsTheLowestLine()
    {
        var bass = LineFinder.Bass(Song.Notes(), Song.Grid());

        Assert.Equal([32, 32, 32, 32, 31, 31, 31, 31], bass.Select(note => note.Pitch));
        Assert.Equal([0, 4, 8, 12, 16, 20, 24, 28], bass.Select(note => note.Step));
        Assert.All(bass, note => Assert.Equal(4, note.Steps));
    }

    [Fact]
    public void AStrayHighNoteIsNotTheTune()
    {
        var grid = Song.Grid();
        var notes = Song.Notes().Append(new HeardNote(grid.TimeAt(2), grid.TimeAt(2.2), 103, 0.35)).ToList();

        Assert.DoesNotContain(LineFinder.Melody(notes, grid), note => note.Pitch == 103);
    }

    [Fact]
    public void ALineNeverSoundsTwoNotesAtOnce()
    {
        foreach (var line in new[] { LineFinder.Melody(Song.Notes(), Song.Grid()), LineFinder.Bass(Song.Notes(), Song.Grid()) })
        {
            Assert.All(line.Zip(line.Skip(1)), pair => Assert.True(pair.First.Step + pair.First.Steps <= pair.Second.Step));
        }
    }
}
