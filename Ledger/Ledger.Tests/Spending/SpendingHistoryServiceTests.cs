using Index.Domain.External;
using Index.Domain.Model;
using Index.Domain.Spending;
using Index.Infrastructure.Services;
using Index.Infrastructure.Spending;
using Index.Tests.Support;
using Moq;
using Xunit;

namespace Index.Tests.Spending;

public class SpendingHistoryServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 18, 0, 0, TimeSpan.Zero);
    private const string Passphrase = "correct horse battery staple";

    private readonly Mock<IPlaidClient> plaid = new();
    private readonly InMemoryDriveTextFile file = new();
    private readonly List<DateOnly> askedFrom = [];

    private SpendingHistoryService Create(TestDatabase db, string passphrase = Passphrase, DateTimeOffset? now = null) =>
        new(db, plaid.Object, new FakeClock(now ?? Now), file, () => passphrase);

    private void BankAnswers(params PlaidTransaction[] charges) => plaid
        .Setup(p => p.GetEveryTransactionAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
        .Callback((string _, IReadOnlyList<string> _, DateOnly from, DateOnly _, CancellationToken _) => askedFrom.Add(from))
        .ReturnsAsync(charges);

    private static PlaidTransaction Charge(string id, int month, int day, decimal amount, string merchant, string? primary = null, string? detailed = null) =>
        new(id, "acc-1", new DateTimeOffset(2026, month, day, 0, 0, 0, TimeSpan.Zero), merchant, merchant, (double)amount, "USD", false, null, primary, detailed);

    private static async Task<(Guid Dining, Guid Groceries)> SeedAsync(TestDatabase db)
    {
        await using var context = db.CreateDbContext();
        var bank = new Institution
        {
            Name = "Redwood Bank", AccessToken = "token-redwood", CreatedAtUtc = Now.UtcDateTime.AddDays(-100), RefreshStatus = WorkStatus.Completed,
        };
        context.Institutions.Add(bank);
        context.Accounts.Add(new Account { InstitutionId = bank.Id, AccountId = "acc-1", Name = "Everyday Card", Mask = "0001" });
        var dining = new BudgetCategory { Name = "Dining out" };
        var groceries = new BudgetCategory { Name = "Groceries", SortOrder = 1 };
        context.BudgetCategories.AddRange(dining, groceries);
        await context.SaveChangesAsync();
        return (dining.Id, groceries.Id);
    }

    [Fact]
    public async Task PastChargesGoToTheSealedFile_AndOnlyDailyTotalsStayOnThePhone()
    {
        using var db = new TestDatabase();
        var (dining, _) = await SeedAsync(db);
        BankAnswers(
            Charge("a", 10, 3, 20m, "Invented Kettle", "FOOD_AND_DRINK", "FOOD_AND_DRINK_RESTAURANT"),
            Charge("b", 11, 10, 30m, "Invented Kettle", "FOOD_AND_DRINK", "FOOD_AND_DRINK_RESTAURANT"),
            Charge("c", 11, 28, 40m, "Invented Kettle", "FOOD_AND_DRINK", "FOOD_AND_DRINK_RESTAURANT"),
            Charge("pay", 11, 15, -900m, "Payroll", "INCOME", "INCOME_WAGES"));
        var service = Create(db);

        Assert.Equal(SpendingSyncOutcome.Current, await service.SyncAsync(default));

        Assert.Equal(new DateOnly(2026, 12, 26).AddDays(-730), Assert.Single(askedFrom));
        Assert.DoesNotContain("Invented Kettle", file.Content!, StringComparison.Ordinal);
        await using var context = db.CreateDbContext();
        Assert.Empty(context.Transactions);

        var book = await service.GetBookAsync(default);
        Assert.Equal(["2026-10", "2026-11", "2026-12"], book.Months.Select(m => m.YearMonth));
        Assert.Equal(70m, book.Find("2026-11")!.Total);           // the wages are not spending
        Assert.Equal(30m, book.LastMonthByNow!.Total);            // the 28th hasn't come round yet
        Assert.Equal(dining, Assert.Single(book.Find("2026-10")!.Lines).CategoryId);
        Assert.Equal(["c", "b"], (await service.GetChargesAsync(dining, "2026-11", default))!.Select(c => c.Id));
    }

    [Fact]
    public async Task FilingAMerchantMovesItsEarlierMonths_AndTakingItBackPutsThemBack()
    {
        using var db = new TestDatabase();
        var (dining, groceries) = await SeedAsync(db);
        BankAnswers(Charge("a", 10, 3, 20m, "Invented Market"), Charge("b", 11, 10, 30m, "Invented Market"));
        await using (var context = db.CreateDbContext())
        {
            var october = new BudgetMonth { YearMonth = "2026-10" };
            context.BudgetMonths.Add(october);
            context.BudgetCategoryAmounts.Add(new BudgetCategoryAmount { BudgetMonthId = october.Id, CategoryId = groceries, ActualAmount = 100m });
            await context.SaveChangesAsync();
        }
        var service = Create(db);
        await service.SyncAsync(default);
        Assert.Null(Assert.Single((await service.GetBookAsync(default)).Find("2026-10")!.Lines).CategoryId);
        Assert.Equal((2, 50m), await service.TallyOtherMonthsAsync("invented market", "2026-12", default));

        var budget = new BudgetService(db, new FakeClock(Now), plaid.Object);
        var undo = await budget.RefileMerchantAsync("Invented Market", groceries, default);
        await service.SyncAsync(default);

        Assert.Equal(groceries, Assert.Single((await service.GetBookAsync(default)).Find("2026-10")!.Lines).CategoryId);
        await using (var context = db.CreateDbContext())
        {
            Assert.Equal(120m, context.BudgetCategoryAmounts.Single().ActualAmount); // by the difference, not replaced
        }

        await budget.RevertRecategorizeAsync(undo, default);
        await service.SyncAsync(default);
        Assert.Null(Assert.Single((await service.GetBookAsync(default)).Find("2026-10")!.Lines).CategoryId);
        await using (var context = db.CreateDbContext())
        {
            Assert.Equal(100m, context.BudgetCategoryAmounts.Single().ActualAmount);
        }
        Assert.Single(askedFrom); // refiling asks no bank anything
    }

    [Fact]
    public async Task AMonthStillOnThePhoneIsNotMovedTwice()
    {
        using var db = new TestDatabase();
        var (_, groceries) = await SeedAsync(db);
        BankAnswers(Charge("b", 11, 10, 30m, "Invented Market"));
        await using (var context = db.CreateDbContext())
        {
            var month = new BudgetMonth { YearMonth = "2026-11" };
            context.BudgetMonths.Add(month);
            context.BudgetCategoryAmounts.Add(new BudgetCategoryAmount { BudgetMonthId = month.Id, CategoryId = groceries });
            context.Transactions.Add(new Transaction
            {
                AccountId = context.Accounts.Single().Id, PlaidTransactionId = "b", MerchantName = "Invented Market", Amount = 30m,
                Date = new DateTimeOffset(2026, 11, 10, 0, 0, 0, TimeSpan.Zero),
            });
            await context.SaveChangesAsync();
        }
        var service = Create(db);
        await service.SyncAsync(default);
        await new BudgetService(db, new FakeClock(Now), plaid.Object).RefileMerchantAsync("Invented Market", groceries, default);
        await service.SyncAsync(default);

        await using var verify = db.CreateDbContext();
        Assert.Equal(30m, verify.BudgetCategoryAmounts.Single().ActualAmount);
    }

    [Fact]
    public async Task AFileThatWontOpenIsNeverWrittenOver_AndThePastChargesSaySo()
    {
        using var db = new TestDatabase();
        await SeedAsync(db);
        BankAnswers(Charge("a", 10, 3, 20m, "Invented Market"));
        await Create(db).SyncAsync(default);
        var before = file.Content;

        var stranger = Create(db, "another passphrase");
        Assert.Equal(SpendingSyncOutcome.Locked, await stranger.SyncAsync(default));
        Assert.Equal(before, file.Content);
        Assert.Null(await stranger.GetChargesAsync(null, "2026-10", default));
        Assert.Equal(20m, (await stranger.GetBookAsync(default)).Find("2026-10")!.Total); // the totals stay on the phone

        Assert.Equal(SpendingSyncOutcome.NeedsPassphrase, await Create(db, "").SyncAsync(default));
    }

    [Fact]
    public async Task ABankThatFailsIsAskedAgain_AndOneReadTodayIsNot()
    {
        using var db = new TestDatabase();
        await SeedAsync(db);
        plaid.Setup(p => p.GetEveryTransactionAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("down"));
        Assert.Equal(SpendingSyncOutcome.TryAgain, await Create(db).SyncAsync(default));
        Assert.Null(file.Content);

        BankAnswers(Charge("a", 10, 3, 20m, "Invented Market"));
        Assert.Equal(SpendingSyncOutcome.Current, await Create(db).SyncAsync(default));
        await Create(db, now: Now.AddHours(3)).SyncAsync(default);
        Assert.Single(askedFrom);
        await Create(db, now: Now.AddDays(1)).SyncAsync(default);
        Assert.Equal(new DateOnly(2026, 12, 26).AddDays(-45), askedFrom[1]); // read whole already, so only the overlap
    }

    [Fact]
    public async Task ARenamedCategoryKeepsItsPastMonths()
    {
        using var db = new TestDatabase();
        var (dining, _) = await SeedAsync(db);
        BankAnswers(Charge("a", 10, 3, 20m, "Invented Kettle", "FOOD_AND_DRINK", "FOOD_AND_DRINK_RESTAURANT"));
        await new BudgetService(db, new FakeClock(Now), plaid.Object).RenameCategoryAsync(dining, "Eating out", default);
        var service = Create(db);
        await service.SyncAsync(default);

        var line = Assert.Single((await service.GetBookAsync(default)).Find("2026-10")!.Lines);
        Assert.Equal((dining, "Eating out"), (line.CategoryId, line.Name));
    }
}
