using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

public class TempoWordsTests
{
    [Fact]
    public void AnEmptyLibrarySaysNothing() => Assert.Null(TempoWords.Measured(0, 0));

    [Fact]
    public void TheCountSaysHowMuchIsMeasured() =>
        Assert.Equal("1,204 of 1,530 songs have a tempo.", TempoWords.Measured(1_204, 1_530));

    [Theory]
    [InlineData(0, 0, "No new tempos found.")]
    [InlineData(1, 0, "Found tempos for 1 song.")]
    [InlineData(12, 1_040, "Found tempos for 12 songs. Score listens to the other 1,040 on Wi-Fi.")]
    public void ALookSaysWhatItCameTo(int found, int waiting, string expected) =>
        Assert.Equal(expected, TempoWords.Finished(found, waiting));
}
