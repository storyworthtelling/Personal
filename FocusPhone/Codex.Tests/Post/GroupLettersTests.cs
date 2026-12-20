using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// A letter from one member of a text group to all the others lies in that group's correspondence (Release 2, the
/// owner's approved board 12 and ruling: "if an email is sent by one member and all the other members of the group are
/// the recipients, then that email chain should be shown in the same group"). Invented household.
/// </summary>
public class GroupLettersTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 14, 12, 0, TimeSpan.Zero);
    private const string Owner = "me@example.com";
    private const string Marta = "2125550101";
    private const string Owen = "2125550102";
    private const string Juno = "2125550103";

    private static readonly LetterGroup BakeSale = new("gm:c1", [Marta, Owen, Juno], ["+1 212-555-0101", "+1 212-555-0102", "+1 212-555-0103"]);

    private static readonly IdentityMap People = new(
        [[Marta, "marta@example.com"], [Owen, "owen@example.com"], [Juno, "juno@example.com"]], [], []);

    private static TimelineItem Letter(string from, string[] to, string[]? cc = null, int minute = 0, string? id = null)
    {
        var incoming = !string.Equals(from, Owner, StringComparison.OrdinalIgnoreCase);
        var other = incoming ? from : to[0];
        return new TimelineItem(TimelineItemKind.Email, other.ToLowerInvariant(), T0.AddMinutes(minute), "Here’s the stall plan.", incoming,
            id ?? $"mail:{minute}")
        {
            Subject = "Saturday’s bake sale",
            FromAddress = from,
            Recipients = to,
            CarbonCopy = cc ?? [],
            MessageId = $"<m{minute}@example.com>",
        };
    }

    private static IReadOnlyList<TimelineItem> Thread(params TimelineItem[] items) =>
        GroupLetters.Thread(items, [BakeSale], People, Owner);

    [Fact]
    public void ALetterFromOneMemberToAllTheOthersThreadsIntoTheGroup()
    {
        var letter = Letter("marta@example.com", ["owen@example.com", "juno@example.com", Owner]);

        var threaded = Assert.Single(Thread(letter));

        Assert.Equal("gm:c1", threaded.GroupId);
        Assert.Equal(BakeSale.Members, threaded.Participants);
        Assert.Equal(BakeSale.MemberAddresses, threaded.ParticipantAddresses);
        Assert.True(GroupLetters.IsToEveryone(threaded));
    }

    [Fact]
    public void CopiedMembersCountAsRecipients()
    {
        var letter = Letter("Marta@Example.com", [Owner], cc: ["owen@example.com", "JUNO@example.com"]);

        Assert.Equal("gm:c1", Assert.Single(Thread(letter)).GroupId);
    }

    [Fact]
    public void TheOwnersOwnLetterToEveryoneThreadsToo()
    {
        var letter = Letter(Owner, ["marta@example.com", "owen@example.com", "juno@example.com"]);

        Assert.Equal("gm:c1", Assert.Single(Thread(letter)).GroupId);
    }

    [Fact]
    public void ALetterThatLeavesAMemberOutStaysWithThePerson()
    {
        var letter = Letter("marta@example.com", ["owen@example.com", Owner]);

        Assert.Null(Assert.Single(Thread(letter)).GroupId);
    }

    [Fact]
    public void ALetterThatAlsoGoesToSomeoneOutsideTheGroupStaysWithThePerson()
    {
        var letter = Letter("marta@example.com", ["owen@example.com", "juno@example.com", "ida@example.com", Owner]);

        Assert.Null(Assert.Single(Thread(letter)).GroupId);
    }

    [Fact]
    public void ALetterTheOwnerWasNotSentIsLeftAlone()
    {
        var letter = Letter("marta@example.com", ["owen@example.com", "juno@example.com"]);

        Assert.Null(Assert.Single(Thread(letter)).GroupId);
    }

    [Fact]
    public void AMemberWhoseAddressIsOnNoCardCannotBeMatched()
    {
        var unlinked = new IdentityMap([[Marta, "marta@example.com"], [Owen, "owen@example.com"]], [], []);
        var letter = Letter("marta@example.com", ["owen@example.com", "juno@example.com", Owner]);

        Assert.Null(Assert.Single(GroupLetters.Thread([letter], [BakeSale], unlinked, Owner)).GroupId);
    }

    [Fact]
    public void TwoGroupsOfTheSamePeopleLeaveTheLetterWithThePerson()
    {
        var twin = BakeSale with { GroupId = "gm:c2" };
        var letter = Letter("marta@example.com", ["owen@example.com", "juno@example.com", Owner]);

        Assert.Null(Assert.Single(GroupLetters.Thread([letter], [BakeSale, twin], People, Owner)).GroupId);
    }

    [Fact]
    public void ALetterToOnePersonIsNeverAGroup()
    {
        var pair = new LetterGroup("gm:c3", [Marta], ["+1 212-555-0101"]);
        var letter = Letter("marta@example.com", [Owner]);

        Assert.Null(Assert.Single(GroupLetters.Thread([letter], [pair], People, Owner)).GroupId);
    }

    [Fact]
    public void TextsAndLettersAlreadyInAGroupAreUntouched()
    {
        var text = new TimelineItem(TimelineItemKind.Message, Marta, T0, "Who’s doing the float?", true, "sms:1");
        var grouped = Letter("marta@example.com", ["owen@example.com", "juno@example.com", Owner]) with { GroupId = "rcs:9" };

        var threaded = Thread(text, grouped);

        Assert.Same(text, threaded[0]);
        Assert.Equal("rcs:9", threaded[1].GroupId);
    }

    [Fact]
    public void TheGroupsAreTheBridgesGroups()
    {
        var known = KnownConversations.Empty
            .Remember(new BridgeConversation("c1", "Bake sale crew", true,
            [
                new BridgeParticipant("p0", "+1 212-555-0100", "Me", true),
                new BridgeParticipant("p1", "+1 212-555-0101", "Marta Quill", false),
                new BridgeParticipant("p2", "+1 212-555-0102", "Owen Bright", false),
            ]))
            .Remember(new BridgeConversation("c2", "Marta Quill", false,
                [new BridgeParticipant("p1", "+1 212-555-0101", "Marta Quill", false)]));

        var group = Assert.Single(GroupLetters.From(known));

        Assert.Equal("gm:c1", group.GroupId);
        Assert.Equal([Marta, Owen], group.Members);
    }

    [Fact]
    public void EmailAllAnswersTheNewestLetterToEveryoneElse()
    {
        var first = Letter("marta@example.com", ["owen@example.com", "juno@example.com", Owner], minute: 0);
        var newest = Letter("owen@example.com", ["Marta@example.com", "juno@example.com"], cc: [Owner], minute: 30) with { Subject = "Re: Saturday’s bake sale" };
        var threaded = Thread(first, newest);

        var reply = GroupLetters.ReplyAll(threaded, Owner);

        Assert.NotNull(reply);
        Assert.Equal(["owen@example.com", "Marta@example.com", "juno@example.com"], reply.To);
        Assert.Equal("Re: Saturday’s bake sale", reply.Subject);
        Assert.Equal("<m30@example.com>", reply.InReplyTo);
    }

    [Fact]
    public void AGroupWithNoLetterHasNoEmailAll()
    {
        var text = new TimelineItem(TimelineItemKind.Message, Marta, T0, "Who’s doing the float?", true, "sms:1") { GroupId = "gm:c1" };

        Assert.Null(GroupLetters.ReplyAll([text], Owner));
    }

    [Fact]
    public void AGroupLetterIsSignedToEveryone()
    {
        var letter = Assert.Single(Thread(Letter("marta@example.com", ["owen@example.com", "juno@example.com", Owner])));
        var mine = Assert.Single(Thread(Letter(Owner, ["marta@example.com", "owen@example.com", "juno@example.com"], minute: 5)));

        var lines = CorrespondenceLayout.Lay([letter, mine], isGroup: true, T0.AddHours(1), TimeZoneInfo.Utc, _ => "Marta Quill");
        var pieces = lines.Where(line => line.Piece is not null).Select(line => line.Piece!).ToList();

        Assert.Equal("Marta Quill · to everyone", pieces[0].From);
        Assert.Equal("You · to everyone", pieces[1].From);
    }

    [Fact]
    public void AGroupThatHasLettersIsReachedByEmailAndText()
    {
        var reach = CorrespondenceLayout.Reach(isGroup: true, groupKnown: true, hasPhone: true, hasEmail: true);

        Assert.Equal([ReachWay.Email, ReachWay.Text], reach.Ways);
        Assert.Equal(ReachWay.Text, reach.Primary);
        Assert.Equal("Email all", CorrespondenceLayout.Label(ReachWay.Email, isGroup: true));
        Assert.Equal("Text all", CorrespondenceLayout.Label(ReachWay.Text, isGroup: true));
        Assert.Equal("Email", CorrespondenceLayout.Label(ReachWay.Email, isGroup: false));
    }

    [Fact]
    public void AGroupWithLettersButNoKnownMembersIsStillEmailed()
    {
        var reach = CorrespondenceLayout.Reach(isGroup: true, groupKnown: false, hasPhone: false, hasEmail: true);

        Assert.Equal([ReachWay.Email], reach.Ways);
        Assert.Equal(ReachWay.Email, reach.Primary);
    }
}
