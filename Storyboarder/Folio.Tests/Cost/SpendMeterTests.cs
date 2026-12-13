using Folio.Domain.Cost;
using Folio.Infrastructure.External;
using Xunit;

namespace Folio.Tests.Cost;

// The Claude client is shared by every book, so it cannot know which draft a call is for. The pipeline opens
// a scope for the draft it is working on, and every call made inside it is that draft's.
public class SpendMeterTests
{
    private static readonly CallCost OneCall = new("claude-sonnet-5-5", false, 1_000, 0, 0, 100);

    [Fact]
    public async Task ACallInsideADraftsScopeIsThatDrafts()
    {
        var meter = new SpendMeter();
        var draft = Guid.NewGuid();

        using (meter.For(draft))
        {
            await Task.Yield();
            meter.Record(OneCall);
        }

        Assert.Equal(1, meter.Take(draft).Calls);
    }

    [Fact]
    public void TakingEmptiesTheTally()
    {
        var meter = new SpendMeter();
        var draft = Guid.NewGuid();
        using (meter.For(draft))
            meter.Record(OneCall);

        meter.Take(draft);

        Assert.Equal(DraftSpend.None, meter.Take(draft));
    }

    [Fact]
    public void ACallOutsideAnyScopeIsNobodys()
    {
        var meter = new SpendMeter();
        var draft = Guid.NewGuid();

        meter.Record(OneCall);

        Assert.Equal(DraftSpend.None, meter.Take(draft));
    }

    [Fact]
    public void TwoDraftsKeepTheirOwnTallies()
    {
        var meter = new SpendMeter();
        var one = Guid.NewGuid();
        var two = Guid.NewGuid();

        using (meter.For(one))
            meter.Record(OneCall);
        using (meter.For(two))
        {
            meter.Record(OneCall);
            meter.Record(OneCall);
        }

        Assert.Equal(1, meter.Take(one).Calls);
        Assert.Equal(2, meter.Take(two).Calls);
    }
}
