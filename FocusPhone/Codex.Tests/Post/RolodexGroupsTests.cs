using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// Groups in the Rolodex (Phase 2, release 1): every group Google Messages has, under the name the Mailbox gives it,
/// with who is in it, so a group can be texted without first finding one of its messages. Invented names and numbers.
/// </summary>
public class RolodexGroupsTests
{
    private static readonly BridgeParticipant Me = new("1", "+15550100", "Me", true);
    private static readonly BridgeParticipant Robin = new("p2", "+15555550101", "Robin", false);
    private static readonly BridgeParticipant Lee = new("p3", "+15555550102", "Lee", false);
    private static readonly BridgeParticipant Sam = new("p4", "+15555550103", "Sam", false);
    private static readonly BridgeParticipant Juniper = new("p5", "+15555550104", "Juniper", false);

    private static readonly Dictionary<string, string> Book = new()
    {
        ["5555550101"] = "Robin",
        ["5555550102"] = "Lee",
        ["5555550103"] = "Sam",
    };

    private static string NameOf(string key) => Book.GetValueOrDefault(key, key);

    private static KnownConversations Known() => KnownConversations.Empty
        .Remember(new BridgeConversation("g1", "Book club", true, [Me, Robin, Lee]) { LastTimestamp = 100 })
        .Remember(new BridgeConversation("g2", string.Empty, true, [Me, Robin, Lee, Sam, Juniper]) { LastTimestamp = 200 })
        .Remember(new BridgeConversation("c1", "Robin", false, [Me, Robin]) { LastTimestamp = 300 });

    [Fact]
    public void EveryGroupIsListedNewestFirstWithItsMembers()
    {
        var names = GroupNames.Empty.Learn(GroupNames.KeyFor("gm:g1"), "Book club");

        var rows = RolodexGroups.Rows(Known(), names, NameOf);

        Assert.Equal(2, rows.Count);
        Assert.Equal(TimelineMerger.GroupThreadKey("gm:g2"), rows[0].ThreadKey);
        Assert.Equal("Robin, Lee, Sam +1", rows[0].Title);
        Assert.Equal("Robin, Lee, Sam, 5555550104", rows[0].Members);
        Assert.Equal("Book club", rows[1].Title);
        Assert.Equal("Robin, Lee", rows[1].Members);
    }

    // The owner's name for a group wins here as it does in the Mailbox.
    [Fact]
    public void TheOwnersNameForAGroupWins()
    {
        var names = GroupNames.Empty
            .Learn(GroupNames.KeyFor("gm:g1"), "Book club")
            .Name(GroupNames.KeyFor("gm:g1"), "Thursday readers");

        var rows = RolodexGroups.Rows(Known(), names, NameOf);

        Assert.Equal("Thursday readers", rows[1].Title);
    }

    [Fact]
    public void AFindMatchesAGroupsNameOrAMember()
    {
        var rows = RolodexGroups.Rows(Known(), GroupNames.Empty.Learn(GroupNames.KeyFor("gm:g1"), "Book club"), NameOf);

        Assert.Equal(["Book club"], RolodexGroups.Matching(rows, "book").Select(row => row.Title).ToArray());
        Assert.Equal(2, RolodexGroups.Matching(rows, "lee").Count);
        Assert.Equal(2, RolodexGroups.Matching(rows, "  ").Count);
        Assert.Empty(RolodexGroups.Matching(rows, "nobody"));
    }
}
