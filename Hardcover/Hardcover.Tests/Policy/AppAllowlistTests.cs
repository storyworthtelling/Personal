using Hardcover.Domain.Policy;
using Xunit;

namespace Hardcover.Tests.Policy;

public class AppAllowlistTests
{
    private static readonly IReadOnlySet<string> NoOne = new HashSet<string>();
    private static readonly IReadOnlySet<string> Exempt = new HashSet<string> { "com.example.exempt" };

    private static InstalledApp Play(string p) => new(p, InstallSource.Play);
    private static InstalledApp Other(string p) => new(p, InstallSource.Other);
    private static InstalledApp System(string p) => new(p, InstallSource.System);

    [Fact]
    public void AnUnapprovedPlayAppIsSuspended()
    {
        var result = AppAllowlist.Unapproved([Play("com.example.a")], NoOne, Exempt);
        Assert.Contains("com.example.a", result);
    }

    [Fact]
    public void AnApprovedPlayAppRuns()
    {
        var approved = new HashSet<string> { "com.example.a" };
        Assert.Empty(AppAllowlist.Unapproved([Play("com.example.a")], approved, Exempt));
    }

    [Fact]
    public void ASystemAppIsNeverSuspendedByTheAllowlist()
    {
        Assert.Empty(AppAllowlist.Unapproved([System("com.android.dialer")], NoOne, Exempt));
    }

    [Fact]
    public void AnExemptAppRunsWithoutApproval()
    {
        Assert.Empty(AppAllowlist.Unapproved([Other("com.example.exempt"), Play("com.example.exempt")], NoOne, Exempt));
    }

    [Fact]
    public void TheSuiteRunsWithoutApprovalWhateverInstalledIt()
    {
        Assert.Empty(AppAllowlist.Unapproved([Other("com.storyworthtelling.focusphone.post")], NoOne, Exempt));
    }

    [Fact]
    public void AnAppNotFromPlayIsSuspendedEvenWhenApproved()
    {
        var approved = new HashSet<string> { "com.example.side" };
        Assert.Contains("com.example.side", AppAllowlist.Unapproved([Other("com.example.side")], approved, Exempt));
    }

    [Fact]
    public void TheSeedApprovesWhatIsAlreadyOnThePhoneFromPlayExceptTheNeverVisible()
    {
        var never = new HashSet<string> { "com.example.game" };
        var seed = AppAllowlist.Seed(
            [Play("com.example.a"), Play("com.example.game"), Other("com.example.side"), System("com.android.dialer"), Play("com.example.exempt")],
            never, Exempt);
        Assert.Equal(new[] { "com.example.a" }, seed.OrderBy(x => x));
    }
}
