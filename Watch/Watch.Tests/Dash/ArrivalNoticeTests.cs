using Watch.Domain.Dash;
using static Watch.Tests.Dash.DashFixtures;

namespace Watch.Tests.Dash;

/// <summary>
/// Dash's own notice for a text that arrived (Phase 2, release 1: Dash owns an actionable notification, not Post's mirrored
/// one). The arrival names only the correspondence, so the notice takes its name and line from People waiting as Post
/// answers it; with no answer it still says a text came, and opens People waiting rather than a conversation it can't name.
/// </summary>
public class ArrivalNoticeTests
{
    [Fact]
    public void APersonsTextIsTheirNameAndLine()
    {
        var notice = ArrivalNotice.For(new DashArrived(LeeKey, T0, false), People.People);

        Assert.Equal(LeeKey, notice.Key);
        Assert.Equal("Lee", notice.Title);
        Assert.Equal("Running late. I’ll be at the field by four.", notice.Line);
        Assert.False(notice.Group);
        Assert.True(notice.Named);
        Assert.Equal(DashWords.Reply, notice.ReplyLabel);
    }

    [Fact]
    public void AGroupsTextRepliesToAll()
    {
        var notice = ArrivalNotice.For(new DashArrived(GroupKey, T0, false), People.People);

        Assert.Equal("Team snacks", notice.Title);
        Assert.True(notice.Group);
        Assert.Equal(DashWords.ReplyToAll, notice.ReplyLabel);
    }

    [Fact]
    public void NoAnswerFromThePhoneStillSaysATextCame()
    {
        var notice = ArrivalNotice.For(new DashArrived(LeeKey, T0, false), null);

        Assert.Equal(DashWords.TextArrived, notice.Title);
        Assert.Null(notice.Line);
        Assert.False(notice.Named);
        Assert.Null(notice.ReplyLabel);
    }

    [Fact]
    public void ACorrespondencePeopleWaitingDoesntHoldIsUnnamed()
    {
        var notice = ArrivalNotice.For(new DashArrived("c9999999999999999", T0, false), People.People);

        Assert.Equal(DashWords.TextArrived, notice.Title);
        Assert.False(notice.Named);
    }

    [Fact]
    public void AnEmptyLineIsNoLine() =>
        Assert.Null(ArrivalNotice.For(new DashArrived(LeeKey, T0, false), [new DashPerson(LeeKey, "Lee", "  ", T0, true, false)]).Line);

    [Fact]
    public void TheWordsAreTheWatchs() => Assert.Equal("A text arrived", DashWords.TextArrived);
}
