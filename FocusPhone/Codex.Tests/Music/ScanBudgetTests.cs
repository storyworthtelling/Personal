using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>
/// The library scan promised to stop itself at eight minutes, but its clock started after the whole Drive listing and was
/// looked at only between batches. Android stopped it at about thirteen, and no scan finished all week (log loop, week of
/// 2026-12-27).
/// </summary>
public class ScanBudgetTests
{
    private TimeSpan clock;

    private ScanBudget Budget() => new(TimeSpan.FromMinutes(8), () => clock);

    [Fact]
    public void TheListingSpendsTheBudgetToo()
    {
        var budget = Budget();
        clock = TimeSpan.FromMinutes(8);

        Assert.True(budget.IsSpent(batchesDone: 1));
    }

    [Fact]
    public void ABatchHasOnlyWhatIsLeft()
    {
        var budget = Budget();
        clock = TimeSpan.FromMinutes(5);

        Assert.False(budget.IsSpent(batchesDone: 3));
        Assert.Equal(TimeSpan.FromMinutes(3), budget.ForNextBatch(batchesDone: 3));
    }

    // A listing that took it all would otherwise mean a library that is never read, run after run.
    [Fact]
    public void TheFirstBatchIsAlwaysTried()
    {
        var budget = Budget();
        clock = TimeSpan.FromMinutes(20);

        Assert.False(budget.IsSpent(batchesDone: 0));
        Assert.Equal(ScanBudget.LeastForOne, budget.ForNextBatch(batchesDone: 0));
    }

    [Fact]
    public void ALostNetworkIsTriedAgainAndAnythingElseIsNot()
    {
        Assert.True(ScanBudget.IsWorthRetrying(new HttpRequestException("x")));
        Assert.True(ScanBudget.IsWorthRetrying(new System.Net.WebException("x")));
        Assert.True(ScanBudget.IsWorthRetrying(new InvalidOperationException("x", new System.Net.Sockets.SocketException(11001))));
        Assert.True(ScanBudget.IsWorthRetrying(new HttpRequestException("x", null, System.Net.HttpStatusCode.ServiceUnavailable)));
        Assert.False(ScanBudget.IsWorthRetrying(new HttpRequestException("x", null, System.Net.HttpStatusCode.Forbidden)));
        Assert.False(ScanBudget.IsWorthRetrying(new InvalidOperationException("x")));
    }
}
