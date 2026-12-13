using Storyworthtelling.Time;

namespace Index.Domain.Model;

/// <summary>
/// Snowball's dog-ear (Phase 2, release 1): while a loan in the plan has no weekly payment typed, the fold
/// says so and stays until one is (owner's ruling: no figure is guessed from the statement). Pure and
/// recomputed from the plan each render, as <see cref="BudgetNotices"/> is.
/// </summary>
public static class SnowballNotices
{
    public static AccountNotice? WeeklyMissing(IReadOnlyList<string> loanNames)
    {
        if (loanNames.Count == 0)
        {
            return null;
        }
        var headline = loanNames.Count == 1
            ? $"{loanNames[0]} needs a weekly payment"
            : $"{Quantities.Count(loanNames.Count, "loan")} need a weekly payment";
        return new AccountNotice(
            headline,
            "Type it under Weekly payments. No date is worked out without it.",
            NoticeSeverity.Caution,
            ActionLabel: null);
    }
}
