using Folio.Domain.Cost;
using Folio.Domain.Model;
using Xunit;

namespace Folio.Tests.Cost;

// What a draft cost, summed from the calls that read it and the pictures painted for it, so the weekly log
// loop can say whether a draft came in under the two dollars the owner aims for (Phase 2, release 1).
public class DraftSpendTests
{
    [Fact]
    public void ACallIsPricedFromItsModelsRates()
    {
        // A million fresh input tokens and a million output on the standard model: $2 + $10.
        var spend = DraftSpend.None.Add(new CallCost("claude-sonnet-5-5", Batched: false, 1_000_000, 0, 0, 1_000_000));

        Assert.Equal(12m, spend.ClaudeDollars);
        Assert.Equal(1, spend.Calls);
    }

    [Fact]
    public void CacheWritesCostAQuarterMoreAndReadsAreCheap()
    {
        var spend = DraftSpend.None.Add(new CallCost("claude-sonnet-5-5", false, 0, 1_000_000, 1_000_000, 0));

        Assert.Equal(2.5m + 0.1m, spend.ClaudeDollars);
    }

    [Fact]
    public void ABatchedCallCostsHalf()
    {
        var spend = DraftSpend.None.Add(new CallCost("claude-opus-5-5", Batched: true, 1_000_000, 0, 0, 1_000_000));

        Assert.Equal(12m, spend.ClaudeDollars);
        Assert.Equal(1, spend.BatchedCalls);
    }

    [Fact]
    public void AModelWithNoKnownRateIsCountedNotGuessed()
    {
        var spend = DraftSpend.None.Add(new CallCost("claude-something-new", false, 1_000, 0, 0, 1_000));

        Assert.Equal(0m, spend.ClaudeDollars);
        Assert.Equal(1, spend.UnpricedCalls);
    }

    [Fact]
    public void PicturesAreCountedAndPricedBatchedAtHalf()
    {
        var spend = DraftSpend.None.AddPicture(batched: false).AddPicture(batched: true);

        Assert.Equal(2, spend.Pictures);
        Assert.Equal(1, spend.BatchedPictures);
        Assert.Equal(ModelPrices.Picture * 1.5m, spend.PictureDollars);
    }

    [Fact]
    public void TwoTalliesAddUp()
    {
        var one = DraftSpend.None.Add(new CallCost("claude-haiku-5-5", false, 1_000_000, 0, 0, 0)).AddPicture(false);
        var two = DraftSpend.None.Add(new CallCost("claude-haiku-5-5", true, 0, 0, 0, 1_000_000));

        var both = one.Plus(two);

        Assert.Equal(2, both.Calls);
        Assert.Equal(1, both.BatchedCalls);
        Assert.Equal(1, both.Pictures);
        Assert.Equal(0.1m + 0.25m, both.ClaudeDollars);
    }

    [Fact]
    public void ItSurvivesTheDatabaseAndAnUnreadableCopyIsNone()
    {
        var spend = DraftSpend.None.Add(new CallCost("claude-sonnet-5-5", true, 10, 20, 30, 40)).AddPicture(true);

        Assert.Equal(spend, DraftSpendCodec.Read(DraftSpendCodec.Write(spend)));
        Assert.Equal(DraftSpend.None, DraftSpendCodec.Read(null));
        Assert.Equal(DraftSpend.None, DraftSpendCodec.Read("not json"));
    }

    [Fact]
    public void TheLineSaysTheTotalTheAimAndCountsOnly()
    {
        var spend = DraftSpend.None
            .Add(new CallCost("claude-sonnet-5-5", false, 100_000, 0, 0, 10_000))
            .Add(new CallCost("claude-sonnet-5-5", true, 100_000, 0, 0, 10_000))
            .AddPicture(false);

        var line = spend.Line(draftNumber: 2, ProjectStage.Completed);

        Assert.StartsWith("SPEND draft 2 Completed: $0.49", line);
        Assert.Contains("2 calls, 1 batched", line);
        Assert.Contains("1 picture", line);
        Assert.Contains("under the $2 aim", line);
    }

    [Fact]
    public void ADraftOverTheAimSaysSo()
    {
        var spend = DraftSpend.None.Add(new CallCost("claude-opus-5-5", false, 1_000_000, 0, 0, 0));

        Assert.Contains("over the $2 aim", spend.Line(1, ProjectStage.Completed));
    }

    [Fact]
    public void AJacketIsPricedAtTheJacketModelsRate()
    {
        var spend = DraftSpend.None.AddPicture(batched: false, ModelPrices.JacketPicture);

        Assert.Equal(1, spend.Pictures);
        Assert.Equal(ModelPrices.JacketPicture, spend.PictureDollars);
        Assert.True(ModelPrices.JacketPicture > ModelPrices.Picture);
    }
}
