using Folio.Infrastructure.Services;
using Xunit;

namespace Folio.Tests.Services;

// What the desk says about a book, at a glance. The three failures this guards were all one screen:
// a heading that said "Reading now" over a book that had stopped, a summary that said "Writing the
// revision report" for a day of work, and an error that was recorded and never shown.
public class DeskStatusTests
{
    private static readonly PhaseProgress None = new(0, 0);

    private static NovelStatus Status(
        string stage = "ComposingAnalysis", string? lastError = null, bool needsAttention = false,
        string? step = "Reading the whole book through — read 3 of 17: Continuity editor",
        int attempts = 0, int maxAttempts = 6, PhaseProgress? notes = null, string? deliveryNote = null) =>
        new(Guid.NewGuid(), "The Salt Line", stage, lastError, None, None, None,
            notes ?? new PhaseProgress(41, 41), None, AnalysisReady: false, NeedsAttention: needsAttention,
            Step: step, Attempts: attempts, MaxAttempts: maxAttempts, DeliveryNote: deliveryNote);

    [Fact]
    public void ABookBeingReadSaysWhichReadItIsOn()
    {
        var line = DeskStatus.Of(Status());

        Assert.Equal("Reading now", line.Heading);
        Assert.Equal("Reading the whole book through — read 3 of 17: Continuity editor…", line.Summary);
        Assert.Null(line.Problem);
        Assert.False(line.Stuck);
    }

    [Fact]
    public void ABookWhoseChunksAreReadSaysItIsGatheringTheCastNotDrawingSheets()
    {
        var status = Status(stage: "BuildingDesignBible", step: null) with { Chunks = new PhaseProgress(4, 4) };  // not copy: a stage

        var line = DeskStatus.Of(status);

        Assert.Equal("Gathering the cast and the places…", line.Summary);
    }

    [Fact]
    public void ABookStillMappingItsChaptersSaysHowFarThroughItIs()
    {
        var line = DeskStatus.Of(Status(step: null, notes: new PhaseProgress(12, 41)));

        Assert.Equal("Analysing the manuscript — chapters 12 of 41…", line.Summary);
    }

    [Fact]
    public void AStoppedBookIsNotUnderTheReadingNowHeading()
    {
        var line = DeskStatus.Of(Status(
            lastError: "Reading pass 'story-integrity': ResponseTruncatedException: truncated (stop_reason=max_tokens)",
            needsAttention: true, attempts: 6));

        Assert.Equal("Needs you", line.Heading);
        Assert.True(line.Stuck);
        Assert.StartsWith("Stopped · ", line.Summary);
        Assert.Contains("read 3 of 17", line.Summary);
        Assert.Equal(
            "The reply was cut off at the output limit. Folio has stopped trying — tap the book, then Retry now.",
            line.Problem);
    }

    [Fact]
    public void ABookThatIsRetryingSaysSoAndHowManyTriesAreUsed()
    {
        var line = DeskStatus.Of(Status(
            lastError: "ConsolidateCraft: IOException: Software caused connection abort",
            attempts: 2));

        Assert.Equal("Reading now", line.Heading);
        Assert.False(line.Stuck);
        Assert.Equal(
            "The connection dropped part-way through — 2 of 6 tries used; trying again.",
            line.Problem);
    }

    [Fact]
    public void AnOfflinePhoneIsWaitingNotFailing()
    {
        var line = DeskStatus.Of(Status(
            lastError: "Reading pass 'x': HttpRequestException: Unable to resolve host \"api.anthropic.com\"",
            attempts: 0));

        Assert.Equal("The phone has no network — waiting to try again.", line.Problem);
    }

    [Fact]
    public void ACompletedBookIsTheLatestAndHasNoProblem()
    {
        var line = DeskStatus.Of(Status(stage: "Completed", step: null));

        Assert.Equal("Latest", line.Heading);
        Assert.Equal("Review delivered.", line.Summary);
        Assert.Null(line.Problem);
    }

    // The review finished, so "Review delivered." is true of the Drive copy — but the tablet is where it
    // is meant to be read, and the owner must be able to see at a glance that it did not get there.
    [Fact]
    public void ACompletedBookThatNeverReachedTheTabletSaysSo()
    {
        var line = DeskStatus.Of(Status(
            stage: "Completed", step: null,
            deliveryNote: "It didn’t reach the reMarkable: the PDF is 173 MB and the tablet takes up to 100 MB."));

        Assert.Equal("Latest", line.Heading);
        Assert.Equal("Review delivered.", line.Summary);
        Assert.Equal("It didn’t reach the reMarkable: the PDF is 173 MB and the tablet takes up to 100 MB.", line.Problem);
        Assert.False(line.Stuck);
    }

    [Fact]
    public void AFailedBookSaysItStoppedAndWhy()
    {
        var line = DeskStatus.Of(Status(stage: "Failed", step: null, lastError: "Ingest: InvalidOperationException: the document was empty"));

        Assert.Equal("Latest", line.Heading);
        Assert.Equal("Stopped.", line.Summary);
        Assert.Equal("The document was empty.", line.Problem);
    }

    // ---- what the owner's voice is told ----------------------------------------------------------

    [Fact]
    public void TheVoiceIsToldAnUnfinishedBookIsUnfinished()
    {
        var facts = DeskStatus.VoiceFacts(Status())!;

        Assert.Contains("NOT finished", facts);
        Assert.Contains("read 3 of 17", facts);
        Assert.Contains("Don’t say or imply", facts);
    }

    [Fact]
    public void TheVoiceIsToldACompletedBookIsDone()
    {
        var facts = DeskStatus.VoiceFacts(Status(stage: "Completed", step: null))!;

        Assert.Contains("finished and delivered", facts);
        Assert.DoesNotContain("NOT finished", facts);
    }

    [Fact]
    public void AStoppedBookGetsNoVoicedLineAtAll()
    {
        Assert.Null(DeskStatus.VoiceFacts(Status(lastError: "x", needsAttention: true, attempts: 6)));
    }

    /// <summary>
    /// A failed review is never voiced, at any attempt count (audit W10.5): errors are never voiced, and the desk
    /// shows why in plain words where the line would go.
    /// </summary>
    [Fact]
    public void AFailedReviewIsNeverVoiced()
    {
        Assert.Null(DeskStatus.VoiceFacts(Status(stage: "Failed", step: null)));
        Assert.Null(DeskStatus.VoiceFacts(Status(stage: "Failed", step: null, lastError: "x", attempts: 1)));
    }

    [Fact]
    public void ACancelledBookIsToldItDidNotFinish()
    {
        // The owner's own choice, not trouble: the line may speak of it.
        Assert.Contains("stopped this review", DeskStatus.VoiceFacts(Status(stage: "Cancelled", step: null))!);
    }
}
