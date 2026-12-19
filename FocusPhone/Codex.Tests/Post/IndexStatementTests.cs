using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// Phase 2, release 1: a statement goes to Index and files itself once Index has placed it. Index keeps balances,
/// not bills (owner's ruling, Dec 2026), so only mail with a balance in it crosses; an amount due rides along when
/// the same mail says one. The sender's name is required, since Index matches an account by it.
/// </summary>
public class IndexStatementTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ABillWithNoBalanceStaysInTheMailbox()
    {
        var facts = new MoneyFacts(AmountDue: 75m, DueOn: new DateOnly(2026, 12, 28), Balance: null, AsOf: null);

        Assert.Null(IndexHandoff.StatementFor(MailClass.Bill, facts, "Evergreen Home Lending"));
        Assert.Null(IndexHandoff.StatementFor(MailClass.Transactional, facts, "Evergreen Home Lending"));
    }

    [Fact]
    public void ABillThatStatesABalanceCrossesWithItsAmountDue()
    {
        var facts = new MoneyFacts(75m, new DateOnly(2026, 12, 28), Balance: 2500m, AsOf: new DateOnly(2026, 12, 1));

        var statement = IndexHandoff.StatementFor(MailClass.Bill, facts, "Evergreen Home Lending");

        Assert.Equal(new IndexStatement("Evergreen Home Lending", 2500m, new DateOnly(2026, 12, 1), 75m, new DateOnly(2026, 12, 28)), statement);
    }

    [Fact]
    public void AStatementWithABalanceCrossesToo()
    {
        var facts = new MoneyFacts(null, null, Balance: 2500m, AsOf: new DateOnly(2026, 12, 1));

        var statement = IndexHandoff.StatementFor(MailClass.Transactional, facts, "Evergreen Home Lending");

        Assert.Equal(2500m, statement!.Balance);
        Assert.Equal(new DateOnly(2026, 12, 1), statement.AsOf);
    }

    [Theory]
    [InlineData(MailClass.Human)]
    [InlineData(MailClass.Newsletter)]
    [InlineData(MailClass.Marketing)]
    public void OnlyBillsAndStatementsCross(MailClass kind)
    {
        var facts = new MoneyFacts(75m, null, 2500m, null);

        Assert.Null(IndexHandoff.StatementFor(kind, facts, "Evergreen Home Lending"));
    }

    [Fact]
    public void MailWithNoMoneyInItStaysInTheMailbox()
    {
        Assert.Null(IndexHandoff.StatementFor(MailClass.Bill, new MoneyFacts(null, null, null, null), "Evergreen Home Lending"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void WithNoSenderNameIndexCouldNotPlaceItSoItStays(string? sender)
    {
        Assert.Null(IndexHandoff.StatementFor(MailClass.Bill, new MoneyFacts(null, null, 2500m, null), sender));
    }

    [Fact]
    public void TheExtrasCarryOnlyWhatTheMailSaid_AsExactText()
    {
        var extras = IndexHandoff.Extras(new IndexStatement("Evergreen Home Lending", null, null, 75.10m, new DateOnly(2026, 12, 28)));

        Assert.Equal("75.10", extras[IndexHandoff.AmountDueExtra]);
        Assert.Equal("2026-12-28", extras[IndexHandoff.DueOnExtra]);
        Assert.Equal("Evergreen Home Lending", extras[IndexHandoff.SenderExtra]);
        Assert.False(extras.ContainsKey(IndexHandoff.BalanceExtra));
        Assert.False(extras.ContainsKey(IndexHandoff.AsOfExtra));
    }

    [Fact]
    public void ABalanceAndABillTravelTogether()
    {
        var extras = IndexHandoff.Extras(new IndexStatement("Evergreen Home Lending", 2500m, new DateOnly(2026, 12, 1), 75m, null));

        Assert.Equal("2500.00", extras[IndexHandoff.BalanceExtra]);
        Assert.Equal("2026-12-01", extras[IndexHandoff.AsOfExtra]);
        Assert.Equal("75.00", extras[IndexHandoff.AmountDueExtra]);
        Assert.False(extras.ContainsKey(IndexHandoff.DueOnExtra));
    }

    [Fact]
    public void KeptIsAnAnswerNoReceiverGivesByDefault()
    {
        Assert.Equal(-1, IndexHandoff.Kept);
    }

    [Fact]
    public void NotReachingIndexIsSaidOnlyAfterADayAndAsStatements()
    {
        Assert.Null(IndexHandoff.Notice(null, Now));
        Assert.Null(IndexHandoff.Notice(Now.AddHours(-23), Now));

        var notice = IndexHandoff.Notice(Now.AddDays(-1).AddMinutes(-1), Now);

        Assert.Equal("Statements aren’t reaching Index.", notice!.Value.Title);
        Assert.DoesNotContain("Rolodex", notice.Value.Detail, StringComparison.Ordinal);
    }
}
