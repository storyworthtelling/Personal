using Index.Domain.Model;
using Index.Domain.Spending;
using Xunit;

namespace Index.Tests.Spending;

public class SpendingViewTests
{
    private static readonly Guid Groceries = Guid.NewGuid();
    private static readonly Guid Dining = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 12, 26);

    private static SpendingMonth Month(string ym, decimal groceries, decimal dining, decimal none = 0m) =>
        new(ym, [new(Groceries, "Groceries", groceries), new(Dining, "Dining out", dining), new(null, "Uncategorized", none)]);

    private static SpendingBook Book(params SpendingMonth[] months) => new(Today, months, Month("2026-11", 500m, 120m, 70m));

    [Fact]
    public void ARunningMonthIsSetAgainstLastMonthByTheSameDay_NotTheWholeOfIt()
    {
        var view = SpendingView.Build(Book(Month("2026-11", 600m, 140m, 80m), Month("2026-12", 440m, 212m, 107m)));

        Assert.True(view.IsRunning);
        Assert.Equal(759m, view.Total);
        Assert.Equal(690m, view.PreviousTotal);
        Assert.Equal(690m, view.PreviousByNow);
        Assert.Equal(["Dining out", "Groceries", "Uncategorized"], view.Rows.Select(r => r.Name)); // 92 more, 60 less, then always last
        Assert.Equal("$69 more than by this day in November", SpendingWords.Headline(view.YearMonth, true, view.Total, view.PreviousTotal));
    }

    [Fact]
    public void AFinishedMonthIsSetAgainstTheWholeMonthBefore()
    {
        var view = SpendingView.Build(
            Book(Month("2026-10", 590m, 160m), Month("2026-11", 600m, 140m), Month("2026-12", 440m, 212m)), "2026-11");

        Assert.False(view.IsRunning);
        Assert.Null(view.PreviousByNow);
        Assert.Equal(750m, view.PreviousTotal);
        Assert.Equal("$10 less than October", SpendingWords.Headline(view.YearMonth, false, view.Total, view.PreviousTotal));
    }

    [Fact]
    public void AMonthNobodyMeasuredIsEmptyNeverZero_AndSaysWhy()
    {
        var book = Book(Month("2026-10", 590m, 160m), Month("2026-11", 600m, 140m), Month("2026-12", 440m, 212m));
        var view = SpendingView.Build(book, "2026-07"); // an empty bar can't be picked

        Assert.Equal("2026-12", view.YearMonth);
        Assert.Equal([null, null, null, 750m, 740m, 652m], view.Bars.Select(b => b.Total));
        Assert.Equal("Your banks shared spending from October on. Earlier months stay empty.", SpendingWords.HistoryNote(book, view.Bars));
    }

    [Fact]
    public void WithNothingToCompareThereIsNoHeadlineAndTheBiggestSpendLeads()
    {
        var view = SpendingView.Build(new SpendingBook(Today, [Month("2026-12", 440m, 512m)], null));

        Assert.Null(SpendingWords.Headline(view.YearMonth, true, view.Total, view.PreviousTotal));
        Assert.Equal(["Dining out", "Groceries"], view.Rows.Select(r => r.Name));
        Assert.All(view.Rows, r => Assert.Null(r.Previous));
    }

    [Fact]
    public void ABankThatStartsLaterIsNamed()
    {
        var months = SpendingView.Window("2026-12", 6).Select(m => Month(m, 1m, 1m)).ToArray();
        var book = Book(months) with { LateBanks = [new("Redwood Bank", "2026-09")] };

        Assert.Equal("Redwood Bank is counted from September on.", SpendingWords.HistoryNote(book, SpendingView.Build(book).Bars));
    }

    [Fact]
    public void AUsualMonthLeavesOutTheRunningOne_AndNeedsThree()
    {
        var three = Book(Month("2026-09", 0m, 150m), Month("2026-10", 0m, 160m), Month("2026-11", 0m, 140m), Month("2026-12", 0m, 900m));
        var year = CategoryYear.Build(three, Dining);

        Assert.Equal(12, year.Bars.Count);
        Assert.Equal(150m, year.Usual);
        Assert.Equal("The dashed line is a usual month, $150: the average of the 3 before.", SpendingWords.Usual(year));
        Assert.Null(CategoryYear.Build(Book(Month("2026-11", 0m, 140m), Month("2026-12", 0m, 9m)), Dining).Usual);
    }

    [Theory]
    [InlineData(1, "February by the 1st")]
    [InlineData(22, "February by the 22nd")]
    [InlineData(31, "February by the 28th")]
    public void TheKeyNamesADayTheEarlierMonthHas(int day, string expected) =>
        Assert.Equal(expected, SpendingWords.PreviousKey("2026-03", true, new DateOnly(2026, 3, day)));

    [Fact]
    public void MerchantsLeadWithTheBiggestChange_AndUnreadableIsNotNone()
    {
        SpendingCharge C(string merchant, decimal amount) => new("i", Today, merchant, amount, "Card", false);
        var changes = MerchantChange.Between([C("Kettle", 60m), C("KETTLE", 36m), C("Coffee", 5m)], [C("Kettle", 38m), C("Coffee", 40m)]);

        Assert.Equal(("Kettle", 96m, 2, 58m), (changes[0].Merchant, changes[0].Amount, changes[0].Visits, changes[0].Change));
        Assert.Equal("2 visits, 1 by November 26", SpendingWords.Visits(changes[0], "2026-12", true, Today));
        Assert.Equal("1 visit", SpendingWords.Visits(MerchantChange.Between([C("Kettle", 1m)], null)[0], "2026-12", true, Today));
        Assert.Equal("1 visit, none in October", SpendingWords.Visits(MerchantChange.Between([C("Kettle", 1m)], [])[0], "2026-11", false, Today));
    }
}
