using System.Text.Json;
using Hardcover.Infrastructure.Lockdown;
using Storyworthtelling.Lockdown;

namespace Hardcover.Tests.Lockdown;

/// <summary>
/// What the read-only Admin screen says Hardcover read (plan §5.4): counts and the Admin delay in words, never a
/// package, a site or an account id, so the owner can see the data arrived before the transfer.
/// </summary>
public class LockdownSummaryTests
{
    [Fact]
    public void ItCountsWhatTheFileHolds()
    {
        var snapshot = new LockdownSnapshot
        {
            UnlockDelay = TimeSpan.FromHours(6),
            ApprovedApps = ["com.example.a", "com.example.b"],
            SuspendedApps = ["com.example.c"],
            SignInSites = ["signin.example.com"],
            ResetProtectionAccounts = [],
            PlayRatings = JsonDocument.Parse(
                """{"com.example.a":{"Rating":1,"VersionCode":3,"CheckedAt":"2026-12-20T09:00:00+00:00","Outcome":0}}""").RootElement,
        };

        Assert.Equal(
            "2 approved apps, 1 suspended app, 1 sign-in site, 0 reset-protection accounts, ratings for 1 app. Admin mode waits 6 hours.",
            LockdownSummary.Words(snapshot));
    }

    [Fact]
    public void AnUnsetDelayIsTheDefault()
    {
        Assert.EndsWith("Admin mode waits 6 hours.", LockdownSummary.Words(new LockdownSnapshot()));
    }

    [Fact]
    public void ItNamesNothing()
    {
        var words = LockdownSummary.Words(new LockdownSnapshot
        {
            ApprovedApps = ["com.example.private"],
            SignInSites = ["bank.example.com"],
            ResetProtectionAccounts = ["100000000000000000001"],
        });

        Assert.DoesNotContain("example", words, StringComparison.Ordinal);
        Assert.DoesNotContain("1000", words, StringComparison.Ordinal);
    }
}
