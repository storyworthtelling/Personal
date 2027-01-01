using Codex.Domain.Car;
using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Xunit;

namespace Codex.Tests.Car;

/// <summary>Texts, group texts and voicemails in the car (the owner's approved boards 6 to 9).</summary>
public class CarTextsTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 8, 12, 0, 0, TimeSpan.Zero);
    private static readonly CarTicks All = new();

    private static TimelineItem Text(string words, string from = "5550100101", string? group = null, bool incoming = true) =>
        new(TimelineItemKind.Message, from, Now, words, incoming, "gm:1") { GroupId = group };

    [Fact]
    public void ATextFromSomeoneIsReadAsTheirs() =>
        Assert.Equal(new CarText("Marta Quill", null, "Running ten late"), CarTexts.For(Text("Running ten late"), "Marta Quill", null, All));

    [Fact]
    public void AGroupTextIsHeadedByTheGroup() =>
        Assert.Equal(new CarText("Owen Bright", "Sledging Saturday", "Bring the big one"),
            CarTexts.For(Text("Bring the big one", group: "gm:7"), "Owen Bright", "Sledging Saturday", All));

    [Fact]
    public void AGroupWithNoNameIsAGroup() => Assert.Equal("Group", CarTexts.For(Text("Hi", group: "gm:7"), "Owen Bright", null, All)!.Group);

    [Fact]
    public void AVoicemailSaysItsLengthAndReadsItsWords() =>
        Assert.Equal(new CarText("Owen Bright", null, "Voicemail, 42 seconds. Call me when you can"),
            CarTexts.For(Text("Voicemail from (555) 010-0102 (0:42): Call me when you can"), "Owen Bright", null, All));

    [Fact]
    public void AVoicemailWithoutALengthIsStillOne() =>
        Assert.Equal("Voicemail. Call me", CarTexts.For(Text("Voicemail from (555) 010-0102: Call me"), "Owen Bright", null, All)!.Words);

    [Theory]
    [InlineData("Voicemail from (555) 010-0102 (0:04): No transcript available.")]
    [InlineData("Voicemail from (555) 010-0102")]
    public void AVoicemailWaitsForItsTranscript(string words) => Assert.Null(CarTexts.For(Text(words), "Owen Bright", null, All));

    [Theory]
    [InlineData("Your verification code is 482913")]
    [InlineData("G-482913 is your code. Don’t share it.")]
    public void ACodeIsNeverReadOut(string words) => Assert.Null(CarTexts.For(Text(words, "72645"), "72645", null, All));

    [Fact]
    public void EachKindHasItsOwnTick()
    {
        var person = Text("Hello");
        var group = Text("Hello", group: "gm:7");
        var voicemail = Text("Voicemail from (555) 010-0102: Hello");

        Assert.Null(CarTexts.For(person, "Owen", null, All with { People = false }));
        Assert.NotNull(CarTexts.For(voicemail, "Owen", null, All with { People = false }));
        Assert.Null(CarTexts.For(group, "Owen", "Sledging", All with { Groups = false }));
        Assert.Null(CarTexts.For(voicemail, "Owen", null, All with { Voicemails = false }));
        Assert.NotNull(CarTexts.For(person, "Owen", null, All with { Voicemails = false }));
    }

    [Fact]
    public void TheOwnersOwnWordsArentReadBack() => Assert.Null(CarTexts.For(Text("On my way", incoming: false), "You", null, All));

    [Fact]
    public void AWordlessTextStillSaysItCame() => Assert.Equal("New message", CarTexts.For(Text(""), "Owen", null, All)!.Words);

    [Fact]
    public void AReplyGoesWhereThePhonesOwnWould()
    {
        var known = new ContactThread("group:gm:7", [Text("Hi", group: "gm:7")], Now)
        {
            IsGroup = true, Participants = ["5550100101", "5550100102"], ParticipantAddresses = ["+15550100101", "+15550100102"],
        };

        Assert.Equal(["+15550100101", "+15550100102"], CarReplies.Target(known, known.ContactKey, null)!.Recipients);
        Assert.Equal(["5550100101"], CarReplies.Target(null, "5550100101", "c1")!.Recipients);
        Assert.Equal("c1", CarReplies.Target(null, "5550100101", "c1")!.ConversationId);
        Assert.Null(CarReplies.Target(null, "group:gm:7", "c1"));
        Assert.Null(CarReplies.Target(null, "", null));
    }

    [Fact]
    public void AReplyThatDidntGoKeepsItsWords()
    {
        var (title, detail) = CarReplies.Notice(new LostReply("Owen Bright", "Five minutes", MayHaveGone: false));

        Assert.Equal("Your spoken reply to Owen Bright didn’t go.", title);
        Assert.Contains("“Five minutes”", detail, StringComparison.Ordinal);
        Assert.Contains("may not have gone", CarReplies.Notice(new LostReply("Owen", "Hi", true)).Title, StringComparison.Ordinal);
        Assert.Equal(3, new[] { CarReplies.Spoken(true, true), CarReplies.Spoken(false, true), CarReplies.Spoken(false, false) }.Distinct().Count());
    }

    [Fact]
    public void ADriveCountsWhatCameUpAndWhatWentBack()
    {
        var drive = CarDrive.Connected(null, Now);
        for (var i = 1; i <= 4; i++)
        {
            drive = CarDrive.TextCameUp(drive, Now.AddMinutes(i));
        }
        drive = CarDrive.ReplyWent(CarDrive.ReplyWent(drive, Now.AddMinutes(6)), Now.AddMinutes(7));

        Assert.Equal((4, 2), (drive.Texts, drive.Replies));
        Assert.Equal(drive, CarDrive.Read(drive.Write()));
        Assert.Equal("Last in the car yesterday: 4 texts announced, 2 spoken replies sent.", CarDrive.Line(drive, drive.LastAt.AddDays(1)));
        Assert.Equal("Last in the car today: 4 texts announced, 2 spoken replies sent.", CarDrive.Line(drive, drive.LastAt));
        Assert.StartsWith("Last in the car on ", CarDrive.Line(drive, drive.LastAt.AddDays(3)), StringComparison.Ordinal);
    }

    [Fact]
    public void AStopForGasIsTheSameDrive()
    {
        var drive = CarDrive.TextCameUp(null, Now);

        Assert.Equal(1, CarDrive.Connected(drive, Now + CarDrive.SameDrive).Texts);
        Assert.Equal(0, CarDrive.Connected(drive, Now + CarDrive.SameDrive + TimeSpan.FromMinutes(1)).Texts);
        // Measured from when the car went, not from the last text of a long quiet drive.
        Assert.Equal(1, CarDrive.Connected(CarDrive.Left(drive, Now.AddHours(2)), Now.AddHours(2).AddMinutes(10)).Texts);
        Assert.Equal(2, CarDrive.TextCameUp(drive, Now.AddHours(3)).Texts);
        Assert.Equal(1, CarDrive.TextCameUp(drive, Now.AddHours(13)).Texts);
    }

    [Fact]
    public void WithNothingToCountTheLineSaysSo()
    {
        Assert.Equal("Post hasn’t been in the car yet.", CarDrive.Line(null, Now));
        Assert.Equal("Last in the car today: no texts came up.", CarDrive.Line(CarDrive.Connected(null, Now), Now));
        Assert.Null(CarDrive.Read("nonsense"));
        Assert.Null(CarDrive.Read(null));
    }
}
