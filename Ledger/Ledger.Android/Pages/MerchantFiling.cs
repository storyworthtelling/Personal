using Index.Android.Views;
using Index.Domain.Model;
using Index.Domain.Spending;
using Index.Infrastructure.Services;
using Index.Infrastructure.Spending;
using Storyworthtelling.Maui.Views;

namespace Index.Android.Pages;

/// <summary>What a tap on a charge or a merchant opens the card for: one merchant's charges in the month on the page.</summary>
public sealed record MerchantToFile(string Merchant, string YearMonth, int Charges, decimal Amount, Guid? CurrentCategoryId);

/// <summary>
/// Filing a merchant under a category (board 5), one flow for Budget's note and the two spending pages: the card, a new
/// category if none fits, the move, and the way back. Earlier months follow once the sealed file has been read again.
/// </summary>
public sealed class MerchantFiling(BudgetService budget, SpendingHistoryService history)
{
    // The count of earlier charges is worth a moment's wait, never a long one.
    private static readonly TimeSpan TallyPatience = TimeSpan.FromSeconds(1.5);

    /// <param name="moved">Draws the page again; called at once and again when earlier months have moved.</param>
    /// <param name="offerUndo">Lays the way back in the page's dog-ear.</param>
    public async Task AskAsync(ICardHost host, MerchantToFile charge, Func<Task> moved, Action<string, Action> offerUndo)
    {
        var categories = await budget.GetActiveCategoriesAsync(CancellationToken.None);
        var running = charge.YearMonth == BudgetPeriod.YearMonthOf(DateOnly.FromDateTime(DateTime.Today));
        var lines = new List<string>
        {
            SpendingWords.MerchantTally(running ? "this month" : $"in {BudgetPeriod.DisplayMonthName(charge.YearMonth)}", charge.Charges, charge.Amount),
        };
        if (await OtherMonthsAsync(charge) is { Count: > 0 } others)
        {
            lines.Add(SpendingWords.MerchantTally(running ? "in earlier months" : "in other months", others.Count, others.Amount));
        }

        host.ShowCard(RecategorizeActionCard.Build(
            charge.Merchant, string.Join("\n", lines),
            categories.Select(c => new RecategorizeCategoryOption(c.Id, c.Name, c.Id == charge.CurrentCategoryId)).ToList(),
            onPick: id => _ = FileAsync(charge.Merchant, id, categories.First(c => c.Id == id).Name, moved, offerUndo),
            onNewCategory: () => _ = NewCategoryAsync(host, charge.Merchant, categories, moved, offerUndo),
            onDismiss: host.HideCard));
    }

    private async Task<(int Count, decimal Amount)?> OtherMonthsAsync(MerchantToFile charge)
    {
        var tally = Task.Run(() => history.TallyOtherMonthsAsync(charge.Merchant, charge.YearMonth, CancellationToken.None));
        return await Task.WhenAny(tally, Task.Delay(TallyPatience)) == tally && tally.IsCompletedSuccessfully ? tally.Result : null;
    }

    private async Task NewCategoryAsync(
        ICardHost host, string merchant, IReadOnlyList<BudgetCategory> categories, Func<Task> moved, Action<string, Action> offerUndo)
    {
        var name = await PaperCards.AskText(host, SpendingWords.NewCategory, merchant, "Name", null, "Add", text =>
            text.Length == 0 ? "A category needs a name."
            : categories.Any(c => string.Equals(c.Name, text, StringComparison.OrdinalIgnoreCase)) ? "There is already a category called that."
            : null);
        if (name is null)
        {
            return;
        }

        var category = await budget.AddCategoryAsync(name, CancellationToken.None);
        var yearMonth = BudgetPeriod.YearMonthOf(DateOnly.FromDateTime(DateTime.Today));
        if (await budget.FindMonthAsync(yearMonth, CancellationToken.None) is { } month)
        {
            await budget.EnsureCategoryAmountsAsync(month.Id, SettingsStore.BudgetTrackingOnly, CancellationToken.None);
        }
        await FileAsync(merchant, category.Id, category.Name, moved, offerUndo);
    }

    private async Task FileAsync(string merchant, Guid categoryId, string name, Func<Task> moved, Action<string, Action> offerUndo)
    {
        var undo = await budget.RefileMerchantAsync(merchant, categoryId, CancellationToken.None);
        await moved();
        offerUndo($"Moved to {name}", () => _ = TakeBackAsync(undo, moved));
        await EarlierMonthsAsync(moved);
    }

    private async Task TakeBackAsync(RecategorizeUndoState undo, Func<Task> moved)
    {
        await budget.RevertRecategorizeAsync(undo, CancellationToken.None);
        await moved();
        await EarlierMonthsAsync(moved);
    }

    private async Task EarlierMonthsAsync(Func<Task> moved)
    {
        // Off the UI thread: opening the sealed file derives a key, which is slow on purpose.
        await Task.Run(() => history.SyncAsync(CancellationToken.None));
        await moved();
    }
}
