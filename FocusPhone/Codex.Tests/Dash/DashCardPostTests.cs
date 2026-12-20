using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Codex.Infrastructure.Dash;
using Codex.Infrastructure.Wave;
using Watch.Domain;
using Watch.Domain.Dash;
using Watch.Domain.Dash.Logs;
using Watch.Domain.Updates;
using Watch.Domain.Wave.Logs;
using Xunit;

namespace Codex.Tests.Dash;

/// <summary>
/// Post's half of Release 2's Dash card (the owner's approved mock-up): a photo sent whole for its own screen, the number a
/// call back rings (the one Post's own Call would), and the wrist's log taken into Post's. Invented people and numbers.
/// </summary>
public class DashCardPostTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 16, 20, 0, TimeSpan.Zero);
    private static readonly DashConditions Now = new(T0, TimeSpan.FromSeconds(6), BridgeConnected: false, CanSendSms: true);

    private const string Lee = "2125550101";
    private const string Robin = "2125550102";
    private const string Sam = "2125550103";
    private const string SamMail = "sam@example.com";

    private static TimelineItem Text(string who, int minute, string words = "hi") =>
        new(TimelineItemKind.Message, who, T0.AddMinutes(minute), words, Incoming: true, $"sms:{who}:{minute}");

    private static TimelineItem GroupText(string who, int minute) =>
        Text(who, minute) with
        {
            GroupId = "mms:17",
            Participants = [Lee, Robin, Sam],
            ParticipantAddresses = ["+12125550101", "+12125550102", "+12125550103"],
        };

    private static TimelineItem Mail(string from, int minute) =>
        new(TimelineItemKind.Email, from, T0.AddMinutes(minute), "See you there.", Incoming: true, $"mail:{from}:{minute}")
        {
            Subject = "Saturday plans",
            FromAddress = from,
            MailClass = MailClass.Human,
            MessageId = $"<{minute}@example.com>",
        };

    private static TimelineItem Picture(string who, int minute) =>
        Text(who, minute, "") with { Attachments = [new AttachmentRef("part:7", "photo.jpg", "image/jpeg", 2_400_000)] };

    private static DashRelay Relay(params TimelineItem[] items) =>
        new(new DashSnapshot(items.ToList(), new HashSet<(TimelineItemKind, string)>(), SpamList.From([]), new DeleteBuffer(),
            new Tombstones(), PerKeyIdentityResolver.Instance, new ReadState(new Dictionary<string, DateTimeOffset>()), GroupNames.Empty,
            key => key == Lee ? "Lee" : key));

    private static RolodexRelay NoRolodex() => throw new InvalidOperationException("The address book was read for a message that needs none.");

    private static string KeyOf(string threadKey) => DashIds.Correspondence(threadKey);

    private static readonly byte[] Shrunk = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0xFF, 0xD9];

    // ---- the whole photo ----

    [Fact]
    public void AWholePhotoIsFetchedAsTheSmallOneIs()
    {
        var picture = Picture(Lee, -2);
        var id = DashIds.Attachment(picture.SourceId, "part:7");

        var turn = Assert.IsType<DashWholePhotoTurn>(DashInbox.Turn(new DashWholePhotoAsk(id), () => Relay(Text(Lee, -9), picture), NoRolodex, new DashActs(), Now));

        Assert.Equal((id, picture.SourceId, "part:7"), (turn.Ask.Id, turn.Plan.Item.SourceId, turn.Plan.Attachment.Id));
        Assert.Equal(WatchIdentity.DashPhotoPath, turn.Path);
    }

    [Fact]
    public void AWholePhotoIsAnsweredWithinItsOwnBudget()
    {
        var picture = Picture(Lee, -2);
        var id = DashIds.Attachment(picture.SourceId, "part:7");
        var turn = Assert.IsType<DashWholePhotoTurn>(DashInbox.Turn(new DashWholePhotoAsk(id), () => Relay(picture), NoRolodex, new DashActs(), Now));

        var answer = Assert.IsType<DashAnswer>(DashInbox.WholePhoto(turn, Shrunk));
        Assert.Equal(Shrunk, Assert.IsType<DashWholePhoto>(answer.Reply).Jpeg);

        var tooBig = new byte[DashLimits.WholePhotoBytes + 1];
        Shrunk.CopyTo(tooBig, 0);
        Assert.Equal((DashOutcome?)DashOutcome.Unfetched, Assert.IsType<DashNoTurn>(DashInbox.WholePhoto(turn, tooBig)).Outcome);
        Assert.Equal((DashOutcome?)DashOutcome.Unfetched, Assert.IsType<DashNoTurn>(DashInbox.WholePhoto(turn, null)).Outcome);
    }

    [Fact]
    public void AnUnknownWholePhotoIsNotAnswered()
    {
        var turn = DashInbox.Turn(new DashWholePhotoAsk(DashIds.Attachment("sms:elsewhere", "part:1")), () => Relay(Picture(Lee, -2)), NoRolodex, new DashActs(), Now);

        Assert.Equal((DashOutcome?)DashOutcome.Unknown, Assert.IsType<DashNoTurn>(turn).Outcome);
    }

    // ---- the call back ----

    [Fact]
    public void ACallBackIsTheNumberPostsOwnCallWouldRing()
    {
        var turn = DashInbox.Turn(new DashDialAsk(KeyOf(Lee)), () => Relay(Text(Lee, -2)), NoRolodex, new DashActs(), Now);

        var answer = Assert.IsType<DashAnswer>(turn);
        var dial = Assert.IsType<DashDial>(answer.Reply);
        Assert.Equal((KeyOf(Lee), Lee), (dial.Key, dial.Number));
        Assert.Equal((DashOutcome.Answered, 1), (answer.Outcome, answer.Count));
    }

    [Fact]
    public void AGroupIsNeverCalled()
    {
        var group = GroupText(Robin, -2);
        var key = KeyOf(TimelineMerger.GroupThreadKey("mms:17"));

        var answer = Assert.IsType<DashAnswer>(DashInbox.Turn(new DashDialAsk(key), () => Relay(group), NoRolodex, new DashActs(), Now));

        Assert.Null(Assert.IsType<DashDial>(answer.Reply).Number);
        Assert.Equal(DashOutcome.Unknown, answer.Outcome);
    }

    [Fact]
    public void SomeoneWithOnlyMailHasNoNumber()
    {
        var answer = Assert.IsType<DashAnswer>(DashInbox.Turn(new DashDialAsk(KeyOf(SamMail)), () => Relay(Mail(SamMail, -3)), NoRolodex, new DashActs(), Now));

        Assert.Null(Assert.IsType<DashDial>(answer.Reply).Number);
        Assert.Equal((DashOutcome.Unknown, 0), (answer.Outcome, answer.Count));
    }

    [Fact]
    public void ACorrespondencePostDoesNotShowIsNotAnswered()
    {
        var turn = DashInbox.Turn(new DashDialAsk(KeyOf(Robin)), () => Relay(Text(Lee, -2)), NoRolodex, new DashActs(), Now);

        Assert.Equal((DashOutcome?)DashOutcome.Unknown, Assert.IsType<DashNoTurn>(turn).Outcome);
    }

    [Fact]
    public void TheAnswerNeverPrintsTheNumber()
    {
        Assert.DoesNotContain(Lee, new DashDial(KeyOf(Lee), Lee).ToString(), StringComparison.Ordinal);
    }

    // ---- the wrist's log ----

    [Fact]
    public void DashsLinesAreTakenLikeWavesAndChecked()
    {
        var batch = new WristLogBatch("log-1", 1,
        [
            new WristLine(WristLevel.Info, T0, "DASH dictation: words"),
            new WristLine(WristLevel.Warn, T0, "DASH call back: refused at https://example.com/x"),
        ]);

        var taken = WristLogIntake.Take(DashLogCodec.Decode(WatchIdentity.DashLogPath, DashLogCodec.Encode(batch)));

        Assert.Equal(ContractRefusal.None, taken.Refusal);
        Assert.Equal(["DASH dictation: words"], taken.Lines.Select(line => line.Text));
        Assert.Equal((1, 1), (taken.Refused, taken.DroppedOnWrist));
        Assert.Equal(ContractRefusal.Unreadable, WristLogIntake.Take(DashLogCodec.Decode(WatchIdentity.WaveLogPath, DashLogCodec.Encode(batch))).Refusal);
    }
}
