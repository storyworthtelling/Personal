using Watch.Domain.Beat;

namespace Watch.Tests.Beat;

/// <summary>
/// The wrist's own lines (P14 D3): what happened on the watch, by a word and a count, never a reading, a name or an id.
/// </summary>
public class BeatWristLinesTests
{
    [Fact]
    public void AWristLineIsAWordAndACount()
    {
        Assert.Equal("BEAT wrist: HeldOnWatch 2", BeatLogLines.Wrist(BeatWristEvent.HeldOnWatch, 2));
        Assert.Equal("BEAT wrist: QuietNoAccess", BeatLogLines.Wrist(BeatWristEvent.QuietNoAccess));
    }

    [Fact]
    public void EveryEventIsAWord()
    {
        foreach (var wristEvent in Enum.GetValues<BeatWristEvent>())
        {
            Assert.Matches(@"^BEAT wrist: [A-Za-z]+$", BeatLogLines.Wrist(wristEvent));
        }
    }
}
