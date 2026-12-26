using Codex.Domain.Charts;
using Xunit;

namespace Codex.Tests.Charts;

public class ChordFinderTests
{
    private static string[] Bars(InventedSong song)
    {
        var (key, chords) = ChordFinder.Find(song.Notes(), song.Grid());
        return [.. Enumerable.Range(0, song.Chords.Length).Select(bar =>
            chords.Last(chord => chord.Beat <= bar * song.BeatsInBar).Chord.Name(key).Replace('♭', 'b').Replace('♯', '#'))];
    }

    [Fact]
    public void AVersesChordsAreFoundBarByBar()
    {
        string[] verse = ["Ab", "Eb/G", "Fm7", "Db", "Ab", "Eb", "Db", "Eb7"];
        Assert.Equal(verse, Bars(new InventedSong { Chords = verse }));
    }

    [Fact]
    public void EveryKindIsTold()
    {
        string[] song = ["C", "Am", "F", "Gsus4", "G7", "C", "Fmaj7", "Dm", "G", "C"];
        Assert.Equal(song, Bars(new InventedSong { Chords = song }));
    }

    [Theory]
    [InlineData("C G Am F C F G C", 0, false)]
    [InlineData("Am F G Am Dm E7 Am Am", 9, true)]
    [InlineData("Ab Eb/G Fm7 Db Ab Eb Db Eb7", 8, false)]
    [InlineData("G D Em C G D C G", 7, false)]
    public void TheKeyIsTheSongs(string chords, int tonic, bool minor)
    {
        var song = new InventedSong { Chords = chords.Split(' ') };
        Assert.Equal(new MusicKey(tonic, minor), ChordFinder.Find(song.Notes(), song.Grid()).Key);
    }

    [Fact]
    public void AHeldChordIsOneChord()
    {
        var song = new InventedSong { Chords = ["C", "C", "C", "G"] };
        var (_, chords) = ChordFinder.Find(song.Notes(), song.Grid());
        Assert.Equal([0, 12], chords.Select(chord => chord.Beat));
        Assert.Equal([12, 4], chords.Select(chord => chord.Beats));
    }

    [Fact]
    public void ATunesPassingNotesDoNotChangeTheChord()
    {
        var song = new InventedSong
        {
            Chords = ["C", "C", "F", "G"],
            Tune = [(76, 1), (77, 1), (79, 1), (81, 1), (79, 1), (77, 1), (74, 1), (76, 1), (81, 2), (79, 2), (74, 4)],
        };
        Assert.Equal(["C", "C", "F", "G"], Bars(song));
    }

    [Fact]
    public void AChordHeardHalfAndHalfIsMarkedUnsureAndOffersTheOther()
    {
        // A bar of C and E and nothing else: C and Am share both.
        var song = new InventedSong { Chords = ["C", "F", "G", "C"] };
        var grid = song.Grid();
        HeardNote[] notes =
        [
            .. song.Notes().Where(note => note.Start >= grid.BarStart(1) - 0.01),
            .. Enumerable.Range(0, 4).SelectMany(beat => new[] { 60, 64 }.Select(pitch =>
                new HeardNote(grid.TimeAt(beat), grid.TimeAt(beat + 0.9), pitch, 0.5))),
        ];

        var first = ChordFinder.Find(notes, grid).Chords[0];

        Assert.False(first.Sure);
        Assert.Contains(new Chord(9, ChordKind.Minor), first.Others.Append(first.Chord));
        Assert.True(ChordFinder.Find(song.Notes(), grid).Chords[0].Sure);
    }

    [Fact]
    public void BarsNobodyPlaysInHaveNoChord()
    {
        var song = new InventedSong { Chords = ["C", "F", "G", "C"] };
        var grid = song.Grid();
        var notes = song.Notes().Where(note => note.Start < grid.BarStart(1) - 0.01 || note.Start >= grid.BarStart(3) - 0.01).ToList();

        var chords = ChordFinder.Find(notes, grid).Chords;

        Assert.Equal([0, 12], chords.Select(chord => chord.Beat));
        Assert.Equal(4, chords[0].Beats);
    }
}
