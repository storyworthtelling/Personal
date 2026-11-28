using Watch.Domain.Dash;
using static Watch.Tests.Dash.DashFixtures;

namespace Watch.Tests.Dash;

/// <summary>
/// A reply from the wrist (W-5.1.2): dictated or typed, the same on the wire; named by the watch, so Post can answer it
/// and never send it twice (B2 keeps each send in its book). A send with no answer is asked again under the same name,
/// so a text that did go is not sent again; a send Post answered is a new send if the owner tries again.
/// </summary>
public class SendAttemptTests
{
    // Two names made from counted bytes, so no key-shaped run of digits sits in the source (NoKeysTests).
    private static readonly Guid First = new([.. Enumerable.Range(0, 16).Select(index => (byte)index)]);
    private static readonly Guid Second = new([.. Enumerable.Range(16, 16).Select(index => (byte)index)]);

    [Fact]
    public void AReplyGoesToItsCorrespondence()
    {
        var attempt = SendAttempt.Reply(LeeKey, "  No rush, I’ll save you a spot by the bench. ", First);

        var message = attempt.Message;

        Assert.Equal((attempt.Id, LeeKey, "No rush, I’ll save you a spot by the bench."), (message.Id, message.Key, message.Text));
        Assert.Empty(message.To);
    }

    [Fact]
    public void TheNameIsTheWatchsOwn()
    {
        var attempt = SendAttempt.Reply(LeeKey, "On my way.", First);

        Assert.True(DashIds.IsAct(attempt.Id), attempt.Id);
        Assert.Equal("send-" + First.ToString("N"), attempt.Id);
        Assert.Matches("^send-[0-9a-f]{32}$", attempt.Id);
    }

    [Fact]
    public void TwoSendsAreTwoNames() =>
        Assert.NotEqual(SendAttempt.Reply(LeeKey, "On my way.", First).Id, SendAttempt.Reply(LeeKey, "On my way.", Second).Id);

    [Fact]
    public void NoAnswerKeepsTheName()
    {
        var attempt = SendAttempt.Reply(LeeKey, "On my way.", First);

        Assert.Equal(attempt, attempt.Again(answered: null, Second));
    }

    [Fact]
    public void ATextThatMayHaveGoneKeepsItsName()
    {
        // The fix round (finding 6): Post can't tell whether it went, so trying again asks under the same name, which
        // Post answers from its book without sending it again; a second copy of the text is never the wrist's doing.
        var attempt = SendAttempt.Reply(LeeKey, "On my way.", First);

        Assert.Equal(attempt, attempt.Again(DashSendOutcome.MayHaveGone, Second));
    }

    [Theory]
    [InlineData(DashSendOutcome.NoRoute)]
    [InlineData(DashSendOutcome.Nowhere)]
    [InlineData(DashSendOutcome.Failed)]
    public void AnAnsweredSendIsANewOne(DashSendOutcome outcome)
    {
        var attempt = SendAttempt.Reply(LeeKey, "On my way.", First);

        var again = attempt.Again(outcome, Second);

        Assert.NotEqual(attempt.Id, again.Id);
        Assert.Equal((attempt.Key, attempt.Text), (again.Key, again.Text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void NothingToSayIsNoSend(string words) => Assert.Equal(SendCheck.Empty, SendAttempt.Check(words));

    [Fact]
    public void TooLongForOneTextIsRefused()
    {
        Assert.Equal(SendCheck.TooLong, SendAttempt.Check(new string('a', DashLimits.SendText + 1)));
        Assert.Equal(SendCheck.Fits, SendAttempt.Check(new string('a', DashLimits.SendText)));
        Assert.Equal(SendCheck.Fits, SendAttempt.Check("On my way."));
    }

    [Fact]
    public void ARefusedTextIsNeverMade() =>
        Assert.Throws<ArgumentException>(() => SendAttempt.Reply(LeeKey, " ", First));

    [Fact]
    public void ItTravelsOnTheSendPath()
    {
        var message = SendAttempt.Reply(LeeKey, "On my way.", First).Message;

        var read = DashCodec.Decode(message.Path, DashCodec.Encode(message));

        Assert.True(read.Accepted);
        Assert.Equal(DashCodec.Encode(message), DashCodec.Encode(read.Message!));
    }

    // ---- B6: a new text from the Rolodex ----

    [Fact]
    public void ANewTextGoesToItsContact()
    {
        var message = SendAttempt.NewText(LeeContact, " Running five minutes late. ", First).Message;

        Assert.Equal((LeeContact, (string?)null, "Running five minutes late."), (message.Contact, message.Key, message.Text));
        Assert.Empty(message.To);
        Assert.True(SendAttempt.NewText(LeeContact, "Hi", First).IsNewText);
        Assert.False(SendAttempt.Reply(LeeKey, "Hi", First).IsNewText);
    }

    [Fact]
    public void ANewTextIsNamedAsAReplyIs()
    {
        var attempt = SendAttempt.NewText(LeeContact, "On my way.", First);

        Assert.Equal("send-" + First.ToString("N"), attempt.Id);
        Assert.Equal(attempt, attempt.Again(answered: null, Second));
        Assert.NotEqual(attempt.Id, attempt.Again(DashSendOutcome.Failed, Second).Id);
        Assert.Equal(LeeContact, attempt.Again(DashSendOutcome.Failed, Second).Message.Contact);
    }

    [Theory]
    [InlineData(LeeKey)]
    [InlineData("2125550101")]
    [InlineData("")]
    public void ANewTextNeedsAContact(string to) =>
        Assert.Throws<ArgumentException>(() => SendAttempt.NewText(to, "On my way.", First));

    [Fact]
    public void ANewTextNeedsWords() =>
        Assert.Throws<ArgumentException>(() => SendAttempt.NewText(LeeContact, "  ", First));

    [Fact]
    public void ANewTextTravelsOnTheSendPath()
    {
        var message = SendAttempt.NewText(LeeContact, "On my way.", First).Message;

        var read = DashCodec.Decode(message.Path, DashCodec.Encode(message));

        Assert.True(read.Accepted);
        Assert.Equal(LeeContact, Assert.IsType<DashSend>(read.Message).Contact);
    }
}
