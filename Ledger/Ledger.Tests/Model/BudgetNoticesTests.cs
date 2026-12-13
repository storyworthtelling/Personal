using Index.Domain.Model;
using Xunit;

namespace Index.Tests.Model;

/// <summary>D49: a category whose limit couldn't be read raises a notice naming it and where the
/// question went; the same "recomputed from live state, nothing to mark seen" shape AccountNotices
/// already follows (Guard G25's rule, unnamed in the guard ledger only because Release B predates
/// Budget).</summary>
public class BudgetNoticesTests
{
    [Fact]
    public void UnreadableLimit_ProducesANoticeNamingTheCategory()
    {
        var notices = BudgetNotices.Build([new UnreadableLimit("Dining out")]);

        var notice = Assert.Single(notices);
        Assert.Contains("Dining out", notice.Headline);
        Assert.Contains("reMarkable", notice.Detail);
        // Mockup 8 draws this fold in Snowball's in-progress teal "because the budget is waiting, not wrong".
        Assert.Equal(NoticeSeverity.Progress, notice.Severity);
    }

    [Fact]
    public void NoUnreadableLimits_ProducesNoNotices()
    {
        Assert.Empty(BudgetNotices.Build([]));
    }

    [Fact]
    public void EachUnreadableCategory_GetsItsOwnNotice()
    {
        var notices = BudgetNotices.Build([new UnreadableLimit("Dining out"), new UnreadableLimit("Fuel")]);
        Assert.Equal(2, notices.Count);
    }

    // ---- Phase 2, release 1: the worksheet that hasn't reached the tablet ----

    [Theory]
    [InlineData(null)]
    [InlineData(BudgetMonthStatus.Draft)]
    public void ThisMonthsWorksheetNotSent_IsADogEar_ThatSaysItWillTryAgain(BudgetMonthStatus? status)
    {
        var notice = BudgetNotices.WorksheetNotSent(status);

        Assert.NotNull(notice);
        Assert.Equal("This month’s worksheet hasn’t reached the reMarkable", notice!.Headline);
        Assert.Equal("Index tries again each morning.", notice.Detail);
        Assert.Equal(NoticeSeverity.Caution, notice.Severity);
    }

    [Theory]
    [InlineData(BudgetMonthStatus.DeliveredToRemarkable)]
    [InlineData(BudgetMonthStatus.AwaitingConfirmation)]
    [InlineData(BudgetMonthStatus.Approved)]
    public void ThisMonthsWorksheetSent_RaisesNothing(BudgetMonthStatus status)
    {
        Assert.Null(BudgetNotices.WorksheetNotSent(status));
    }
}
