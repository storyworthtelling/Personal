using Codex.Domain.Charts;
using Xunit;

namespace Codex.Tests.Charts;

public class ChordTests
{
    private static readonly MusicKey AFlat = new(8, Minor: false);
    private static readonly MusicKey G = new(7, Minor: false);

    [Theory]
    [InlineData(0, false, "C", 0)]
    [InlineData(8, false, "A♭", -4)]
    [InlineData(7, false, "G", 1)]
    [InlineData(6, false, "F♯", 6)]
    [InlineData(1, false, "D♭", -5)]
    [InlineData(11, false, "B", 5)]
    [InlineData(9, true, "A minor", 0)]
    [InlineData(2, true, "D minor", -1)]
    [InlineData(3, true, "E♭ minor", -6)]
    [InlineData(8, true, "G♯ minor", 5)]
    public void AKeyIsNamedAndSignedAsPrintedMusicDoes(int tonic, bool minor, string name, int fifths)
    {
        var key = new MusicKey(tonic, minor);
        Assert.Equal(name, key.Name);
        Assert.Equal(fifths, key.Fifths);
    }

    [Theory]
    [InlineData(8, ChordKind.Major, null, "A♭")]
    [InlineData(3, ChordKind.Major, 7, "E♭/G")]
    [InlineData(5, ChordKind.Minor7, null, "Fm7")]
    [InlineData(3, ChordKind.Dominant7, null, "E♭7")]
    [InlineData(1, ChordKind.Major7, null, "D♭maj7")]
    [InlineData(3, ChordKind.Suspended4, null, "E♭sus4")]
    [InlineData(7, ChordKind.Diminished, null, "Gdim")]
    public void AChordIsSpelledInItsKey(int root, ChordKind kind, int? bass, string name) =>
        Assert.Equal(name, new Chord(root, kind, bass).Name(AFlat));

    [Fact]
    public void ABassNoteIsSpelledFromTheChordNotTheKey()
    {
        Assert.Equal("D/F♯", new Chord(2, ChordKind.Major, 6).Name(G));
        Assert.Equal("A7/C♯", new Chord(9, ChordKind.Dominant7, 1).Name(new MusicKey(5, false)));
    }

    [Fact]
    public void TheNotesInAChordAreSpelledInThirds()
    {
        Assert.Equal(["F", "A♭", "C", "E♭"], new Chord(5, ChordKind.Minor7).Notes(AFlat));
        Assert.Equal(["A", "C♯", "E", "G"], new Chord(9, ChordKind.Dominant7).Notes(new MusicKey(2, true)));
        Assert.Equal(["B♭", "D♭", "F♭"], new Chord(10, ChordKind.Diminished).Notes(AFlat));
    }

    [Fact]
    public void AMinorKeysLeadingNoteIsRaised() =>
        Assert.Equal("G♯dim", new Chord(8, ChordKind.Diminished).Name(new MusicKey(9, true)));

    [Fact]
    public void MovingAChordMovesItsBassToo()
    {
        var moved = new Chord(3, ChordKind.Major, 7).Moved(-1);
        Assert.Equal(new Chord(2, ChordKind.Major, 6), moved);
        Assert.Equal(new Chord(11, ChordKind.Minor), new Chord(0, ChordKind.Minor).Moved(-1));
        Assert.Equal(G, AFlat.Moved(-1));
    }
}
