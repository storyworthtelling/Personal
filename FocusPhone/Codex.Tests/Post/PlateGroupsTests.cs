using Codex.Domain.Plate;
using Codex.Domain.Post;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>The groups Post lists for Plate's group card (the Plate card's board 10). Invented names and numbers.</summary>
public class PlateGroupsTests
{
    private static readonly BridgeParticipant Me = new("1", "+15550100", "Me", true);
    private static readonly BridgeParticipant Robin = new("p2", "+15555550101", "Robin", false);
    private static readonly BridgeParticipant Lee = new("p3", "+15555550102", "Lee", false);
    private static readonly BridgeParticipant Sam = new("p4", "+15555550103", "Sam", false);

    private static readonly Dictionary<string, string> Book = new()
    {
        ["5555550101"] = "Robin Vale",
        ["5555550102"] = "Lee Ash",
    };

    private static string NameOf(string key) => Book.GetValueOrDefault(key, key);

    private static readonly DateTimeOffset Moved = new(2026, 12, 24, 15, 0, 0, TimeSpan.Zero);

    private static KnownConversations Known() => KnownConversations.Empty
        .Remember(new BridgeConversation("g1", "Book club", true, [Me, Robin, Lee]) { LastTimestamp = Moved.ToUnixTimeMilliseconds() * 1000 })
        .Remember(new BridgeConversation("g2", string.Empty, true, [Me, Robin, Lee, Sam]))
        .Remember(new BridgeConversation("c1", "Robin", false, [Me, Robin]) { LastTimestamp = 300 });

    [Fact]
    public void EveryGroupIsListedWithItsNameMembersNumbersAndConversation()
    {
        var rows = PlateGroups.From(Known(), GroupNames.Empty, NameOf, TimeZoneInfo.Utc);

        Assert.Equal(["g1", "g2"], rows.Select(row => row.ConversationId));
        Assert.Equal("Book club", rows[0].Title);
        Assert.Equal(["Robin Vale", "Lee Ash"], rows[0].Members);
        Assert.Equal(["+15555550101", "+15555550102"], rows[0].Numbers);
        Assert.Equal(new DateTime(2026, 12, 24, 15, 0, 0), rows[0].LastActive);
        Assert.Null(rows[1].LastActive);
        Assert.Equal(3, rows[1].Members.Count);
    }

    [Fact]
    public void ARowCrossesTheProviderWhole()
    {
        var row = PlateGroups.From(Known(), GroupNames.Empty, NameOf, TimeZoneInfo.Utc)[0];
        var back = PlateGroups.Read(
            row.ConversationId, row.Title, PostSend.Join(row.Members), PostSend.Join(row.Numbers), PlateGroups.Stamp(row.LastActive, TimeZoneInfo.Utc), TimeZoneInfo.Utc);

        Assert.Equal(row.ConversationId, back.ConversationId);
        Assert.Equal(row.Members, back.Members);
        Assert.Equal(row.Numbers, back.Numbers);
        Assert.Equal(row.LastActive, back.LastActive);
        Assert.Null(PlateGroups.Read("g2", "x", string.Empty, string.Empty, 0, TimeZoneInfo.Utc).LastActive);
    }
}
