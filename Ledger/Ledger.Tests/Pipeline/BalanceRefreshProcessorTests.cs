using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Index.Domain.External;
using Index.Domain.Model;
using Index.Infrastructure.Configuration;
using Index.Infrastructure.Pipeline;
using Index.Tests.Support;
using Index.Tests.Voice;
using Storyworthtelling.Pipeline;

namespace Index.Tests.Pipeline;

// The refresh step the worker drains. State lives entirely in SQLite so a refresh resumes across
// wakeups; these tests pin the due-selection, upsert, liabilities, and failure/backoff behavior.
public class BalanceRefreshProcessorTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 18, 12, 0, 0, TimeSpan.Zero);

    private static BalanceRefreshProcessor Create(
        TestDatabase db, IPlaidClient plaid, FakeClock clock, int maxAttempts = 5,
        ILogger<BalanceRefreshProcessor>? logger = null) =>
        new(db, plaid, clock,
            Options.Create(new RefreshOptions
            {
                RefreshIntervalHours = 24,
                MaxAttempts = maxAttempts,
                BaseDelaySeconds = 30,
                MaxDelaySeconds = 3600
            }),
            logger ?? NullLogger<BalanceRefreshProcessor>.Instance);

    private static Guid SeedInstitution(
        TestDatabase db, WorkStatus status = WorkStatus.Pending, DateTimeOffset? nextAttempt = null)
    {
        using var context = db.CreateDbContext();
        var institution = new Institution
        {
            ItemId = "item-1",
            AccessToken = "access-1",
            Name = "Cedar Hollow",
            RefreshStatus = status,
            NextAttemptAtUtc = nextAttempt,
            CreatedAtUtc = Now
        };
        context.Institutions.Add(institution);
        context.SaveChanges();
        return institution.Id;
    }

    private static PlaidAccount Depository(string id) =>
        new(id, "Checking", "Gold Checking", "1234", "depository", "checking", "USD", 110.0m, 100.0m, null);

    private static PlaidAccount Credit(string id) =>
        new(id, "Rewards Card", null, "5678", "credit", "credit card", "USD", -500.0m, null, 1000.0m);

    [Fact]
    public async Task DueInstitution_WritesBalances_MarksCompleted_SchedulesNextDay()
    {
        using var db = new TestDatabase();
        var id = SeedInstitution(db);
        var clock = new FakeClock(Now);

        var plaid = new Mock<IPlaidClient>();
        plaid.Setup(p => p.GetBalancesAsync("access-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { Depository("acc1") });

        var result = await Create(db, plaid.Object, clock).ProcessNextAsync(CancellationToken.None);

        Assert.Equal(ProcessOutcome.DidWork, result.Outcome);

        using var context = db.CreateDbContext();
        var institution = context.Institutions.Include(i => i.Accounts).Single(i => i.Id == id);
        Assert.Equal(WorkStatus.Completed, institution.RefreshStatus);
        Assert.Equal(0, institution.Attempts);
        Assert.Null(institution.LastError);
        Assert.Equal(Now, institution.LastRefreshedUtc);
        Assert.Equal(Now.AddHours(24), institution.NextAttemptAtUtc);

        var account = Assert.Single(institution.Accounts);
        Assert.Equal("acc1", account.AccountId);
        Assert.Equal(AccountKind.Depository, account.Kind);
        Assert.Equal(110.0m, account.CurrentBalance);
        Assert.Equal(Now, account.BalanceAsOfUtc);

        // A depository-only Item needs no Liabilities call.
        plaid.Verify(p => p.GetLiabilitiesAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // The refresh log is uploaded, and it named the household's bank on every line. A bank is a short form of its own
    // row's id there, whatever became of the refresh.
    [Theory]
    [InlineData("refreshed")]
    [InlineData("offline")]
    [InlineData("throttled")]
    [InlineData("failed")]
    [InlineData("given up")]
    [InlineData("released")]
    [InlineData("already released")]
    [InlineData("release failed")]
    public async Task TheLogNeverNamesTheBank(string outcome)
    {
        using var db = new TestDatabase();
        var id = SeedInstitution(db);
        if (outcome.Contains("release", StringComparison.Ordinal))
        {
            using var context = db.CreateDbContext();
            context.PendingPlaidReleases.Add(new PendingPlaidRelease
            {
                Id = id, ItemId = "item-9", AccessToken = "access-9", InstitutionName = "Cedar Hollow", NextAttemptAtUtc = Now,
            });
            context.SaveChanges();
        }

        var plaid = new Mock<IPlaidClient>();
        var balances = plaid.Setup(p => p.GetBalancesAsync("access-1", It.IsAny<CancellationToken>()));
        var release = plaid.Setup(p => p.RemoveItemAsync("access-9", It.IsAny<CancellationToken>()));
        switch (outcome)
        {
            case "offline":
                balances.ThrowsAsync(new HttpRequestException("no host", new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.HostNotFound)));
                break;
            case "throttled":
                balances.ThrowsAsync(new RateLimitException("slow down", null));
                break;
            case "failed" or "given up":
                balances.ThrowsAsync(new InvalidOperationException("broken"));
                break;
            case "already released":
                release.ThrowsAsync(new InvalidOperationException("ITEM_NOT_FOUND"));
                break;
            case "release failed":
                release.ThrowsAsync(new InvalidOperationException("broken"));
                break;
            default:
                balances.ReturnsAsync(new[] { Depository("acc1") });
                break;
        }

        // Asking for its colour fails too, which is a line of its own after a refresh that worked.
        plaid.Setup(p => p.GetItemInstitutionIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("broken"));
        var log = new CapturingLogger<BalanceRefreshProcessor>();

        await Create(db, plaid.Object, new FakeClock(Now), outcome == "given up" ? 1 : 5, log).ProcessNextAsync(CancellationToken.None);

        Assert.NotEmpty(log.Entries);
        Assert.DoesNotContain(log.Entries, entry => entry.Contains("Cedar Hollow", StringComparison.Ordinal));
        Assert.Contains(log.Entries, entry => entry.Contains(id.ToString("N")[..8], StringComparison.Ordinal));
    }

    // Orphan audit §33, D149: "balances refresh every time Index opens". The open asks for every bank, so a
    // bank refreshed this morning (not due for a day) and one that failed are both refreshed, not skipped.
    [Fact]
    public async Task RefreshNow_MarksEveryBankDue_SoANotYetDueBankIsRefreshed()
    {
        using var db = new TestDatabase();
        var id = SeedInstitution(db, WorkStatus.Completed, Now.AddHours(20));
        var clock = new FakeClock(Now);
        var plaid = new Mock<IPlaidClient>();
        plaid.Setup(p => p.GetBalancesAsync("access-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { Depository("acc1") });
        var processor = Create(db, plaid.Object, clock);

        Assert.Equal(ProcessOutcome.Idle, (await processor.ProcessNextAsync(CancellationToken.None)).Outcome);

        await new Index.Infrastructure.Services.AccountService(db, clock).MarkAllDueAsync(CancellationToken.None);
        var result = await processor.ProcessNextAsync(CancellationToken.None);

        Assert.Equal(ProcessOutcome.DidWork, result.Outcome);
        Assert.Equal(id, result.SubjectId);
    }

    [Fact]
    public async Task CreditAccounts_FetchLiabilities_AndMergeDetail()
    {
        using var db = new TestDatabase();
        var id = SeedInstitution(db);
        var clock = new FakeClock(Now);
        var due = new DateTimeOffset(2026, 8, 15, 0, 0, 0, TimeSpan.Zero);

        var plaid = new Mock<IPlaidClient>();
        plaid.Setup(p => p.GetBalancesAsync("access-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { Credit("card1") });
        plaid.Setup(p => p.GetLiabilitiesAsync("access-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { new PlaidLiability("card1", 500.25m, due, 25.0m, 19.99m) });

        await Create(db, plaid.Object, clock).ProcessNextAsync(CancellationToken.None);

        using var context = db.CreateDbContext();
        var account = context.Accounts.Single(a => a.InstitutionId == id);
        Assert.Equal(AccountKind.Credit, account.Kind);
        Assert.Equal(500.25m, account.LastStatementBalance);
        Assert.Equal(25.0m, account.NextPaymentAmount);
        Assert.Equal(19.99m, account.Apr);
        Assert.Equal(due, account.NextPaymentDueDate);
        plaid.Verify(p => p.GetLiabilitiesAsync("access-1", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ExistingAccount_IsUpdatedInPlace_NotDuplicated()
    {
        using var db = new TestDatabase();
        var id = SeedInstitution(db);
        var clock = new FakeClock(Now);

        var plaid = new Mock<IPlaidClient>();
        plaid.Setup(p => p.GetBalancesAsync("access-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { Depository("acc1") });
        var processor = Create(db, plaid.Object, clock);

        await processor.ProcessNextAsync(CancellationToken.None);
        // Make it due again and refresh a second time with a changed balance.
        using (var ctx = db.CreateDbContext())
        {
            var inst = ctx.Institutions.Single(i => i.Id == id);
            inst.NextAttemptAtUtc = null;
            inst.RefreshStatus = WorkStatus.Pending;
            ctx.SaveChanges();
        }
        plaid.Setup(p => p.GetBalancesAsync("access-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[]
            {
                new PlaidAccount("acc1", "Checking", "Gold Checking", "1234", "depository", "checking", "USD", 222.0m, 200.0m, null)
            });
        await processor.ProcessNextAsync(CancellationToken.None);

        using var context = db.CreateDbContext();
        var account = Assert.Single(context.Accounts.Where(a => a.InstitutionId == id));
        Assert.Equal(222.0m, account.CurrentBalance);
    }

    [Fact]
    public async Task RateLimited_MarksNeedsRetry_WithBackoff_WithoutFailing()
    {
        using var db = new TestDatabase();
        var id = SeedInstitution(db);
        var clock = new FakeClock(Now);

        var plaid = new Mock<IPlaidClient>();
        plaid.Setup(p => p.GetBalancesAsync("access-1", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new RateLimitException("throttled"));

        var result = await Create(db, plaid.Object, clock).ProcessNextAsync(CancellationToken.None);

        Assert.Equal(ProcessOutcome.DidWork, result.Outcome);
        using var context = db.CreateDbContext();
        var institution = context.Institutions.Single(i => i.Id == id);
        Assert.Equal(WorkStatus.NeedsRetry, institution.RefreshStatus);
        Assert.NotNull(institution.NextAttemptAtUtc);
        Assert.True(institution.NextAttemptAtUtc > Now);
    }

    [Fact]
    public async Task HardError_ReachingMaxAttempts_MarksFailed()
    {
        using var db = new TestDatabase();
        var id = SeedInstitution(db);
        var clock = new FakeClock(Now);

        var plaid = new Mock<IPlaidClient>();
        plaid.Setup(p => p.GetBalancesAsync("access-1", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("boom"));

        await Create(db, plaid.Object, clock, maxAttempts: 1).ProcessNextAsync(CancellationToken.None);

        using var context = db.CreateDbContext();
        var institution = context.Institutions.Single(i => i.Id == id);
        Assert.Equal(WorkStatus.Failed, institution.RefreshStatus);
        // Error-handling §5: a Failed bank used to be left alone until the owner tapped Refresh now.
        Assert.Equal(Now.AddHours(BalanceRefreshProcessor.FailedRetryHours), institution.NextAttemptAtUtc);
        Assert.Equal("boom", institution.LastError);
    }

    // Error-handling §5: a connection drop of about eight minutes (DNS failing, a captive portal while
    // "connected") spent all five attempts and marked the bank Failed. Offline is not the bank failing.
    [Fact]
    public async Task Offline_SpendsNoAttempt_AndWaitsFlat()
    {
        using var db = new TestDatabase();
        var id = SeedInstitution(db);
        var clock = new FakeClock(Now);
        var plaid = new Mock<IPlaidClient>();
        plaid.Setup(p => p.GetBalancesAsync("access-1", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("Connection failure",
                new IOException("Unable to resolve host \"production.plaid.com\": No address associated with hostname")));

        for (var i = 0; i < 10; i++)
        {
            await Create(db, plaid.Object, clock, maxAttempts: 1).ProcessNextAsync(CancellationToken.None);
            clock.Advance(TimeSpan.FromMinutes(BalanceRefreshProcessor.OfflineRetryMinutes));
        }

        using var context = db.CreateDbContext();
        var institution = context.Institutions.Single(i => i.Id == id);
        Assert.Equal(WorkStatus.NeedsRetry, institution.RefreshStatus);
        Assert.Equal(0, institution.Attempts);
    }

    [Fact]
    public async Task AFailedBank_IsTriedAgainOnceItsDayIsUp_AndComesBack()
    {
        using var db = new TestDatabase();
        var id = SeedInstitution(db, WorkStatus.Failed, Now.AddHours(-1));
        var clock = new FakeClock(Now);
        var plaid = new Mock<IPlaidClient>();
        plaid.Setup(p => p.GetBalancesAsync("access-1", It.IsAny<CancellationToken>())).ReturnsAsync([Depository("a1")]);

        var result = await Create(db, plaid.Object, clock).ProcessNextAsync(CancellationToken.None);

        using var context = db.CreateDbContext();
        Assert.Equal(ProcessOutcome.DidWork, result.Outcome);
        Assert.Equal(WorkStatus.Completed, context.Institutions.Single(i => i.Id == id).RefreshStatus);
    }

    [Fact]
    public async Task NotYetDue_ReturnsWaiting_ForSoonestInstitution()
    {
        using var db = new TestDatabase();
        SeedInstitution(db, WorkStatus.Completed, Now.AddHours(1));
        var clock = new FakeClock(Now);

        var plaid = new Mock<IPlaidClient>();
        var result = await Create(db, plaid.Object, clock).ProcessNextAsync(CancellationToken.None);

        Assert.Equal(ProcessOutcome.Waiting, result.Outcome);
        Assert.Equal(TimeSpan.FromHours(1), result.Wait);
        plaid.Verify(p => p.GetBalancesAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task NoInstitutions_ReturnsIdle()
    {
        using var db = new TestDatabase();
        var clock = new FakeClock(Now);
        var plaid = new Mock<IPlaidClient>();

        var result = await Create(db, plaid.Object, clock).ProcessNextAsync(CancellationToken.None);

        Assert.Equal(ProcessOutcome.Idle, result.Outcome);
    }

    [Fact]
    public async Task FailedInstitution_IsSkipped_UntilItsDayIsUp()
    {
        using var db = new TestDatabase();
        SeedInstitution(db, WorkStatus.Failed, Now.AddHours(5));
        var clock = new FakeClock(Now);
        var plaid = new Mock<IPlaidClient>();

        var result = await Create(db, plaid.Object, clock).ProcessNextAsync(CancellationToken.None);

        // Its day is the schedule, not a backoff: the cycle is done, and the daily run (or opening Index) tries it.
        Assert.Equal(ProcessOutcome.Idle, result.Outcome);
        plaid.Verify(p => p.GetBalancesAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // Log loop, week of 2026-12-20: once every bank had refreshed, the next was due a day away, and that wait came back
    // as Waiting, which the runner calls RateLimited. Every cycle of the week ended RateLimited and asked WorkManager to
    // retry, and the household snapshot (published only on a completed cycle) was never published.
    [Fact]
    public async Task EveryBankRefreshedEndsTheCycleRatherThanWaitingADay()
    {
        using var db = new TestDatabase();
        SeedInstitution(db, WorkStatus.Completed, Now.AddHours(23));
        SeedInstitution(db, WorkStatus.Completed, Now.AddHours(22));
        var clock = new FakeClock(Now);
        var plaid = new Mock<IPlaidClient>();

        var result = await Create(db, plaid.Object, clock).ProcessNextAsync(CancellationToken.None);

        Assert.Equal(ProcessOutcome.Idle, result.Outcome);
    }

    [Fact]
    public async Task AFullCycleWithEveryBankRefreshedCompletes()
    {
        using var db = new TestDatabase();
        SeedInstitution(db, WorkStatus.Completed, Now.AddHours(23));
        var clock = new FakeClock(Now);
        var plaid = new Mock<IPlaidClient>();
        var runner = new Storyworthtelling.Pipeline.PipelineRunner(Create(db, plaid.Object, clock));

        var outcome = await runner.RunUntilExhaustedAsync(
            new Storyworthtelling.Pipeline.RunBudget(() => clock.UtcNow, (_, _) => Task.CompletedTask, 100,
                TimeSpan.FromMinutes(9), TimeSpan.FromSeconds(60)),
            CancellationToken.None);

        Assert.Equal(Storyworthtelling.Pipeline.RunResult.Completed, outcome);
    }

    [Fact]
    public async Task ABackoffWithinTheLongestDelayIsStillWaiting()
    {
        using var db = new TestDatabase();
        SeedInstitution(db, WorkStatus.Completed, Now.AddMinutes(15));
        var clock = new FakeClock(Now);
        var plaid = new Mock<IPlaidClient>();

        var result = await Create(db, plaid.Object, clock).ProcessNextAsync(CancellationToken.None);

        Assert.Equal(ProcessOutcome.Waiting, result.Outcome);
        Assert.Equal(TimeSpan.FromMinutes(15), result.Wait);
    }
}
