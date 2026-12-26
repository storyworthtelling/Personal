using Codex.Domain.Charts;
using Xunit;

namespace Codex.Tests.Charts;

public class ScoreScribeTests
{
    private static readonly MusicKey CMajor = new(0, false);
    private static readonly MusicKey AFlat = new(8, false);

    private static IReadOnlyList<WrittenChord> Bar(int bar, params (int Step, int Steps, int Pitch)[] notes) =>
        ScoreScribe.Voice([.. notes.Select(note => new StruckNotes(note.Step, note.Steps, [note.Pitch]))], CMajor, 4, bar + 1)[bar];

    private static (int Step, int Steps, bool Silent)[] Shape(IReadOnlyList<WrittenChord> chords) =>
        [.. chords.Select(chord => (chord.Step, chord.Steps, chord.IsRest))];

    [Fact]
    public void ABarIsAlwaysFull()
    {
        Assert.Equal([(0, 2, true), (2, 2, false), (4, 4, false), (8, 8, false)], Shape(Bar(0, (2, 2, 63), (4, 4, 68), (8, 8, 70))));
        Assert.Equal([(0, 16, true)], Shape(Bar(0)));
    }

    [Fact]
    public void ANoteHeldOverABarLineIsTied()
    {
        var first = Bar(0, (12, 8, 60));
        Assert.Equal([(0, 8, true), (8, 4, true), (12, 4, false)], Shape(first));
        Assert.True(first[^1].Held);
        var second = Bar(1, (12, 8, 60));
        Assert.Equal((0, 4, false), Shape(second)[0]);
        Assert.False(second[0].Held);
        Assert.True(second[0].Continues);
    }

    [Theory]
    [InlineData(0, 6, new[] { 6 })] // a dotted quarter on the beat
    [InlineData(0, 5, new[] { 4, 1 })]
    [InlineData(2, 4, new[] { 4 })] // an offbeat quarter inside half a bar
    [InlineData(6, 4, new[] { 2, 2 })] // but the middle of the bar is always shown
    [InlineData(0, 16, new[] { 16 })]
    [InlineData(3, 5, new[] { 1, 4 })]
    [InlineData(1, 3, new[] { 3 })]
    [InlineData(0, 7, new[] { 4, 3 })]
    public void ALengthIsWrittenInValuesThatShowTheBeat(int step, int steps, int[] values) =>
        Assert.Equal(values, Bar(0, (step, steps, 60)).Where(chord => !chord.IsRest).Select(chord => chord.Steps));

    [Fact]
    public void NotesAreSpelledAsTheKeyWritesThem()
    {
        Assert.Equal(new StaffPitch(28, 0), StaffPitch.Of(60, CMajor)); // middle C
        Assert.Equal(new StaffPitch(33, -1), StaffPitch.Of(68, AFlat)); // A flat
        Assert.Equal(new StaffPitch(32, 1), StaffPitch.Of(68, new MusicKey(9, false))); // G sharp in A
        Assert.Equal(new StaffPitch(34, -1), StaffPitch.Of(70, AFlat));
    }

    [Fact]
    public void AnAccidentalIsWrittenOnceInABarAndTheSignatureSaysTheRest()
    {
        var written = ScoreScribe.Marked(
            [ScoreScribe.Voice([new(0, 4, [68]), new(4, 4, [69]), new(8, 4, [69]), new(12, 4, [68])], AFlat, 4, 1)[0]], AFlat);
        Assert.Equal([null, MusicSign.Natural, null, MusicSign.Flat], written[0].Select(chord => chord.Heads[0].Accidental));
    }

    [Fact]
    public void ATiedNoteDoesNotRepeatItsAccidental()
    {
        var bars = ScoreScribe.Voice([new(12, 8, [61]), new(20, 4, [61])], CMajor, 4, 2);
        var second = ScoreScribe.Marked([bars[1]], CMajor)[0];
        Assert.Null(second[0].Heads[0].Accidental);
        Assert.NotNull(second[1].Heads[0].Accidental);
    }

    [Fact]
    public void AWaltzHasThreeBeats()
    {
        var bar = ScoreScribe.Voice([new(0, 12, [60])], CMajor, 3, 1)[0];
        Assert.Equal([(0, 12, false)], Shape(bar));
    }

    [Fact]
    public void ANoteLetGoAHairEarlyReachesTheNext()
    {
        var tidy = ScoreScribe.Tidied([new(0, 3, 60), new(4, 1, 62), new(8, 2, 64), new(12, 4, 65)]);
        Assert.Equal([4, 2, 2, 4], tidy.Select(note => note.Steps));
    }
}
