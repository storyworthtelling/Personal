using Codex.Domain.Plate;
using Xunit;

namespace Codex.Tests.Plate;

/// <summary>
/// What a filed scan is still owed: the reMarkable, Drive, or both (Phase 2, release 1). A send that didn't land used
/// to be one status line, gone at the next screen, with the scan never tried again; now each place is owed until it
/// lands, tried again with a growing wait, and let go only when trying again can't help or a week has passed.
/// </summary>
public class ScanErrandsTests
{
    private static readonly DateTime Now = new(2026, 12, 13, 9, 0, 0);

    private static ScanErrands OneScan() =>
        ScanErrands.Empty.Owe("s1", "content://media/1", "Scan — 2026-12-13.pdf", [ScanLeg.Remarkable, ScanLeg.Drive], Now);

    [Fact]
    public void AnOwedScanIsDueAtOnceForEveryPlaceInTheOrderGiven()
    {
        var due = OneScan().Due(Now);

        Assert.Equal([ScanLeg.Remarkable, ScanLeg.Drive], due.Select(d => d.Leg));
        Assert.All(due, d => Assert.Equal("content://media/1", d.Document));
    }

    [Fact]
    public void APlaceThatLandedIsOwedNoLonger()
    {
        var errands = OneScan().Settle("s1", ScanLeg.Remarkable, Now, problem: null);

        Assert.Equal([ScanLeg.Drive], errands.Due(Now).Select(d => d.Leg));
    }

    [Fact]
    public void AFailureWaitsLongerEachTime()
    {
        var errands = OneScan().Settle("s1", ScanLeg.Remarkable, Now, ScanSendProblem.NoNetwork);
        Assert.DoesNotContain(errands.Due(Now), d => d.Leg == ScanLeg.Remarkable);
        Assert.Contains(errands.Due(Now + ScanErrands.Backoff(1)), d => d.Leg == ScanLeg.Remarkable);

        Assert.True(ScanErrands.Backoff(2) > ScanErrands.Backoff(1));
        Assert.True(ScanErrands.Backoff(3) > ScanErrands.Backoff(2));
        Assert.Equal(ScanErrands.Backoff(20), ScanErrands.Backoff(30));
    }

    [Fact]
    public void AFailureKeepsWhatWentWrongForTheNotice()
    {
        var owed = OneScan().Settle("s1", ScanLeg.Remarkable, Now, ScanSendProblem.NotPaired).Waiting.Single(w => w.Leg == ScanLeg.Remarkable);

        Assert.Equal(1, owed.Failures);
        Assert.Equal(ScanSendProblem.NotPaired, owed.Problem);
        Assert.False(owed.LetGo);
    }

    [Theory]
    [InlineData(ScanSendProblem.TooLarge)]
    [InlineData(ScanSendProblem.TabletRefused)]
    [InlineData(ScanSendProblem.Gone)]
    public void AProblemTryingAgainCanNotMendIsLetGoAtOnce(ScanSendProblem problem)
    {
        var errands = OneScan().Settle("s1", ScanLeg.Remarkable, Now, problem, "its own reason");

        Assert.DoesNotContain(errands.Due(Now.AddDays(1)), d => d.Leg == ScanLeg.Remarkable);
        var letGo = Assert.Single(errands.LetGoes);
        Assert.Equal("its own reason", letGo.Reason);
    }

    [Fact]
    public void AWeekOfFailuresIsLetGo()
    {
        var errands = OneScan().Settle("s1", ScanLeg.Drive, Now.Add(ScanErrands.GiveUpAfter), ScanSendProblem.Failed);

        Assert.Single(errands.LetGoes);
        Assert.DoesNotContain(errands.Due(Now.AddDays(30)), d => d.Leg == ScanLeg.Drive);
    }

    [Fact]
    public void TryNowMakesEverythingWaitingDueAndForgetDropsWhatWasLetGo()
    {
        var errands = OneScan()
            .Settle("s1", ScanLeg.Remarkable, Now, ScanSendProblem.NoNetwork)
            .Settle("s1", ScanLeg.Drive, Now, ScanSendProblem.Gone)
            .TryNow(Now);

        Assert.Equal([ScanLeg.Remarkable], errands.Due(Now).Select(d => d.Leg));
        Assert.Empty(errands.Forget().LetGoes);
        Assert.Single(errands.Forget().Waiting);
    }

    [Fact]
    public void ABookMadeAgainTakesThePlaceOfItsOlderCopy()
    {
        var errands = OneScan().OweBook("b1", "file:///one.pdf", "The Harbor Winter", Now).OweBook("b1", "file:///two.pdf", "The Harbor Winter", Now.AddHours(1));

        var book = Assert.Single(errands.Owed, owed => owed.IsBook);
        Assert.Equal(("file:///two.pdf", ScanLeg.Remarkable), (book.Document, book.Leg));
        Assert.True(errands.OwesBook("b1"));
        Assert.False(errands.Settle(book.Id, ScanLeg.Remarkable, Now, problem: null).OwesBook("b1"));
        Assert.Equal(2, errands.WithoutBook("b1").Owed.Count);
        Assert.True(ScanErrandsCodec.Read(ScanErrandsCodec.Write(errands))!.OwesBook("b1"));
    }

    [Fact]
    public void SettlingSomethingNoLongerOwedChangesNothing()
    {
        var errands = OneScan();

        Assert.Equal(errands.Owed, errands.Settle("elsewhere", ScanLeg.Drive, Now, problem: null).Owed);
    }

    [Fact]
    public void TheBookRoundTripsAndSomethingDamagedIsNoBook()
    {
        var errands = OneScan().Settle("s1", ScanLeg.Drive, Now, ScanSendProblem.NoNetwork);

        Assert.Equal(errands.Owed, ScanErrandsCodec.Read(ScanErrandsCodec.Write(errands))!.Owed);
        Assert.Null(ScanErrandsCodec.Read("{ not json"));
        Assert.Empty(ScanErrandsCodec.Read(null)!.Owed);
    }
}
