using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

public class HandsFreeTests
{
    private readonly HandsFree watch = new();
    private int ms;

    private HandsFreeStep Look(GreyPhoto frame, bool found = true)
    {
        ms += 200;
        return watch.Look(frame, found, TimeSpan.FromMilliseconds(ms));
    }

    private static GreyPhoto Frame(int shade, int hand = 0) =>
        new([.. Enumerable.Range(0, 80 * 60).Select(at => (byte)(at % 80 < hand ? 60 : shade + at % 3))], 80, 60);

    private List<HandsFreeStep> Hold(GreyPhoto frame, int looks, bool found = true) =>
        [.. Enumerable.Range(0, looks).Select(_ => Look(frame, found))];

    [Fact]
    public void AStillBookIsTakenOnceAndNotAgainUntilThePageTurns()
    {
        Assert.Equal(1, Hold(Frame(200), 12).Count(step => step == HandsFreeStep.Take));

        Assert.Equal(HandsFreeStep.Moving, Look(Frame(200, hand: 40)));
        Assert.Equal(1, Hold(Frame(200), 12).Count(step => step == HandsFreeStep.Take));
    }

    [Fact]
    public void ItWaitsForTheHandToGo()
    {
        for (var hand = 10; hand < 60; hand += 10)
        {
            Assert.Equal(HandsFreeStep.Moving, Look(Frame(200, hand)));
        }
        Assert.Equal(HandsFreeStep.Moving, Look(Frame(200)));
        Assert.Equal(HandsFreeStep.Settling, Look(Frame(200)));
    }

    [Fact]
    public void ALampOrAPassingCloudIsNotAPageTurning()
    {
        Hold(Frame(200), 12);
        Assert.DoesNotContain(HandsFreeStep.Take, Hold(Frame(225), 12));
    }

    [Fact]
    public void WithNoBookThereIsNothingToTake() => Assert.DoesNotContain(HandsFreeStep.Take, Hold(Frame(200), 12, found: false));

    [Fact]
    public void OneThatDidNotComeOutIsTakenAgain()
    {
        Hold(Frame(200), 12);
        watch.Again();
        Assert.Contains(HandsFreeStep.Take, Hold(Frame(200), 6));
    }
}
