using Codex.Domain.Books;
using Codex.Domain.Diagnostics;
using Codex.Domain.Plate;
using Xunit;

namespace Codex.Tests.Diagnostics;

// Plate's lines for the log loop (plan §4.5): the DCIM insert at send time, where each scan went and how it
// ended, the recognition's closeness and decision (a number, never the picture or the name), and every errand
// another app sent. Plate kept no file log at all (G3).
public class PlateLogLinesTests
{
    [Fact]
    public void ASendSaysWhatReachedTheCameraRollAndWhatWasPutBack()
    {
        Assert.Equal("SEND 3 to DCIM/Camera", PlateLogLines.Sent(3, 0));
        Assert.Equal("SEND 2 to DCIM/Camera · 1 put back in the Darkroom", PlateLogLines.Sent(2, 1));
        Assert.Equal("SEND 2 of 2 through Post to a group · copies to DCIM/Camera", PlateLogLines.ToPost(SendPlace.Group, 2, 2, true));
        Assert.Equal("SEND 0 of 3 through Post to a person", PlateLogLines.ToPost(SendPlace.Person, 0, 3, false));
    }

    [Fact]
    public void ABooksPagesAreCountedAndNeverQuoted()
    {
        Assert.Equal("BOOK page from Drive: 412 words, letters 41 dots, crisp 0.48, numbered, flattened, 5.4 s",
            PlateLogLines.BookPage("Drive", 412, 41.2, 0.481, true, true, TimeSpan.FromSeconds(5.41)));
        Assert.Equal("BOOK scan from Drive: 318 pages, 209920 KB, 64 s", PlateLogLines.BookScanHere(318, 205L * 1024 * 1024, TimeSpan.FromSeconds(64)));
        Assert.Equal("BOOK settled 21 of 25 doubts (Done): 6 requests, 9000 tokens in, 800 out, 14 s", PlateLogLines.BookSettled("Done", 25, 4, 6, 9000, 800, TimeSpan.FromSeconds(14)));
        Assert.Equal("BOOK together: 1500 pages, 306 doubts, 240 MB held, 95 s", PlateLogLines.BookTogether(1500, 306, 240L * 1024 * 1024, TimeSpan.FromSeconds(95)));
        Assert.Equal("BOOK made: 312 pages, 24 chapters, 118 notes, 7 pictures, 1 left as they are, 2048 KB, 9 s", PlateLogLines.BookMade(312, 24, 118, 7, 1, 2048 * 1024, TimeSpan.FromSeconds(9)));
        Assert.Equal("BOOK set for the reMarkable: 408 pages, 3072 KB, 6 s", PlateLogLines.BookSet(408, 3072 * 1024, TimeSpan.FromSeconds(6)));
    }

    [Theory]
    [InlineData(ScanDestination.Drive, true, null, "SCAN Drive: handed over")]
    [InlineData(ScanDestination.Post, false, "not installed", "SCAN Post: not delivered — not installed")]
    public void AScanDeliverySaysWhereItWentAndHowItEnded(ScanDestination destination, bool delivered, string? reason, string line)
    {
        Assert.Equal(line, PlateLogLines.Delivered(destination, delivered, reason));
    }

    [Theory]
    [InlineData(ScanLeg.Remarkable, null, false, "SCAN Remarkable: landed")]
    [InlineData(ScanLeg.Drive, ScanSendProblem.NoNetwork, false, "SCAN Drive: not yet (NoNetwork)")]
    [InlineData(ScanLeg.Drive, ScanSendProblem.Gone, true, "SCAN Drive: let go (Gone)")]
    public void EachPlaceAScanIsOwedSaysHowItsTryEnded(ScanLeg leg, ScanSendProblem? problem, bool letGo, string line)
    {
        Assert.Equal(line, PlateLogLines.Leg(leg, problem, letGo));
    }

    [Fact]
    public void ARunOverWhatScansAreOwedIsOneLineOfCounts()
    {
        Assert.Equal("SCAN ERRANDS 1 landed, 2 not yet, 0 let go, 3 waiting", PlateLogLines.Errands(1, 2, 0, 3));
    }

    [Fact]
    public void ARecognitionLogsTheClosenessAndTheDecisionButNoName()
    {
        var match = new FaceMatch("contact-1", "Juniper Example", 0.41);

        var line = PlateLogLines.Recognised(2, match);

        Assert.Equal("RECOGNISE 2 faces · nearest 0.41 of 0.62 · suggested someone", line);
        Assert.DoesNotContain("Juniper", line);
    }

    [Fact]
    public void ARecognitionThatFoundNobodySaysSo()
    {
        Assert.Equal("RECOGNISE 1 face · nobody within 0.62", PlateLogLines.Recognised(1, FaceMatch.Unknown));
        Assert.Equal("RECOGNISE no faces", PlateLogLines.Recognised(0, FaceMatch.Unknown));
    }

    [Theory]
    [InlineData("android.media.action.IMAGE_CAPTURE", true, "ERRAND android.media.action.IMAGE_CAPTURE: returned a result")]
    [InlineData("android.media.action.IMAGE_CAPTURE", false, "ERRAND android.media.action.IMAGE_CAPTURE: cancelled")]
    public void AnErrandSaysWhetherItReturned(string action, bool returned, string line)
    {
        Assert.Equal(line, PlateLogLines.Errand(action, returned));
    }
}
