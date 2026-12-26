using Folio.Domain.Outlines;

namespace Folio.Tests.Outlines;

public class OutlineProgressTests
{
    [Fact]
    public void TheDeskNamesThePartBeingReadAndHowManyThereAre() =>
        Assert.Equal("Reading for pace, 3 of 5", OutlineProgress.Step([OutlinePart.Structure, OutlinePart.Arcs]));

    [Fact]
    public void ItNamesWhatIsReadAndWhatIsToGo()
    {
        Assert.Equal("Structure and arcs read; pace, market and continuity to go.",
            OutlineProgress.Detail([OutlinePart.Structure, OutlinePart.Arcs]));
        Assert.Equal("Structure, arcs, pace and market read; continuity to go.",
            OutlineProgress.Detail([OutlinePart.Structure, OutlinePart.Arcs, OutlinePart.Pace, OutlinePart.Market]));
    }

    [Fact]
    public void ANewOneHasNothingReadYetAndAReadOneIsBeingPrinted()
    {
        Assert.Equal("Nothing read yet.", OutlineProgress.Detail([]));
        Assert.Equal("Printing the reading", OutlineProgress.Step(OutlineParts.All));
        Assert.Equal("All five parts read.", OutlineProgress.Detail(OutlineParts.All));
    }

    [Theory]
    [InlineData(100, "1 page")]
    [InlineData(4900, "11 pages")]
    public void ItsLengthIsSaidInPages(int words, string pages) => Assert.Equal(pages, OutlineProgress.Pages(words));
}
