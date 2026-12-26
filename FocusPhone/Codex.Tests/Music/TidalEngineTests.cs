using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>TIDAL's own words read into the ones every streaming service shares; kept with the path Score no longer uses.</summary>
public class TidalEngineTests
{
    [Theory]
    [InlineData("IDLE", StreamEngineState.Loading)]
    [InlineData("STALLED", StreamEngineState.Loading)]
    [InlineData("PLAYING", StreamEngineState.Playing)]
    [InlineData("NOT_PLAYING", StreamEngineState.Paused)]
    [InlineData(null, StreamEngineState.Loading)]
    public void TheEngineIsLoadingWhileIdleOrStalled(string? state, StreamEngineState expected) =>
        Assert.Equal(expected, TidalEngine.Read(state));

    [Theory]
    [InlineData("NotAllowed", StreamFailure.NotAllowed)]
    [InlineData("ContentNotAvailableForSubscription", StreamFailure.NotInPlan)]
    [InlineData("ContentNotAvailableInLocation", StreamFailure.NotInRegion)]
    [InlineData("MonthlyStreamQuotaExceeded", StreamFailure.QuotaUsed)]
    [InlineData("Network", StreamFailure.Network)]
    [InlineData("Retryable", StreamFailure.Retryable)]
    [InlineData("Unexpected", StreamFailure.Unexpected)]
    [InlineData("SomethingNew", StreamFailure.Unexpected)]
    [InlineData(null, StreamFailure.Unexpected)]
    public void EachTidalErrorHasItsFailure(string? eventName, StreamFailure failure) =>
        Assert.Equal(failure, TidalEngine.Failure(eventName));

    [Theory]
    [InlineData("SUBSCRIPTION", StreamPreview.Plan)]
    [InlineData("PURCHASE", StreamPreview.Purchase)]
    [InlineData("HIGHER_ACCESS_TIER", StreamPreview.AccessTier)]
    [InlineData(null, StreamPreview.Unsaid)]
    [InlineData("SOMETHING_NEW", StreamPreview.Unsaid)]
    public void APreviewIsReadWithItsReason(string? reason, StreamPreview expected) =>
        Assert.Equal(expected, TidalEngine.Preview("PREVIEW", reason));

    [Theory]
    [InlineData("FULL")]
    [InlineData(null)]
    public void AWholeSongIsNoPreview(string? presentation) =>
        Assert.Null(TidalEngine.Preview(presentation, "SUBSCRIPTION"));
}
