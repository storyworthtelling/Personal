using Index.Domain.Handoff;
using Index.Domain.Model;
using Xunit;

namespace Index.Tests.Handoff;

public class ForewordStatementLinesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 20, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ALineSaysWhichAccountAndFromWhatToWhat()
    {
        var line = StatementLines.Line(new BalanceReceipt("Car loan", 12_345.67m, 11_000m));

        Assert.Equal("Balance updated: Car loan, was $12,345.67, now $11,000.00", line);
    }

    [Fact]
    public void AnAccountWithNoEarlierBalanceSaysNowOnly()
    {
        Assert.Equal("Balance set: Car loan, now $11,000.00", StatementLines.Line(new BalanceReceipt("Car loan", null, 11_000m)));
    }

    [Fact]
    public void TheBookKeepsTheRecentOnesNewestLastAndDropsTheOld()
    {
        var book = StatementReceipts.Empty
            .Add("old", "Balance updated: A, was $1.00, now $2.00", Now - StatementReceipts.Window - TimeSpan.FromHours(1))
            .Add("new", "Balance updated: B, was $1.00, now $3.00", Now - TimeSpan.FromHours(1));

        Assert.Equal(["new"], book.Recent(Now).Select(entry => entry.Id));
    }

    [Fact]
    public void TheBookIsCappedAndRoundTripsAndToleratesDamage()
    {
        var book = Enumerable.Range(0, 60).Aggregate(StatementReceipts.Empty, (current, index) => current.Add("r" + index, "line", Now));

        Assert.Equal(StatementReceipts.Most, book.Recent(Now).Count);
        Assert.Equal("r59", book.Recent(Now)[^1].Id);
        Assert.Equal(book.Recent(Now).Count, StatementReceiptsCodec.Decode(StatementReceiptsCodec.Encode(book)).Recent(Now).Count);
        Assert.Empty(StatementReceiptsCodec.Decode("{nope").Recent(Now));
    }

    [Fact]
    public void TheContractNamesForewordsFrozenReceiver()
    {
        Assert.Equal("com.storyworthtelling.dailyloader", ForewordListContract.Package);
        Assert.EndsWith(".PostAddedReceiver", ForewordListContract.Receiver);
        Assert.Equal("index", ForewordListContract.SourceValue);
    }
}
