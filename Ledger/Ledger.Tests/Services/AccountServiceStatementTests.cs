using Microsoft.EntityFrameworkCore;
using Index.Domain.Model;
using Index.Domain.Time;
using Index.Infrastructure.Services;
using Index.Tests.Support;
using Xunit;

namespace Index.Tests.Services;

/// <summary>
/// Phase 2, release 1: a bill or statement from Post. The balance goes where a balance receipt always went, and a
/// bill's amount due and due date become the account's next payment. Placed means Post may file the mail.
/// </summary>
public class AccountServiceStatementTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    private static async Task<(TestDatabase Db, AccountService Service, Guid Id)> CarLoanAsync()
    {
        var db = new TestDatabase();
        var service = new AccountService(db, new FakeClock(Now));
        var account = await service.AddManualAccountAsync(
            "Car loan", "Evergreen Home Lending", AccountKind.Loan, 12_345.67m,
            apr: null, payment: null, cadence: null, nextDueUtc: null, default);
        return (db, service, account.Id);
    }

    private static async Task<Account> LoadAsync(TestDatabase db, Guid id)
    {
        await using var context = db.CreateDbContext();
        return await context.Accounts.AsNoTracking().SingleAsync(a => a.Id == id);
    }

    [Fact]
    public async Task ABillBecomesTheAccountsNextPayment_AndLeavesTheBalanceAlone()
    {
        var (db, service, id) = await CarLoanAsync();
        using var owned = db;

        var placed = await service.ReceiveStatementAsync("Evergreen Home Lending", null, null, 75.10m, new DateOnly(2026, 12, 28), default);

        Assert.Equal(new StatementPlacement("Car loan", Balance: null), placed);
        var stored = await LoadAsync(db, id);
        Assert.Equal(75.10m, stored.NextPaymentAmount);
        Assert.Equal(new DateOnly(2026, 12, 28), CalendarDate.Of(stored.NextPaymentDueDate!.Value));
        Assert.Equal(12_345.67m, stored.CurrentBalance);
        Assert.Equal(BalanceSource.ByHand, stored.BalanceSource);
    }

    [Fact]
    public async Task AnAmountDueWithNoDateKeepsTheDueDateItHad()
    {
        var (db, service, id) = await CarLoanAsync();
        using var owned = db;
        await service.ReceiveStatementAsync("Evergreen Home Lending", null, null, 75m, new DateOnly(2026, 12, 28), default);

        await service.ReceiveStatementAsync("Evergreen Home Lending", null, null, 80m, null, default);

        var stored = await LoadAsync(db, id);
        Assert.Equal(80m, stored.NextPaymentAmount);
        Assert.Equal(new DateOnly(2026, 12, 28), CalendarDate.Of(stored.NextPaymentDueDate!.Value));
    }

    [Fact]
    public async Task AStatementWithBothSaysWhatTheBalanceWasAndIs()
    {
        var (db, service, id) = await CarLoanAsync();
        using var owned = db;

        var placed = await service.ReceiveStatementAsync("Evergreen Home Lending", 11_000m, new DateOnly(2026, 12, 1), 75m, null, default);

        Assert.Equal(new StatementPlacement("Car loan", new BalanceReceipt("Car loan", 12_345.67m, 11_000m)), placed);
        var stored = await LoadAsync(db, id);
        Assert.Equal(BalanceSource.Post, stored.BalanceSource);
        Assert.Equal(75m, stored.NextPaymentAmount);
    }

    [Fact]
    public async Task ASenderNoAccountMatchesIsNotPlaced()
    {
        var (db, service, _) = await CarLoanAsync();
        using var owned = db;

        Assert.Null(await service.ReceiveStatementAsync("Nobody Bank", null, null, 75m, null, default));
    }

    [Fact]
    public async Task NothingToPlaceIsNotPlaced()
    {
        var (db, service, _) = await CarLoanAsync();
        using var owned = db;

        Assert.Null(await service.ReceiveStatementAsync("Evergreen Home Lending", null, null, null, null, default));
    }
}
