using Index.Domain.Model;
using Xunit;

namespace Index.Tests.Snowball;

/// <summary>
/// Phase 2, release 1, "The snowball tells the truth": every loan has a real weekly payment, and no
/// payoff date quietly falls back to the anchor. Invented figures only.
/// </summary>
public class SnowballTruthTests
{
    private static readonly DateOnly Friday = new(2027, 3, 19);

    // ---- the weekly payment: only ever the owner's own figure ----

    [Fact]
    public void AWeeklyMinimumEnteredForTheAccountIsTheWeeklyPayment()
    {
        Assert.Equal(85m, SnowballPayments.Weekly(new Account { WeeklyMinimum = 85m, NextPaymentAmount = 400m, PaymentCadence = PaymentCadence.Month }));
    }

    [Fact]
    public void AStatementsPaymentAlone_IsNoWeeklyPayment_TheOwnerMustTypeOne()
    {
        // Owner's ruling: no figure is guessed from the statement; the page asks for one instead.
        Assert.Null(SnowballPayments.Weekly(new Account { NextPaymentAmount = 260m, PaymentCadence = PaymentCadence.Month }));
        Assert.Null(SnowballPayments.Weekly(new Account { NextPaymentAmount = 45m, PaymentCadence = PaymentCadence.Week }));
    }

    // ---- the dog-ear while a loan has no weekly payment ----

    [Fact]
    public void EveryLoanWithAWeeklyPayment_RaisesNoNotice()
    {
        Assert.Null(SnowballNotices.WeeklyMissing([]));
    }

    [Fact]
    public void OneLoanWithout_IsNamed()
    {
        var notice = SnowballNotices.WeeklyMissing(["Meridian Card"]);

        Assert.NotNull(notice);
        Assert.Equal("Meridian Card needs a weekly payment", notice!.Headline);
        Assert.Equal("Type it under Weekly payments. No date is worked out without it.", notice.Detail);
        Assert.Equal(NoticeSeverity.Caution, notice.Severity);
    }

    [Fact]
    public void SeveralLoansWithout_AreCounted()
    {
        var notice = SnowballNotices.WeeklyMissing(["Meridian Card", "Harbor Auto Finance"]);

        Assert.Equal("2 loans need a weekly payment", notice!.Headline);
    }

    // ---- the engine: a date is a real date or no date ----

    [Fact]
    public void APaymentThatCannotOutrunTheInterest_NeverClears_AndNeitherDoesAnythingAfterIt()
    {
        // 5,000 at 26.5% accrues about 25 a week; 20 a week never clears it.
        var rows = SnowballEngine.Calculate(
        [
            new SnowballLoanInput("Meridian Card", 5000m, 0.265m, 20m),
            new SnowballLoanInput("Harbor Auto Finance", 9000m, 0.069m, 140m),
        ], 0m, Friday);

        Assert.True(rows[0].NeverClears);
        Assert.True(rows[1].NeverClears);
    }

    [Fact]
    public void ANoPaymentLoanWithABalance_NeverClears()
    {
        var rows = SnowballEngine.Calculate([new SnowballLoanInput("Bluebird Visa", 1200m, 0.2150m, 0m)], 0m, Friday);

        Assert.True(Assert.Single(rows).NeverClears);
    }

    [Fact]
    public void ALoanItsOwnPaymentsClearBeforeItsTurn_IsDatedTheWeekTheyClearIt_AndTheDatesAfterItHold()
    {
        // The focus takes 20 weeks. The second loan's own 100 a week, at the sheet's payment × (1 − APR),
        // is 96.50 a week off its 500 balance: cleared in 6 weeks, long before its turn would come.
        var rows = SnowballEngine.Calculate(
        [
            new SnowballLoanInput("Skyline Miles", 1900m, 0.10m, 100m),
            new SnowballLoanInput("Lakeside Credit Union", 500m, 0.035m, 100m),
            new SnowballLoanInput("Cobblestone Finance", 3000m, 0.0745m, 50m),
        ], 0m, Friday);

        Assert.False(rows[1].NeverClears);
        Assert.Equal(0, rows[1].WeeksToPayoff);
        Assert.Equal(Friday.AddDays(7 * 6), rows[1].PayoffDate);
        // The dates never run backwards past the focus's own.
        Assert.True(rows[2].PayoffDate > rows[0].PayoffDate);
        Assert.Equal(rows[0].PayoffDate.AddDays(7 * rows[2].WeeksToPayoff), rows[2].PayoffDate);
    }

    [Fact]
    public void AnOrdinaryPlanHasNoLoanThatNeverClears()
    {
        var rows = SnowballEngine.Calculate(
        [
            new SnowballLoanInput("Meridian Card", 7412.36m, 0.2650m, 90m),
            new SnowballLoanInput("Skyline Miles", 11238.90m, 0.2450m, 80m),
        ], 0m, Friday);

        Assert.All(rows, r => Assert.False(r.NeverClears));
    }

    // ---- a paid-off loan's date is the week its history reached zero ----

    [Fact]
    public void APaidOffLoan_IsDatedTheFirstWeekOfItsLastRunOfZeros()
    {
        var paidOff = SnowballHistoryWeeks.PaidOffOn(
        [
            new SnowballHistoryPoint(new DateOnly(2026, 5, 1), 300m),
            new SnowballHistoryPoint(new DateOnly(2026, 5, 8), 150m),
            new SnowballHistoryPoint(new DateOnly(2026, 5, 15), 0m),
            new SnowballHistoryPoint(new DateOnly(2026, 5, 22), 0m),
        ]);

        Assert.Equal(new DateOnly(2026, 5, 15), paidOff);
    }

    [Fact]
    public void APaidOffLoanWithNoRecordOfABalance_HasNoDate()
    {
        Assert.Null(SnowballHistoryWeeks.PaidOffOn([new SnowballHistoryPoint(new DateOnly(2026, 5, 15), 0m)]));
        Assert.Null(SnowballHistoryWeeks.PaidOffOn([]));
    }

    [Fact]
    public void ALoanStillOwingHasNoPaidOffDate()
    {
        Assert.Null(SnowballHistoryWeeks.PaidOffOn(
        [
            new SnowballHistoryPoint(new DateOnly(2026, 5, 1), 0m),
            new SnowballHistoryPoint(new DateOnly(2026, 5, 8), 150m),
        ]));
    }

    // ---- weeks nobody recorded take the sheet's own arithmetic ----

    [Fact]
    public void OneMissedWeek_IsTheAverageOfTheWeeksEitherSide_AsTheSheetFilledIt()
    {
        var filled = SnowballHistoryWeeks.Between(new DateOnly(2026, 9, 25), 1000m, new DateOnly(2026, 10, 9), 900m);

        var week = Assert.Single(filled);
        Assert.Equal(new DateOnly(2026, 10, 2), week.WeekOf);
        Assert.Equal(950m, week.Balance);
    }

    [Fact]
    public void SeveralMissedWeeks_StepEvenlyBetweenTheWeeksEitherSide_ToTheCent()
    {
        var filled = SnowballHistoryWeeks.Between(new DateOnly(2026, 9, 25), 1000m, new DateOnly(2026, 10, 23), 900m);

        Assert.Equal(
            [new DateOnly(2026, 10, 2), new DateOnly(2026, 10, 9), new DateOnly(2026, 10, 16)],
            filled.Select(w => w.WeekOf));
        Assert.Equal([975m, 950m, 925m], filled.Select(w => w.Balance));
    }

    [Fact]
    public void ALongGap_IsFilledWholly_SoTheWholeHistoryJoinsUp()
    {
        var last = new DateOnly(2025, 1, 3);
        var filled = SnowballHistoryWeeks.Between(last, 10400m, last.AddDays(7 * 104), 0m);

        Assert.Equal(103, filled.Count);
        Assert.Equal(100m, filled[^1].Balance);
    }

    [Fact]
    public void NextWeek_HasNothingMissing()
    {
        Assert.Empty(SnowballHistoryWeeks.Between(new DateOnly(2026, 9, 25), 1000m, new DateOnly(2026, 10, 2), 990m));
    }
}
