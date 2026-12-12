using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// The Google Messages conversations Post has heard of, kept across a restart (Phase 2, release 1). A bridge message
/// that arrived before its conversation used to be threaded as nobody's group, so one group showed twice and filing one
/// left the other; and a group's own name was never read at all. Invented numbers and names throughout.
/// </summary>
public class KnownConversationsTests
{
    private static readonly BridgeParticipant Me = new("1", "+15550100", "Me", true);
    private static readonly BridgeParticipant Robin = new("p2", "+1 (555) 555-0101", "Robin", false);
    private static readonly BridgeParticipant Lee = new("p3", "+15555550102", "Lee", false);

    private static BridgeConversation Group(string id = "g1", string name = "Book club", long at = 100) =>
        new(id, name, true, [Me, Robin, Lee]) { LastTimestamp = at };

    private static BridgeConversation OneToOne(string id = "c1", long at = 50) =>
        new(id, "Robin", false, [Me, Robin]) { LastTimestamp = at };

    [Fact]
    public void AConversationIsFoundAgainAfterARestart()
    {
        var book = KnownConversations.Empty.Remember(Group()).Remember(OneToOne());

        var read = KnownConversations.Read(book.Write());

        var group = read.Find("g1")!;
        Assert.Equal("Book club", group.Name);
        Assert.True(group.IsGroup);
        Assert.Equal(100, group.LastTimestamp);
        Assert.Equal(["1", "p2", "p3"], group.Participants.Select(p => p.Id).ToArray());
        Assert.Equal("+1 (555) 555-0101", group.Participants[1].Number);
        Assert.True(group.Participants[0].IsMe);
        Assert.NotNull(read.Find("c1"));
        Assert.Null(read.Find("nope"));
    }

    // Every connect hears every conversation again; an unchanged one is not written again.
    [Fact]
    public void HearingTheSameConversationAgainChangesNothing()
    {
        var book = KnownConversations.Empty.Remember(Group());

        Assert.Same(book, book.Remember(Group()));
        Assert.NotSame(book, book.Remember(Group(name: "Book club!")));
    }

    [Fact]
    public void AnUnreadableBookReadsAsEmpty()
    {
        Assert.Null(KnownConversations.Read("{not json").Find("g1"));
        Assert.Null(KnownConversations.Read(null).Find("g1"));
        Assert.Empty(KnownConversations.Read(string.Empty).Groups);
    }

    [Fact]
    public void OnlyTheNewestAreKept()
    {
        var book = KnownConversations.Empty;
        for (var i = 0; i < KnownConversations.Keep + 5; i++)
        {
            book = book.Remember(OneToOne("c" + i, at: i));
        }

        var read = KnownConversations.Read(book.Write());

        Assert.Null(read.Find("c0"));
        Assert.Null(read.Find("c4"));
        Assert.NotNull(read.Find("c5"));
        Assert.NotNull(read.Find("c" + (KnownConversations.Keep + 4)));
    }

    // A group is what the message mapper calls one: Messages says so, or more than one other person is in it.
    [Fact]
    public void TheGroupsAreListedNewestFirst()
    {
        var unnamedThree = new BridgeConversation("g2", string.Empty, false, [Me, Robin, Lee]) { LastTimestamp = 300 };
        var book = KnownConversations.Empty.Remember(Group(at: 100)).Remember(OneToOne(at: 200)).Remember(unnamedThree);

        Assert.Equal(["g2", "g1"], book.Groups.Select(group => group.ConversationId).ToArray());
    }

    // A notification's shortcut id is Messages' own conversation id, so it is the same group the bridge knows.
    [Fact]
    public void ANotificationsGroupIsTheBridgesGroupWithItsId()
    {
        var book = KnownConversations.Empty.Remember(Group()).Remember(OneToOne());

        Assert.Equal("g1", book.GroupFor("g1", "Anything")?.ConversationId);
        Assert.Null(book.GroupFor("c1", "Robin"));
    }

    // Failing the id, the name: only when exactly one known group is called that, since two groups can share one.
    [Fact]
    public void FailingTheIdAGroupIsFoundByItsOnlyName()
    {
        var book = KnownConversations.Empty.Remember(Group()).Remember(Group("g2", "Family"));

        Assert.Equal("g1", book.GroupFor("shortcut-7", " Book club ")?.ConversationId);
        Assert.Equal("g1", book.GroupFor(null, "Book club")?.ConversationId);
        Assert.Null(book.GroupFor("shortcut-7", null));

        var twice = book.Remember(Group("g3", "Family"));
        Assert.Null(twice.GroupFor(null, "Family"));
    }

    [Fact]
    public void AGroupsOwnNameIsItsName()
    {
        Assert.Equal("Book club", KnownConversations.NameOf(Group(name: "  Book club ")));
        Assert.Null(KnownConversations.NameOf(Group(name: " ")));
        Assert.Null(KnownConversations.NameOf(OneToOne()));
    }

    // What the Rolodex opens: the group's own correspondence, its members and where its replies go, with nothing in it.
    [Fact]
    public void AGroupOpensAsItsOwnCorrespondence()
    {
        var thread = KnownConversations.ThreadFor(Group());

        Assert.Equal(TimelineMerger.GroupThreadKey("gm:g1"), thread.ContactKey);
        Assert.True(thread.IsGroup);
        Assert.Empty(thread.Items);
        Assert.Equal(["5555550101", "5555550102"], thread.Participants.ToArray());
        Assert.Equal(["+1 (555) 555-0101", "+15555550102"], thread.ParticipantAddresses.ToArray());
    }

    [Fact]
    public void AThreadKeyNamesItsGroup()
    {
        var book = KnownConversations.Empty.Remember(Group()).Remember(OneToOne());

        Assert.Equal("g1", book.ForThreadKey(TimelineMerger.GroupThreadKey("gm:g1"))?.ConversationId);
        Assert.Null(book.ForThreadKey(TimelineMerger.GroupThreadKey("gm:c1")));
        Assert.Null(book.ForThreadKey(TimelineMerger.GroupThreadKey("rcs:g1")));
        Assert.Null(book.ForThreadKey("5555550101"));
    }
}
