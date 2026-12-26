using Index.Android.Views;
using Index.Domain.Model;
using Index.Domain.Spending;
using Index.Infrastructure.Spending;
using Storyworthtelling.Folds;
using Storyworthtelling.Maui;
using Storyworthtelling.Maui.Views;

namespace Index.Android.Pages;

/// <summary>
/// Budget's second side, Month on month (Dec 2026, boards 1, 2 and 6). It needs no worksheet, unlike This month (D88).
/// Drawn at once from what the phone holds, then again when the banks and the sealed file have been read. Her phone
/// draws it from the household snapshot and never reads either.
/// </summary>
public partial class BudgetPage
{
    private const string SpendingNoticeKey = "budget:spending-history";

    private readonly SpendingHistoryService history;
    private readonly MerchantFiling filing;
    private readonly PaperSegmented sideSwitch;
    private HouseholdView lastHousehold;
    private string? pickedMonth;
    private bool readingPast;

    private bool OnMonths => sideSwitch.Value == SpendingWords.MonthOnMonthSide;

    private void OnSideChanged(string side)
    {
        SettingsStore.BudgetLastView = side;
        pickedMonth = null;
        _ = ShowSideAsync();
    }

    private Task ShowSideAsync() => OnMonths ? ShowMonthsAsync() : ShowThisMonthAsync();

    // After a merchant is filed: whichever side is showing, from what the phone holds.
    private Task RedrawAsync() => OnMonths ? DrawMonthsAsync() : ReloadRenderOnlyAsync();

    private async Task ShowMonthsAsync()
    {
        if (lastHousehold.IsHers)
        {
            if (lastHousehold.Snapshot?.Budget.Spending is { } summary)
            {
                DrawMonths(summary.ToBook(), status: null, onRow: null);
            }
            else
            {
                bodyHost.Content = new Label
                {
                    Text = SpendingWords.NotInSummaryYet,
                    Style = PaperResources.Token<Style>("EmptyStateLabel"),
                    HorizontalTextAlignment = TextAlignment.Center,
                    Margin = new Thickness(24, 96, 24, 0),
                };
            }
            return;
        }

        if (readingPast)
        {
            await DrawMonthsAsync();
            return; // an earlier visit's read is still running and draws again when it lands
        }

        readingPast = true;
        SpendingSyncOutcome outcome;
        try
        {
            await DrawMonthsAsync();
            if (!refreshInFlight && await budget.FindMonthAsync(CurrentYearMonth, CancellationToken.None) is not null)
            {
                await budget.RefreshTransactionsAsync(CurrentYearMonth, CancellationToken.None);
            }
            // Off the UI thread: opening the sealed file derives a key, which is slow on purpose.
            outcome = await Task.Run(() => history.SyncAsync(CancellationToken.None));
        }
        finally
        {
            readingPast = false;
        }

        dogEarState.SetNotice(SpendingNoticeKey, SpendingWords.Notice(outcome) is { } detail
            ? new DogEarNotice(SpendingWords.NoticeHeadline, detail, DogEarHue.Caution)
            : null);
        dogEar.Refresh();
        await DrawMonthsAsync();
    }

    private async Task DrawMonthsAsync()
    {
        var book = await history.GetBookAsync(CancellationToken.None);
        if (!OnMonths)
        {
            return; // the other side was picked meanwhile
        }
        // Only the first read, which fills in the months, is worth a sentence; later ones change little.
        DrawMonths(book, readingPast && book.LateBanks is null or { Count: 0 } ? SpendingWords.Reading : null, OpenCategory);
    }

    private void DrawMonths(SpendingBook book, string? status, Action<SpendingRow>? onRow)
    {
        var view = SpendingView.Build(book, pickedMonth);
        bodyHost.Content = SpendingMonthsView.Build(
            book, view, status,
            onMonth: month =>
            {
                pickedMonth = month;
                DrawMonths(book, status, onRow);
            },
            onRow);
    }

    private void OpenCategory(SpendingRow row) => _ = Navigation.PushAsync(new CategorySpendingPage(
        history, filing, row.CategoryId, row.Name, pickedMonth ?? CurrentYearMonth));
}
