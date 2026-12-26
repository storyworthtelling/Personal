using Codex.Domain.Charts;
using Xunit;

namespace Codex.Tests.Charts;

public class PianoArrangerTests
{
    private static readonly BeatGrid Grid = new([.. Enumerable.Range(0, 17).Select(beat => beat * 0.5)], 4);

    // A note by its sixteenth and length in sixteenths; an eighth of a second each.
    private static HeardNote At(int step, int steps, int pitch, double loudness = 0.6) =>
        new(step * 0.125, (step + steps) * 0.125, pitch, loudness);

    [Fact]
    public void TheTuneIsOnTopAndTheBassIsUnderIt()
    {
        HeardNote[] notes = [At(0, 4, 36), At(0, 4, 62), At(0, 4, 64), At(0, 4, 76)];
        var hands = PianoArranger.Arrange(notes, [new(0, 4, 76)], [new(0, 4, 36)], Grid);

        Assert.Equal([64, 76], hands.Tune[0].Pitches.Order().Where(pitch => pitch >= 64));
        Assert.Contains(36, hands.Left[0].Pitches);
        Assert.Equal([36, 62, 64, 76], hands.Tune[0].Pitches.Concat(hands.Left[0].Pitches).Order());
    }

    [Fact]
    public void NoHandReachesPastANinth()
    {
        var notes = Enumerable.Range(0, 20).Select(which => At(0, 4, 30 + (which * 3))).ToList();
        var hands = PianoArranger.Arrange(notes, [new(0, 4, 87)], [new(0, 4, 30)], Grid);
        foreach (var struck in new[] { hands.Tune, hands.Under, hands.Left }.SelectMany(voice => voice))
        {
            Assert.True(struck.Pitches.Max() - struck.Pitches.Min() <= PianoArranger.Reach);
            Assert.InRange(struck.Pitches.Count, 1, PianoArranger.MostInAHand);
        }
    }

    [Fact]
    public void NotesMovingUnderAHeldTuneAreKept()
    {
        HeardNote[] notes = [At(0, 8, 76), At(0, 2, 43), At(2, 2, 50), At(4, 2, 67), At(6, 2, 69)];
        var hands = PianoArranger.Arrange(notes, [new(0, 8, 76)], [new(0, 2, 43)], Grid);

        Assert.Equal(8, hands.Tune[0].Steps); // still held
        Assert.Equal([67, 69], hands.Under.SelectMany(struck => struck.Pitches));
        Assert.Equal([43, 50], hands.Left.SelectMany(struck => struck.Pitches));
    }

    [Fact]
    public void NothingIsWrittenOverTheTuneOrWhereItWasFaint()
    {
        HeardNote[] notes = [At(0, 8, 72), At(0, 8, 90), At(4, 2, 65, 0.1), At(0, 4, 40), At(8, 4, 41)];
        var hands = PianoArranger.Arrange(notes, [new(0, 8, 72)], [new(0, 4, 40), new(8, 4, 41)], Grid);
        var all = new[] { hands.Tune, hands.Under, hands.Left }.SelectMany(voice => voice).SelectMany(struck => struck.Pitches).ToList();
        Assert.DoesNotContain(90, all);
        Assert.DoesNotContain(65, all);
    }

    [Fact]
    public void WhereTheTuneRestsTheRightHandPlaysWhatWasHeard()
    {
        HeardNote[] notes = [At(0, 4, 40), At(0, 4, 67), At(0, 4, 71), At(8, 4, 79)];
        var hands = PianoArranger.Arrange(notes, [new(8, 4, 79)], [new(0, 4, 40)], Grid);
        Assert.Equal([67, 71], hands.Tune[0].Pitches.Order());
        Assert.Equal(8, hands.Tune[1].Step);
    }

    [Fact]
    public void AVoiceNeverSoundsOverItself()
    {
        var notes = Enumerable.Range(0, 30).Select(which => At(which * 2, 5, 40 + (which * 7 % 40))).ToList();
        var hands = PianoArranger.Arrange(notes, [], [], Grid);
        foreach (var voice in new[] { hands.Tune, hands.Under, hands.Left })
        {
            Assert.All(voice.Zip(voice.Skip(1)), pair => Assert.True(pair.First.End <= pair.Second.Step));
        }
    }
}
