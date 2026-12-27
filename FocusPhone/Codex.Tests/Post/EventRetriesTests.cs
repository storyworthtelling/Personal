using Codex.Domain.Post;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// An event the calendar didn't take was never tried again: the message was marked judged all the same, so the next sync
/// passed over it (log loop, week of 2026-12-27). It stays unjudged for a few syncs, and no more, since each asks Claude again.
/// </summary>
public class EventRetriesTests
{
    [Fact]
    public void AMessageIsReadAgainAFewTimesAndThenLetGo()
    {
        var retries = EventRetries.Empty;
        var answers = new List<bool>();
        for (var sync = 0; sync < EventRetries.Most + 1; sync++)
        {
            (retries, var again) = retries.Failed("m1");
            answers.Add(again);
        }

        Assert.Equal([.. Enumerable.Repeat(true, EventRetries.Most), false], answers);
        Assert.Equal(EventRetries.Empty.Stored, retries.Stored); // let go, so nothing is kept for good
    }

    [Fact]
    public void EachMessageHasItsOwnCountAndOneThatLandsIsForgotten()
    {
        var (retries, _) = EventRetries.Empty.Failed("m1");
        (retries, _) = retries.Failed("m2");

        retries = retries.Landed("m1");

        Assert.Equal("m2=1", retries.Stored);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nonsense\n=\nm=x")]
    public void AnUnreadableStoreIsAnEmptyOne(string? stored) => Assert.Equal(string.Empty, EventRetries.Parse(stored).Stored);

    [Fact]
    public void ItRoundTrips()
    {
        var (retries, _) = EventRetries.Empty.Failed("<a=b@example.com>");

        Assert.Equal(retries.Stored, EventRetries.Parse(retries.Stored).Stored);
        Assert.Equal(string.Empty, EventRetries.Parse(retries.Stored).Landed("<a=b@example.com>").Stored);
    }
}
