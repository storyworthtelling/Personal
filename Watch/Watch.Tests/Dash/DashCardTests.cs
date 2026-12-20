using System.Text;
using System.Text.Json;
using Watch.Domain;
using Watch.Domain.Dash;
using Watch.Domain.Dash.Logs;
using Watch.Domain.Wave.Logs;
using static Watch.Tests.Dash.DashFixtures;

namespace Watch.Tests.Dash;

/// <summary>
/// Release 2's Dash card (the owner's approved mock-up, Dec 2026): a photo seen whole, a call back placed by the watch on
/// the number Post would ring, and the wrist's log reaching the weekly loop through Post.
/// </summary>
public class DashCardTests
{
    private static DashMessage? Decode(string path, string json) => DashCodec.Decode(path, Encoding.UTF8.GetBytes(json)).Message;

    // ---- the whole photo ----

    [Fact]
    public void AWholePhotoIsAskedAndAnsweredOnThePhotosPath()
    {
        var ask = Assert.IsType<DashWholePhotoAsk>(DashCodec.Decode(WatchIdentity.DashPhotoPath, DashCodec.Encode(new DashWholePhotoAsk(PhotoId))).Message);
        var whole = Assert.IsType<DashWholePhoto>(DashCodec.Decode(WatchIdentity.DashPhotoPath, DashCodec.Encode(new DashWholePhoto(PhotoId, Jpeg))).Message);

        Assert.Equal(PhotoId, ask.Id);
        Assert.Equal(Jpeg, whole.Jpeg);
    }

    [Fact]
    public void AWholePhotoIsNeverTakenForTheSmallOne()
    {
        // The two answers wait on different tickets, so a small copy arriving late never fills the whole photo's screen.
        Assert.NotEqual(DashExchange.Awaits(new DashPhotoAsk(PhotoId)), DashExchange.Awaits(new DashWholePhotoAsk(PhotoId)));
        Assert.Equal(DashExchange.Awaits(new DashWholePhotoAsk(PhotoId)), DashExchange.Answers(new DashWholePhoto(PhotoId, Jpeg)));
        Assert.Equal(DashWaits.Photo, DashExchange.WaitFor(new DashWholePhotoAsk(PhotoId)));
    }

    [Fact]
    public void AWholePhotoMayBeLargerButStillOneMessage()
    {
        var biggest = new byte[DashLimits.WholePhotoBytes];
        Jpeg.CopyTo(biggest, 0);
        var bytes = DashCodec.Encode(new DashWholePhoto(PhotoId, biggest));

        Assert.True(DashLimits.WholePhotoBytes > DashLimits.PhotoBytes);
        Assert.True(bytes.Length <= DashLimits.MaxBytes, $"{bytes.Length} bytes");
        Assert.IsType<DashWholePhoto>(DashCodec.Decode(WatchIdentity.DashPhotoPath, bytes).Message);

        var past = new byte[DashLimits.WholePhotoBytes + 1];
        Jpeg.CopyTo(past, 0);
        Assert.Null(Decode(WatchIdentity.DashPhotoPath, $"{{\"v\":1,\"kind\":\"whole\",\"id\":\"{PhotoId}\",\"jpeg\":\"{Convert.ToBase64String(past)}\"}}"));
    }

    [Fact]
    public void AWholePhotoThatIsNotAJpegIsRefused()
    {
        Assert.Null(Decode(WatchIdentity.DashPhotoPath, $"{{\"v\":1,\"kind\":\"whole\",\"id\":\"{PhotoId}\",\"jpeg\":\"{Convert.ToBase64String([1, 2, 3, 4])}\"}}"));
        Assert.Null(Decode(WatchIdentity.DashPhotoPath, "{\"v\":1,\"kind\":\"ask-whole\",\"id\":\"not-an-attachment\"}"));
    }

    [Fact]
    public void TheWholeCopyFitsTheGlassNotTheBox()
    {
        // A tall phone photo keeps its shape at up to WholeLongSide on its longer side; never enlarged.
        Assert.Equal((480, 640), PhotoFit.WholeSize(3000, 4000));
        Assert.Equal((640, 360), PhotoFit.WholeSize(1920, 1080));
        Assert.Equal((300, 200), PhotoFit.WholeSize(300, 200));
        Assert.True(PhotoFit.FitsWhole(DashLimits.WholePhotoBytes));
        Assert.False(PhotoFit.FitsWhole(DashLimits.WholePhotoBytes + 1));
        Assert.Equal((480, 640), PhotoFit.WholeSizes(3000, 4000)[0]);
        Assert.Equal((240, 320), PhotoFit.WholeSizes(3000, 4000)[1]);
        Assert.Equal(4, PhotoFit.WholeSampleFor(3000, 4000));
    }

    [Fact]
    public void TheWholePictureSitsInsideTheRound()
    {
        foreach (var aspect in new[] { 0.5, 0.75, 1.0, 4.0 / 3, 16.0 / 9, 3.0 })
        {
            var frame = WholePhotoFrame.Fit(aspect);
            var halfDiagonal = Math.Sqrt(frame.Width * frame.Width + frame.Height * frame.Height) / 2;
            Assert.True(Math.Abs(frame.Width / frame.Height - aspect) < 1e-9);
            Assert.True(halfDiagonal <= WholePhotoFrame.Reach + 1e-9, $"{aspect}: {halfDiagonal}");
            Assert.True(frame.CentreY + frame.Height / 2 < WholePhotoFrame.CaptionCentre - 0.05, $"{aspect} reaches the caption");
        }
    }

    [Fact]
    public void TheCrownZoomsAndAFingerPansWithinThePicture()
    {
        var zoom = PhotoZoom.Whole;
        Assert.Equal(1.0, zoom.Scale);

        zoom = zoom.Turned(1.0);
        Assert.True(zoom.Scale > 1.0);
        zoom = zoom.Turned(100);
        Assert.Equal(PhotoZoom.MostScale, zoom.Scale);

        // At four times, the picture can be moved until its edge meets the frame's, and no further.
        zoom = zoom.Dragged(10, -10);
        var most = (PhotoZoom.MostScale - 1) / 2;
        Assert.Equal(most, zoom.PanX, 9);
        Assert.Equal(-most, zoom.PanY, 9);

        zoom = zoom.Turned(-100);
        Assert.Equal(PhotoZoom.Whole, zoom);
        Assert.Equal(0, PhotoZoom.Whole.Dragged(0.3, 0.3).PanX);
    }

    [Fact]
    public void TheArcSaysHowFarIn()
    {
        Assert.Equal(0, PhotoZoom.Whole.Depth);
        Assert.Equal(1, PhotoZoom.Whole.Turned(100).Depth);
    }

    // ---- the call back ----

    [Fact]
    public void ACallBackIsAskedByCorrespondenceAndAnsweredWithTheNumberPostWouldRing()
    {
        var ask = Assert.IsType<DashDialAsk>(DashCodec.Decode(WatchIdentity.DashDialPath, DashCodec.Encode(new DashDialAsk(LeeKey))).Message);
        var dial = Assert.IsType<DashDial>(DashCodec.Decode(WatchIdentity.DashDialPath, DashCodec.Encode(new DashDial(LeeKey, "+12125550101"))).Message);
        var none = Assert.IsType<DashDial>(DashCodec.Decode(WatchIdentity.DashDialPath, DashCodec.Encode(new DashDial(LeeKey, null))).Message);

        Assert.Equal(LeeKey, ask.Key);
        Assert.Equal("+12125550101", dial.Number);
        Assert.Null(none.Number);
        Assert.Equal(DashExchange.Awaits(ask), DashExchange.Answers(dial));
        Assert.Contains(WatchIdentity.DashDialPath, WatchIdentity.DashPaths);
    }

    [Fact]
    public void TheAnswerCarriesTheKeyAndTheNumberAndNothingElse()
    {
        using var document = JsonDocument.Parse(DashCodec.Encode(new DashDial(LeeKey, "2125550101")));
        Assert.Equal(["v", "kind", "key", "number"], document.RootElement.EnumerateObject().Select(property => property.Name));

        Assert.Null(Decode(WatchIdentity.DashDialPath, $"{{\"v\":1,\"kind\":\"dial\",\"key\":\"{LeeKey}\",\"number\":\"2125550101\",\"name\":\"Lee\"}}"));
    }

    [Theory]
    [InlineData("2125550101", true)]
    [InlineData("+12125550101", true)]
    [InlineData("911", true)]
    [InlineData("", false)]
    [InlineData("12", false)]
    [InlineData("212-555-0101", false)]
    [InlineData("+", false)]
    [InlineData("1+2125550101", false)]
    [InlineData("tel:2125550101", false)]
    [InlineData("2125550101;postd=1", false)]
    public void OnlyANumberToDialCrosses(string number, bool dialable)
    {
        Assert.Equal(dialable, DialNumber.IsDialable(number));
        var read = Decode(WatchIdentity.DashDialPath, $"{{\"v\":1,\"kind\":\"dial\",\"key\":\"{LeeKey}\",\"number\":\"{number}\"}}");
        Assert.Equal(dialable, read is DashDial);
    }

    [Fact]
    public void DialNumberKeepsTheDigitsPostSpells()
    {
        Assert.Equal("+12125550101", DialNumber.From("+1 (212) 555-0101"));
        Assert.Equal("2125550101", DialNumber.From("212.555.0101"));
        Assert.Null(DialNumber.From("Lee"));
        Assert.Null(DialNumber.From(null));
        Assert.Null(DialNumber.From("12"));
    }

    [Fact]
    public void OnlyAPersonIsCalled()
    {
        Assert.True(Conversation.Callable(Assert.IsType<DashThread>(Messages["person's thread"])));
        Assert.False(Conversation.Callable(GroupThread));
    }

    [Fact]
    public void ACallBackSaysWhyItDidNotStart()
    {
        Assert.Equal("Call", DashWords.Call);
        Assert.Equal("Calling Lee.", DashWords.Calling("Lee"));
        Assert.Equal("Asking your phone.", DashWords.AskingPhone);
        Assert.Equal("Lee has no number to call.", DashWords.NoNumber("Lee"));
        Assert.Equal("Dash isn’t allowed to make calls.", DashWords.CallNotAllowed);
        Assert.Equal("The call didn’t start.", DashWords.CallDidNotStart);
    }

    [Fact]
    public void CallAndReplySitSideBySide()
    {
        // The mock: Call outlined on the left, Reply filled on the right, both at the foot, inside the round.
        Assert.Equal(DashLayout.ReplyCentre, DashLayout.CallRowCentre, 2);
        var halfWidth = DashLayout.CallGap / 2 + DashLayout.CallWidth;
        var dy = DashLayout.CallRowCentre - 1 + DashLayout.PillHeight / 2;
        Assert.True(halfWidth * halfWidth + dy * dy < 1, "the pair leaves the round");
    }

    // ---- the wrist's log ----

    [Fact]
    public void DashsLogTravelsOnItsOwnPath()
    {
        var batch = new WristLogBatch("log-1", 2, [new WristLine(WristLevel.Info, T0, "DASH dictation: words")]);
        var read = DashLogCodec.Decode(WatchIdentity.DashLogPath, DashLogCodec.Encode(batch));

        Assert.True(read.Accepted);
        Assert.Equal(batch.Lines, read.Message!.Lines);
        Assert.False(DashLogCodec.Decode(WatchIdentity.DashPeoplePath, DashLogCodec.Encode(batch)).Accepted);
        Assert.DoesNotContain(WatchIdentity.DashLogPath, WatchIdentity.DashPaths);
    }

    [Theory]
    [InlineData(DictationOutcome.Words, "DASH dictation: words")]
    [InlineData(DictationOutcome.Empty, "DASH dictation: empty")]
    [InlineData(DictationOutcome.Cancelled, "DASH dictation: cancelled")]
    [InlineData(DictationOutcome.Unavailable, "DASH dictation: unavailable")]
    public void ADictationIsLoggedByItsOutcomeAlone(DictationOutcome outcome, string line)
    {
        Assert.Equal(line, DashLogLines.Dictation(outcome));
    }

    [Fact]
    public void ADictationsOutcomeIsWhatTheScreenGaveBack()
    {
        Assert.Equal(DictationOutcome.Words, Dictations.Of(returned: true, "On my way."));
        Assert.Equal(DictationOutcome.Empty, Dictations.Of(returned: true, " "));
        Assert.Equal(DictationOutcome.Empty, Dictations.Of(returned: true, null));
        Assert.Equal(DictationOutcome.Cancelled, Dictations.Of(returned: false, "ignored"));
    }

    [Theory]
    [InlineData(DialOutcome.Placed, "DASH call back: placed")]
    [InlineData(DialOutcome.NoNumber, "DASH call back: no number")]
    [InlineData(DialOutcome.NotAllowed, "DASH call back: not allowed")]
    [InlineData(DialOutcome.Refused, "DASH call back: refused")]
    [InlineData(DialOutcome.NoPhone, "DASH call back: no phone")]
    public void ACallBackIsLoggedByItsOutcomeAlone(DialOutcome outcome, string line)
    {
        Assert.Equal(line, DashLogLines.Dial(outcome));
    }
}
