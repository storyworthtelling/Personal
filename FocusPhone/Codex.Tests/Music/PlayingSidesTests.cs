using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>The clipping on Playing turns from its cover to the words to the chords, passing over what a song hasn't got.</summary>
public class PlayingSidesTests
{
    [Theory]
    [InlineData(PlayingSide.Cover, true, true, PlayingSide.Words)]
    [InlineData(PlayingSide.Words, true, true, PlayingSide.Chords)]
    [InlineData(PlayingSide.Chords, true, true, PlayingSide.Cover)]
    [InlineData(PlayingSide.Cover, false, true, PlayingSide.Chords)]
    [InlineData(PlayingSide.Words, true, false, PlayingSide.Cover)]
    [InlineData(PlayingSide.Cover, false, false, PlayingSide.Cover)]
    public void ATapTurnsItOver(PlayingSide from, bool words, bool chords, PlayingSide to) =>
        Assert.Equal(to, PlayingSides.Next(from, words, chords));

    /// <summary>The side last turned to is remembered; a song without it shows the nearest it has.</summary>
    [Theory]
    [InlineData(PlayingSide.Chords, true, true, PlayingSide.Chords)]
    [InlineData(PlayingSide.Chords, true, false, PlayingSide.Words)]
    [InlineData(PlayingSide.Chords, false, false, PlayingSide.Cover)]
    [InlineData(PlayingSide.Words, false, true, PlayingSide.Cover)]
    [InlineData(PlayingSide.Words, true, true, PlayingSide.Words)]
    [InlineData(PlayingSide.Cover, true, true, PlayingSide.Cover)]
    public void ASongOpensOnTheSideRemembered(PlayingSide wanted, bool words, bool chords, PlayingSide shown) =>
        Assert.Equal(shown, PlayingSides.Shown(wanted, words, chords));

    [Theory]
    [InlineData("Chords", false, PlayingSide.Chords)]
    [InlineData(null, true, PlayingSide.Words)] // kept by a Score that only had the two sides
    [InlineData(null, false, PlayingSide.Cover)]
    [InlineData("Cover", true, PlayingSide.Cover)]
    [InlineData("nonsense", false, PlayingSide.Cover)]
    public void TheKeptSideIsRead(string? kept, bool oldWords, PlayingSide side) => Assert.Equal(side, PlayingSides.Read(kept, oldWords));

    [Fact]
    public void TheCoverSaysWhatATapDoes()
    {
        Assert.Equal("The cover. Tap for the words.", PlayingSides.Said(PlayingSide.Cover, words: true, chords: true));
        Assert.Equal("The cover. Tap for the chords.", PlayingSides.Said(PlayingSide.Cover, words: false, chords: true));
        Assert.Equal("The cover.", PlayingSides.Said(PlayingSide.Cover, words: false, chords: false));
    }
}
