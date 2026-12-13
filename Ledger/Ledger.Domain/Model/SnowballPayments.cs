namespace Index.Domain.Model;

/// <summary>
/// Phase 2, release 1: what a loan pays each week, which is what the sheet's column D always was. The
/// owner's own weekly minimum for the account wins (<see cref="Account.WeeklyMinimum"/>). Without one, the
/// statement's next payment is made weekly: a weekly one is taken as it is, and a monthly one, or Plaid's
/// minimum payment (which carries no cadence and is monthly), is spread over the year's weeks
/// (× 12 ÷ 52, to the cent). It used to be taken as a weekly figure whatever it was, so a monthly payment
/// counted four times over and the loans cleared on paper weeks before their turn.
/// </summary>
public static class SnowballPayments
{
    public static decimal? Weekly(decimal? weeklyMinimum, decimal? nextPaymentAmount, PaymentCadence? cadence)
    {
        if (weeklyMinimum is { } entered)
        {
            return entered;
        }
        if (nextPaymentAmount is not { } payment)
        {
            return null;
        }
        return cadence == PaymentCadence.Week
            ? payment
            : Math.Round(payment * 12m / 52m, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>The weekly payment for an account, by <see cref="Weekly(decimal?, decimal?, PaymentCadence?)"/>.</summary>
    public static decimal? Weekly(Account account) =>
        Weekly(account.WeeklyMinimum, account.NextPaymentAmount, account.PaymentCadence);
}
