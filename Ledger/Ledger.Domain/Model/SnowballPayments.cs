namespace Index.Domain.Model;

/// <summary>
/// Phase 2, release 1: what a loan pays each week, which is what the sheet's column D always was — the
/// owner's own figure (<see cref="Account.WeeklyMinimum"/>) and nothing else. The statement's payment is
/// never turned into a weekly one (owner's ruling): a loan without a typed figure has none, and Snowball's
/// dog-ear asks for it (<see cref="SnowballNotices.WeeklyMissing"/>).
/// </summary>
public static class SnowballPayments
{
    public static decimal? Weekly(Account account) => account.WeeklyMinimum;
}
