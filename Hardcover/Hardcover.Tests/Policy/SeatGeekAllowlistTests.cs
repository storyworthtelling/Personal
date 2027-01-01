using Hardcover.Domain.Apps;
using Hardcover.Domain.Policy;
using Xunit;

namespace Hardcover.Tests.Policy;

/// <summary>SeatGeek is kept out of every filter by name (owner's ruling, Jan 2027), but not out of the owner's own block.</summary>
public class SeatGeekAllowlistTests
{
    private const string SeatGeek = "com.seatgeek.android";

    private static PolicyContext Context(
        bool admin = false, string[]? browsers = null, string[]? neverVisible = null, string[]? unapproved = null, string[]? blocked = null) =>
        new(
            OwnPackages: PolicyContext.FocusPhonePackages,
            BrowserPackages: (browsers ?? []).ToHashSet(),
            OtherHomePackages: new HashSet<string>(),
            DebuggingLockedDown: false,
            NeverVisiblePackages: (neverVisible ?? []).ToHashSet(),
            AdminModeActive: admin,
            BlockedPackages: (blocked ?? []).ToHashSet(),
            UnapprovedPackages: (unapproved ?? []).ToHashSet());

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoFilterSuspendsIt(bool admin)
    {
        var plan = PolicyPlanBuilder.Build(Context(admin, browsers: [SeatGeek], neverVisible: [SeatGeek], unapproved: [SeatGeek]));

        Assert.Contains(SeatGeek, plan.RunnablePackages);
        Assert.DoesNotContain(SeatGeek, plan.SuspendedPackages);
    }

    [Fact]
    public void TheOwnersOwnBlockStillHolds()
    {
        var plan = PolicyPlanBuilder.Build(Context(blocked: [SeatGeek]));

        Assert.Contains(SeatGeek, plan.SuspendedPackages);
        Assert.DoesNotContain(SeatGeek, plan.RunnablePackages);
    }

    [Fact]
    public void ItNeedsNoApproval() => Assert.True(PlayRating.IsExempt(SeatGeek));
}
