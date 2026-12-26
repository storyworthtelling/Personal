using Codex.Domain.Charts;
using Xunit;

namespace Codex.Tests.Charts;

public class GuitarShapesTests
{
    public static TheoryData<int, ChordKind> EveryChord()
    {
        var all = new TheoryData<int, ChordKind>();
        foreach (var kind in Enum.GetValues<ChordKind>())
        {
            for (var root = 0; root < 12; root++)
            {
                all.Add(root, kind);
            }
        }
        return all;
    }

    [Theory]
    [MemberData(nameof(EveryChord))]
    public void EveryShapeSoundsItsChordAndFitsAHand(int root, ChordKind kind)
    {
        foreach (var chord in Enumerable.Range(0, 12).Select(bass => new Chord(root, kind, bass)).Prepend(new Chord(root, kind)))
        {
            var shape = GuitarShapes.For(chord);
            var sounds = shape.Pitches.Select(pitch => pitch % 12).ToList();
            var name = chord.Name(new MusicKey(0, false));
            Assert.True(sounds[0] == chord.Lowest, $"{name} has the wrong bass: {string.Join(' ', shape.Frets)}");
            Assert.True(sounds.Skip(1).All(note => chord.Holds(note) || note == chord.Lowest), $"{name} has a wrong note: {string.Join(' ', shape.Frets)}");
            var needed = chord.Steps.Where(step => chord.Steps.Count == 3 || step != 7).Select(step => (root + step) % 12);
            Assert.True(needed.All(sounds.Contains), $"{name} is missing a note: {string.Join(' ', shape.Frets)}");
            Assert.InRange(shape.Fingers, 0, 4);
            Assert.InRange(shape.Reach, 0, 4);
            Assert.InRange(shape.Frets.Max(), 0, 14);
        }
    }

    [Theory]
    [InlineData(7, ChordKind.Major, null, "3 2 0 0 0 3")]
    [InlineData(2, ChordKind.Major, 6, "2 0 0 2 3 2")]
    [InlineData(4, ChordKind.Minor7, null, "0 2 2 0 3 0")]
    [InlineData(5, ChordKind.Major, null, "1 3 3 2 1 1")]
    [InlineData(10, ChordKind.Major, null, "-1 1 3 3 3 1")]
    [InlineData(7, ChordKind.Major, 7, "3 2 0 0 0 3")]
    public void TheShapesGuitaristsKnow(int root, ChordKind kind, int? bass, string frets) =>
        Assert.Equal(frets, string.Join(' ', GuitarShapes.For(new Chord(root, kind, bass)).Frets));

    [Fact]
    public void ABarreIsOneFinger()
    {
        var f = GuitarShapes.For(new Chord(5, ChordKind.Major));
        Assert.True(f.Barred);
        Assert.Equal(4, f.Fingers);
        Assert.Equal(1, f.TopFret);
        Assert.Equal(4, GuitarShapes.For(new Chord(8, ChordKind.Major)).TopFret);
        Assert.False(GuitarShapes.For(new Chord(2, ChordKind.Major)).Barred);
    }

    [Fact]
    public void TheCapoGoesWhereTheShapesAreEasiest()
    {
        // The song on the approved board, in A♭.
        Chord[] flats = [new(8, ChordKind.Major), new(3, ChordKind.Major, 7), new(5, ChordKind.Minor7), new(1, ChordKind.Major), new(3, ChordKind.Major), new(3, ChordKind.Dominant7)];
        Assert.Equal(1, Capo.Easiest(Placed(flats)));

        Assert.Equal(0, Capo.Easiest(Placed([new(7, ChordKind.Major), new(0, ChordKind.Major), new(2, ChordKind.Major)])));
        Assert.Equal(0, Capo.Easiest([]));
    }

    private static List<PlacedChord> Placed(Chord[] chords) => [.. chords.Select((chord, at) => new PlacedChord(at * 4, 4, chord, true, []))];
}
