using Codex.Domain.Plate;
using Xunit;

namespace Codex.Tests.Plate;

/// <summary>The approved boards 9 to 11: where a send goes, the groups Post knows, and what the Darkroom says after.</summary>
public class PostSendTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 16, 58, 0);

    private static readonly PostGroup Sledging = new(
        "conv-1", "Sledging Saturday", ["Marta Quill", "Owen Bright", "June Hale", "Tess Lane"],
        ["555-0101", "555-0102", "555-0103", "555-0104"], Now.AddHours(-2));

    private static readonly PostGroup Quills = new(
        "conv-2", "The Quills", ["Marta Quill", "Theo Quill", "Ada Quill"], ["555-0101", "555-0105", "555-0106"], Now.AddDays(-1));

    private static readonly PostGroup BookClub = new(
        "conv-3", "Book club", ["Lena Reed", "Pia North", "Sam Dale", "Ola Finch", "Ben Ash", "Kit Vale"],
        ["555-0107", "555-0108", "555-0109", "555-0110", "555-0111", "555-0112"], new DateTime(2026, 12, 21, 9, 0, 0));

    private static DarkroomItem Photo(string id) => DarkroomItem.Photo(id, Now);

    [Fact]
    public void TheContractIsPostsOwnAndVersioned()
    {
        Assert.Equal("com.storyworthtelling.focusphone.communication.SEND_FROM_PLATE", PostSend.Permission);
        Assert.Equal("com.storyworthtelling.focusphone.communication.PlateSendActivity", PostSend.Activity);
        Assert.Equal("content://com.storyworthtelling.focusphone.communication.plategroups/groups", PostSend.GroupsUri);
        Assert.True(PostSend.Reads(1));
        Assert.False(PostSend.Reads(2));
    }

    [Fact]
    public void MembersCrossAsOneFieldAndComeBackWhole()
    {
        var joined = PostSend.Join(["Marta Quill", " ", "Owen Bright"]);
        Assert.Equal(["Marta Quill", "Owen Bright"], PostSend.Split(joined));
        Assert.Empty(PostSend.Split(null));
    }

    [Fact]
    public void TheGroupsAreNewestFirstAndFoundByNameOrMember()
    {
        var groups = PostGroups.Newest([BookClub, Sledging, Quills]);
        Assert.Equal(["Sledging Saturday", "The Quills", "Book club"], groups.Select(group => group.Title));

        Assert.Equal(["The Quills"], PostGroups.Matching(groups, "quills").Select(group => group.Title));
        Assert.Equal(["Sledging Saturday", "The Quills"], PostGroups.Matching(groups, "marta").Select(group => group.Title));
        Assert.Equal(3, PostGroups.Matching(groups, "  ").Count);
    }

    [Fact]
    public void EachGroupShowsThreeFacesHowManyAndWhenTheyLastWrote()
    {
        Assert.Equal(["MQ", "OB", "JH"], PostGroups.Faces(Sledging));
        Assert.Equal("4 people · last wrote today", PostGroups.Line(Sledging, Now));
        Assert.Equal("3 people · last wrote yesterday", PostGroups.Line(Quills, Now));
        Assert.Equal("6 people · last wrote Monday", PostGroups.Line(BookClub, Now));
        Assert.Equal("1 person", PostGroups.Line(Sledging with { Members = ["Ada Quill"], LastActive = null }, Now));
    }

    [Fact]
    public void TheWhereCardCountsWhatIsSent()
    {
        Assert.Equal("Send 2 pictures", SendWords.Heading([Photo("a.jpg"), Photo("b.jpg")]));
        Assert.Equal("Send 1 picture", SendWords.Heading([Photo("a.jpg")]));
        Assert.Equal("Send 1 video", SendWords.Heading([DarkroomItem.Video("v.mp4", Now, TimeSpan.FromSeconds(9))]));
        Assert.Equal("Send 2 pictures and videos", SendWords.Heading([Photo("a.jpg"), DarkroomItem.Video("v.mp4", Now, TimeSpan.Zero)]));
        var burst = DarkroomItem.Burst("burst_1", Now, ["f1.jpg", "f2.jpg", "f3.jpg"]);
        Assert.Equal("Send 3 pictures", SendWords.Heading([burst]));
    }

    [Fact]
    public void AScanNeverAsksWhere()
    {
        Assert.False(SendWords.AsksWhere([DarkroomItem.Scan("s.pdf", Now, "Lease", 2, ScanDestination.Drive)]));
        Assert.True(SendWords.AsksWhere([DarkroomItem.Scan("s.pdf", Now, "Lease", 2, ScanDestination.Drive), Photo("a.jpg")]));
    }

    [Fact]
    public void TheStatusLineSaysWhereTheyWent()
    {
        Assert.Equal("6 waiting · sending 2 to Sledging Saturday…", DarkroomWords.Status(6, 0, false, SendWords.Sending(2, "Sledging Saturday")));
        Assert.Equal("sent 2 to Sledging Saturday", SendWords.Sent(2, "Sledging Saturday"));
        Assert.Equal("6 waiting · sent 2 to Sledging Saturday", DarkroomWords.Status(6, 0, false, SendWords.Sent(2, "Sledging Saturday")));
        Assert.Equal("6 waiting · nothing backed up", DarkroomWords.Status(6, 0, false, null));
        Assert.Equal("2 chosen", DarkroomWords.Status(6, 2, true, SendWords.Sent(2, "Sledging Saturday")));
    }

    [Fact]
    public void TheNamedPrintsLeaveTheLineAndTheOtherChoicesStay()
    {
        var room = Darkroom.Empty.Add(Photo("a.jpg")).Add(Photo("b.jpg")).Add(Photo("c.jpg")).Choose("c.jpg");
        var (remaining, taken) = room.Take(["a.jpg", "gone.jpg"]);
        Assert.Equal(["a.jpg"], taken.Select(item => item.Id));
        Assert.Equal(2, remaining.Items.Count);
        Assert.True(remaining.IsChosen("c.jpg"));
    }

    [Fact]
    public void AFailureStaysOnTheLineAndSaysWhy()
    {
        Assert.Equal("Post couldn’t send 2 pictures to Sledging Saturday.", SendWords.NotSent(2, "Sledging Saturday"));
        Assert.Equal("Post couldn’t send 1 picture to Marta Quill.", SendWords.NotSent(1, "Marta Quill"));
        Assert.Equal("Post isn’t installed, so they’re still here.", SendWords.NoPost);
        Assert.Equal("Post didn’t say why. They’re still here.", SendWords.Why(null));
        Assert.Equal("Google Messages couldn’t be reached.", SendWords.Why("Google Messages couldn’t be reached."));
    }
}
