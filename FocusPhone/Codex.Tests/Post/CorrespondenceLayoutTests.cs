using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// A correspondence opened on the desk (Phase 2 design, the owner's approved mock-up): the pieces in the order they came,
/// pencilled day labels between the days, a mail as a letter with its subject and first lines, a voicemail as a manila
/// envelope with its length and transcript, a picture text as a half-picture postcard, and a bar offering every way the
/// owner can reach them.
/// </summary>
public class CorrespondenceLayoutTests
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.Utc;

    // A Friday afternoon.
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 16, 0, 0, TimeSpan.Zero);

    private static TimelineItem Text(string who, DateTimeOffset when, string words = "See you at four", bool incoming = true,
        IReadOnlyList<AttachmentRef>? attachments = null) =>
        new(TimelineItemKind.Message, who, when, words, incoming, $"sms:{who}:{when.ToUnixTimeSeconds()}")
        {
            Attachments = attachments ?? [],
        };

    private static TimelineItem Mail(string from, DateTimeOffset when, string? subject, string? snippet,
        IReadOnlyList<AttachmentRef>? attachments = null) =>
        new(TimelineItemKind.Email, from, when, snippet, true, $"mail:{from}:{when.ToUnixTimeSeconds()}")
        {
            Subject = subject,
            Attachments = attachments ?? [],
        };

    private static TimelineItem Voicemail(string who, DateTimeOffset when, string words) =>
        new(TimelineItemKind.Voicemail, who, when, words, true, $"vm:{who}:{when.ToUnixTimeSeconds()}");

    private static readonly AttachmentRef Photo = new("p1", "stall.jpg", "image/jpeg", 1000);
    private static readonly AttachmentRef Pdf = new("d1", "minutes.pdf", "application/pdf", 1000);

    private static string NameOf(string key) => key switch
    {
        "2125550101" => "Marta Quill",
        "2125550102" => "Juno Hollis",
        "marta@example.com" => "Marta Quill",
        _ => key,
    };

    private static IReadOnlyList<CorrespondenceLine> Lay(bool group, params TimelineItem[] items) =>
        CorrespondenceLayout.Lay(items, group, Now, Zone, NameOf);

    private static List<CorrespondencePiece> Pieces(IReadOnlyList<CorrespondenceLine> lines) =>
        lines.Where(line => line.Piece is not null).Select(line => line.Piece!).ToList();

    [Fact]
    public void PiecesComeInTheOrderTheyCameWithADayLabelBeforeEachDay()
    {
        var lines = Lay(false,
            Text("2125550101", Now.AddMinutes(-4), "All set up"),
            Text("2125550101", Now.AddDays(-3).AddHours(-2), "Could you bring the table?"),
            Text("2125550101", Now.AddDays(-3), "Table is in the car", incoming: false));

        Assert.Equal("Tuesday", lines[0].Day);
        Assert.Equal("Could you bring the table?", lines[1].Piece!.Words);
        Assert.Equal("Table is in the car", lines[2].Piece!.Words);
        Assert.Equal("Today", lines[3].Day);
        Assert.Equal("All set up", lines[4].Piece!.Words);
        Assert.Equal(5, lines.Count);
    }

    [Fact]
    public void ADayIsNamedTodayYesterdayItsWeekdayThenItsDate()
    {
        var now = Now.DateTime;

        Assert.Equal("Today", CorrespondenceLayout.DayLabel(now.Date, now));
        Assert.Equal("Yesterday", CorrespondenceLayout.DayLabel(now.Date.AddDays(-1), now));
        Assert.Equal("Monday", CorrespondenceLayout.DayLabel(now.Date.AddDays(-4), now));
        Assert.Equal("Thursday, December 10", CorrespondenceLayout.DayLabel(now.Date.AddDays(-8), now));
        Assert.Equal("Monday, November 3, 2025", CorrespondenceLayout.DayLabel(new DateTime(2025, 11, 3), now));
    }

    [Fact]
    public void TodaysPiecesSayHowLongAgoAndEarlierOnesTheirClockTime()
    {
        var pieces = Pieces(Lay(false,
            Text("2125550101", new DateTimeOffset(2026, 12, 15, 9, 12, 0, TimeSpan.Zero)),
            Text("2125550101", Now.AddMinutes(-4))));

        Assert.Equal("9:12 am", pieces[0].When);
        Assert.Equal("4m ago", pieces[1].When);
    }

    [Fact]
    public void APersonsPieceIsSignedWithTheirFirstNameAndTheOwnersWithYou()
    {
        var pieces = Pieces(Lay(false,
            Text("2125550101", Now.AddHours(-2)),
            Text("2125550101", Now.AddHours(-1), incoming: false)));

        Assert.Equal("Marta", pieces[0].From);
        Assert.False(pieces[0].Outgoing);
        Assert.Equal("You", pieces[1].From);
        Assert.True(pieces[1].Outgoing);
    }

    [Fact]
    public void AGroupsPieceIsSignedWithItsSendersWholeName()
    {
        var pieces = Pieces(Lay(true, Text("2125550102", Now.AddHours(-1))));

        Assert.Equal("Juno Hollis", pieces[0].From);
    }

    [Fact]
    public void ANumberWithNoNameIsSignedWithTheNumberWhole()
    {
        var pieces = Pieces(Lay(false, Text("+1 212 555 0199", Now.AddHours(-1))));

        Assert.Equal("+1 212 555 0199", pieces[0].From);
    }

    [Fact]
    public void ALetterShowsItsSubjectAndFirstLinesAndReadsOnInItsOwnPage()
    {
        var body = "Could you bring the folding table? I will have the tins and the float, and Juno said she would "
            + "bring the cake stands if we can find room for them in the car, which I doubt, because the car is already "
            + "full of the bunting from last year and nobody has been brave enough to sort it.";

        var letter = Pieces(Lay(false, Mail("marta@example.com", Now.AddHours(-3), "Saturday’s bake sale", body)))[0];

        Assert.Equal(PieceKind.Letter, letter.Kind);
        Assert.Equal("Saturday’s bake sale", letter.Heading);
        Assert.True(letter.ReadsOn);
        Assert.EndsWith("…", letter.Words);
        Assert.True(letter.Words.Length <= CorrespondenceLayout.LetterOpening + 1);
        Assert.StartsWith("Could you bring the folding table?", letter.Words);
        // Cut between words, never inside one.
        Assert.Contains(letter.Words[..^1].Split(' ')[^1], body.Split(' '));
    }

    [Fact]
    public void AShortLetterIsShownWhole()
    {
        var letter = Pieces(Lay(false, Mail("marta@example.com", Now.AddHours(-3), null, "See you Saturday.")))[0];

        Assert.Equal("No subject", letter.Heading);
        Assert.Equal("See you Saturday.", letter.Words);
        Assert.True(letter.ReadsOn);
    }

    [Fact]
    public void AMailWithAFileIsAParcel()
    {
        var parcel = Pieces(Lay(false, Mail("marta@example.com", Now.AddHours(-3), "Minutes", "Attached.", [Pdf])))[0];

        Assert.Equal(PieceKind.Parcel, parcel.Kind);
        Assert.True(parcel.ReadsOn);
    }

    [Fact]
    public void AVoicemailIsAnEnvelopeWithItsLengthAndTranscript()
    {
        var envelope = Pieces(Lay(false, Voicemail("2125550101", Now.AddHours(-3), "(0:42) Hi, it’s Marta, just checking about the table.")))[0];

        Assert.Equal(PieceKind.Envelope, envelope.Kind);
        Assert.Equal("Voicemail · 42 seconds", envelope.Heading);
        Assert.Equal("“Hi, it’s Marta, just checking about the table.”", envelope.Words);
        Assert.False(envelope.ReadsOn);
    }

    [Fact]
    public void AVoicemailWithNoTranscriptSaysOnlyThatItCame()
    {
        var envelope = Pieces(Lay(false, Voicemail("2125550101", Now.AddHours(-3), "Voicemail")))[0];

        Assert.Equal("Voicemail", envelope.Heading);
        Assert.Equal(string.Empty, envelope.Words);
    }

    [Fact]
    public void ACallIsAnEnvelopeSayingHowItWent()
    {
        var missed = CallRecordMapper.Map("c1", "2125550101", Now.AddHours(-1).ToUnixTimeMilliseconds(), 3, 0);

        var envelope = Pieces(Lay(false, missed))[0];

        Assert.Equal(PieceKind.Envelope, envelope.Kind);
        Assert.Equal("Missed call", envelope.Heading);
        Assert.Equal(string.Empty, envelope.Words);
    }

    [Fact]
    public void APictureTextIsAPicturePostcard()
    {
        var postcard = Pieces(Lay(false, Text("2125550101", Now.AddMinutes(-4), "All set up! Save me a seat.", attachments: [Photo])))[0];

        Assert.Equal(PieceKind.Postcard, postcard.Kind);
        Assert.True(postcard.HasPicture);
        Assert.Equal("All set up! Save me a seat.", postcard.Words);
        Assert.Null(postcard.Heading);
    }

    [Fact]
    public void EachPieceKeepsTheItemItCameFrom()
    {
        var item = Text("2125550101", Now.AddMinutes(-4));

        Assert.Same(item, Pieces(Lay(false, item))[0].Item);
    }

    [Fact]
    public void APersonWithANumberAndAnAddressCanBeCalledEmailedAndTextedTextFirst()
    {
        var reach = CorrespondenceLayout.Reach(isGroup: false, groupKnown: false, hasPhone: true, hasEmail: true);

        Assert.Equal([ReachWay.Call, ReachWay.Email, ReachWay.Text], reach.Ways);
        Assert.Equal(ReachWay.Text, reach.Primary);
    }

    [Fact]
    public void APersonWithOnlyAnAddressIsWrittenTo()
    {
        var reach = CorrespondenceLayout.Reach(isGroup: false, groupKnown: false, hasPhone: false, hasEmail: true);

        Assert.Equal([ReachWay.Email], reach.Ways);
        Assert.Equal(ReachWay.Email, reach.Primary);
    }

    [Fact]
    public void AGroupIsTextedOnlyWhenEveryMemberIsKnown()
    {
        Assert.Equal([ReachWay.Text], CorrespondenceLayout.Reach(true, true, hasPhone: true, hasEmail: false).Ways);
        Assert.Empty(CorrespondenceLayout.Reach(true, false, hasPhone: true, hasEmail: false).Ways);
        Assert.Null(CorrespondenceLayout.Reach(true, false, hasPhone: true, hasEmail: false).Primary);
    }
}
