using Codex.Domain.Post;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// Forwarding a picture or clip from the viewer: who it goes to is chosen in the Rolodex, and this says where the send
/// goes, the same road a reply takes (the Messages conversation first, else the numbers).
/// </summary>
public class MediaForwardTests
{
    [Fact]
    public void AGroupIsSentIntoItsOwnConversationWithEveryoneButMe()
    {
        var group = new BridgeConversation("c-41", "Book club", true,
        [
            new BridgeParticipant("p1", "+15550100101", "Ada", false),
            new BridgeParticipant("p2", "+15550100102", "Bea", false),
            new BridgeParticipant("me", "+15550100199", "Me", true),
        ]);

        var target = MediaForward.ToGroup(group);

        Assert.Equal("c-41", target.ConversationId);
        Assert.Equal(["+15550100101", "+15550100102"], target.Recipients);
    }

    [Fact]
    public void APersonIsSentToTheirFirstNumber()
    {
        var target = MediaForward.ToPerson(["555-0101", "555-0102"]);

        Assert.NotNull(target);
        Assert.Null(target.ConversationId);
        Assert.Equal(["555-0101"], target.Recipients);
    }

    [Fact]
    public void SomeoneWithNoNumberCannotBeSentAPicture()
    {
        Assert.Null(MediaForward.ToPerson([]));
    }

    [Fact]
    public void ThePromptNamesWhatIsBeingForwarded()
    {
        Assert.Equal("Choose who gets the picture.", MediaForward.Prompt(isVideo: false));
        Assert.Equal("Choose who gets the video.", MediaForward.Prompt(isVideo: true));
    }
}
