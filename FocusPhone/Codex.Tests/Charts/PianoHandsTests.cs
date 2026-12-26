using Codex.Domain.Charts;
using Xunit;

namespace Codex.Tests.Charts;

public class PianoHandsTests
{
    [Fact]
    public void EveryChordSitsOnTheKeyboardUnderOneHand()
    {
        foreach (var kind in Enum.GetValues<ChordKind>())
        {
            foreach (var bass in Enumerable.Range(0, 12).Select(note => (int?)note).Prepend(null))
            {
                var chords = Enumerable.Range(0, 12).Select(root => new Chord(root, kind, bass)).ToList();
                var positions = PianoHands.Positions(chords);
                foreach (var (chord, keys) in chords.Zip(positions))
                {
                    Assert.All(keys, key => Assert.InRange(key, PianoHands.LowestKey, PianoHands.HighestKey));
                    Assert.True(keys[^1] - keys[0] < 12);
                    Assert.Equal(chord.Steps.Select(step => (chord.Root + step) % 12).Append(chord.Lowest).Order().Distinct(), keys.Select(key => key % 12).Order());
                    if (bass is not null)
                    {
                        Assert.Equal(bass, keys[0] % 12);
                    }
                }
            }
        }
    }

    [Fact]
    public void TheHandMovesAsLittleAsItCan()
    {
        // C, then F and G taken where the hand already is.
        var positions = PianoHands.Positions([new(0, ChordKind.Major), new(5, ChordKind.Major), new(7, ChordKind.Major)]);
        Assert.Equal([60, 64, 67], positions[0]);
        Assert.Equal([60, 65, 69], positions[1]);
        Assert.Equal([59, 62, 67], positions[2]);
    }

    [Fact]
    public void TheKeyboardHasItsBlackKeysInTwosAndThrees()
    {
        var keys = PianoHands.Keyboard;
        Assert.Equal(14, keys.Count(key => !key.Black));
        Assert.Equal([49, 51, 54, 56, 58, 61, 63, 66, 68, 70], keys.Where(key => key.Black).Select(key => key.Pitch));
        Assert.All(keys, key => Assert.True(key.Left >= 0 && key.Left + key.Width <= 1.0001));
        Assert.True(keys.Skip(14).All(key => key.Black)); // drawn over the white ones
    }
}
