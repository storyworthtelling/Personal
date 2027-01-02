using Codex.Domain.Plate;
using Xunit;

namespace Codex.Tests.Plate;

/// <summary>
/// What Plate says when a scan hasn't reached the reMarkable or Drive (audit 11 §21; Phase 2, release 1). The scan is
/// always filed under Documents first, so the notice says so, says what went wrong in plain words, and either keeps
/// trying or says it stopped. It is a dog-ear on the Scan tab, never a passing status line.
/// </summary>
public class ScanSendWordsTests
{
    private static readonly DateTime Now = new(2026, 12, 13, 9, 0, 0);

    private static ScanErrands Owed(params ScanLeg[] legs) =>
        ScanErrands.Empty.Owe("s1", "content://media/1", "Scan.pdf", legs, Now);

    [Fact]
    public void NothingFailedYetIsNoNotice()
    {
        Assert.Null(ScanSendWords.Notice(Owed(ScanLeg.Remarkable, ScanLeg.Drive)));
    }

    [Fact]
    public void AFailedSendSaysWhereWhyAndThatPlateKeepsTrying()
    {
        var notice = ScanSendWords.Notice(Owed(ScanLeg.Remarkable).Settle("s1", ScanLeg.Remarkable, Now, ScanSendProblem.NoNetwork))!;

        Assert.Equal("A scan hasn’t reached the reMarkable yet", notice.Headline);
        Assert.Contains("saved in Documents", notice.Detail, StringComparison.Ordinal);
        Assert.Contains("there’s no network", notice.Detail, StringComparison.Ordinal);
        Assert.Equal(ScanNoticeAction.TryAgain, notice.Action);
        Assert.DoesNotContain("refused", notice.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnpairedTabletSaysWhereToPairIt()
    {
        var notice = ScanSendWords.Notice(Owed(ScanLeg.Remarkable).Settle("s1", ScanLeg.Remarkable, Now, ScanSendProblem.NotPaired))!;

        Assert.Contains("pair it in Settings", notice.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void ALetGoScanGivesItsOwnReasonAndNoRetry()
    {
        var notice = ScanSendWords.Notice(Owed(ScanLeg.Remarkable).Settle(
            "s1", ScanLeg.Remarkable, Now, ScanSendProblem.TooLarge, "the PDF is 173 MB, over the tablet’s 100 MB limit"))!;

        Assert.Equal("A scan didn’t reach the reMarkable", notice.Headline);
        Assert.Contains("the PDF is 173 MB, over the tablet’s 100 MB limit", notice.Detail, StringComparison.Ordinal);
        Assert.Equal(ScanNoticeAction.Dismiss, notice.Action);
    }

    [Fact]
    public void AScanNoLongerInDocumentsDoesNotSayItIsSavedThere()
    {
        var notice = ScanSendWords.Notice(Owed(ScanLeg.Drive).Settle("s1", ScanLeg.Drive, Now, ScanSendProblem.Gone))!;

        Assert.Equal("A scan didn’t reach Drive", notice.Headline);
        Assert.DoesNotContain("saved in Documents", notice.Detail, StringComparison.Ordinal);
        Assert.Contains("no longer in Documents", notice.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void SeveralScansAreCountedAndPlacesThatDifferAreNotNamed()
    {
        var errands = ScanErrands.Empty
            .Owe("a", "content://media/1", "A.pdf", [ScanLeg.Remarkable], Now)
            .Owe("b", "content://media/2", "B.pdf", [ScanLeg.Drive], Now)
            .Settle("a", ScanLeg.Remarkable, Now, ScanSendProblem.Failed)
            .Settle("b", ScanLeg.Drive, Now, ScanSendProblem.NotSignedIn);

        var notice = ScanSendWords.Notice(errands)!;

        Assert.Equal("2 scans haven’t arrived yet", notice.Headline);
    }

    [Fact]
    public void WhatWasLetGoIsSaidBeforeWhatIsStillTrying()
    {
        var errands = Owed(ScanLeg.Remarkable, ScanLeg.Drive)
            .Settle("s1", ScanLeg.Remarkable, Now, ScanSendProblem.NoNetwork)
            .Settle("s1", ScanLeg.Drive, Now, ScanSendProblem.Gone);

        Assert.Equal(ScanNoticeAction.Dismiss, ScanSendWords.Notice(errands)!.Action);
        Assert.Equal(ScanNoticeAction.TryAgain, ScanSendWords.Notice(errands.Forget())!.Action);
    }

    [Fact]
    public void TheLandedLineSaysWhereAndNamesNoException()
    {
        Assert.Equal("On the reMarkable", ScanSendWords.Landed(ScanLeg.Remarkable));
        Assert.Equal("In Drive", ScanSendWords.Landed(ScanLeg.Drive));
    }

    [Fact]
    public void ABookIsInTheLibraryNotUnderDocuments()
    {
        var now = new DateTime(2026, 12, 27, 9, 0, 0);
        var owed = ScanErrands.Empty.OweBook("b1", "file:///b1.pdf", "The Harbor Winter", now);

        var waiting = ScanSendWords.Notice(owed.Settle(ScanErrands.BookId("b1"), ScanLeg.Remarkable, now, ScanSendProblem.NotPaired))!;
        Assert.Equal("A book hasn’t reached the reMarkable yet", waiting.Headline);
        Assert.StartsWith("It’s in your Library, and Plate tries again", waiting.Detail);

        var gone = ScanSendWords.Notice(owed.Settle(ScanErrands.BookId("b1"), ScanLeg.Remarkable, now, ScanSendProblem.Gone))!;
        Assert.Equal("A book didn’t reach the reMarkable", gone.Headline);
        Assert.Equal("Plate stopped trying: its tablet copy is no longer on this phone.", gone.Detail);
    }

    [Fact]
    public void AScanOnItsWayToDriveSaysHowFarItHasCome()
    {
        Assert.Equal("Sending to Drive…", ScanSendWords.Sending(0, 0, waiting: false));
        Assert.Equal("Sending to Drive: 80.0 MB of 204.2 MB", ScanSendWords.Sending(83_886_080, 214_137_544, waiting: false));
        Assert.Equal("The connection dropped at 80.0 MB of 204.2 MB. Trying again…", ScanSendWords.Sending(83_886_080, 214_137_544, waiting: true));
        Assert.Equal("Waiting for a connection to Drive…", ScanSendWords.Sending(0, 0, waiting: true));
    }

    [Fact]
    public void AFullDriveIsSaidAndKeepsTrying()
    {
        var now = new DateTime(2026, 12, 30, 9, 0, 0);
        var errands = ScanErrands.Empty.Owe("one", "content://one", "Scan.pdf", [ScanLeg.Drive], now)
            .Settle("one", ScanLeg.Drive, now, ScanSendProblem.DriveFull);

        Assert.False(ScanSendWords.IsFinal(ScanSendProblem.DriveFull));
        Assert.Contains("your Drive is out of space", ScanSendWords.Notice(errands)!.Detail);
    }
}
