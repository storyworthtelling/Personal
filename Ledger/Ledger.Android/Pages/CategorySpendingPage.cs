using Index.Android.Views;
using Index.Domain.Design;
using Index.Domain.Model;
using Index.Domain.Spending;
using Index.Infrastructure.Spending;
using Storyworthtelling.Maui;
using SharedMaterials = Storyworthtelling.Paper.MaterialTokens;

namespace Index.Android.Pages;

/// <summary>
/// One category's year and the merchants behind its change (board 3); for Uncategorized, the merchants waiting for a
/// category (board 4). A tap on a charge, or on a waiting merchant, opens the card that files it (board 5).
/// </summary>
public sealed class CategorySpendingPage : LedgerBinderPage
{
    private readonly SpendingHistoryService history;
    private readonly MerchantFiling filing;
    private readonly Guid? categoryId;
    private readonly ContentView body = new();
    private string yearMonth;
    private bool allCharges;

    public CategorySpendingPage(SpendingHistoryService history, MerchantFiling filing, Guid? categoryId, string name, string yearMonth)
    {
        this.history = history;
        this.filing = filing;
        this.categoryId = categoryId;
        this.yearMonth = yearMonth;

        Content = new ScrollView { Content = body };
        Wrap(LedgerArea.Budget, name);
    }

    protected override bool PaperBehindHeader => true;

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await DrawAsync();
    }

    private async Task DrawAsync()
    {
        var book = await history.GetBookAsync(CancellationToken.None);
        var column = new VerticalStackLayout
        {
            Spacing = PlanSpacing.CardGapDp,
            Padding = new Thickness(PlanSpacing.WellLeftDp, 0, PlanSpacing.WellRightDp, 24),
            Children = { BackToBudget() },
        };

        // Off the UI thread: an older month's charges are in the sealed file, whose key is slow to derive.
        var asked = yearMonth;
        var charges = await Task.Run(() => history.GetChargesAsync(categoryId, asked, CancellationToken.None));
        if (categoryId is null)
        {
            Waiting(column, book, charges);
        }
        else
        {
            await YearAsync(column, book, charges);
        }

        if (asked == yearMonth)
        {
            body.Content = column;
        }
    }

    private View BackToBudget()
    {
        var back = new Label
        {
            Text = "‹ Budget",
            FontFamily = "SansSemibold",
            FontSize = PaperResources.Token<double>("LabelSize"),
            TextColor = PaperResources.Colour("InkSoft"),
            MinimumHeightRequest = Storyworthtelling.Maui.DesignTokens.Shape.TouchTargetDp,
            VerticalTextAlignment = TextAlignment.Center,
        };
        SemanticProperties.SetDescription(back, "Back to Budget");
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => _ = Navigation.PopAsync();
        back.GestureRecognizers.Add(tap);
        return back;
    }

    // ---- board 3: a category's year ----

    private async Task YearAsync(VerticalStackLayout column, SpendingBook book, IReadOnlyList<SpendingCharge>? charges)
    {
        var running = yearMonth == book.CurrentYearMonth;
        var previousMonth = BudgetPeriod.PreviousYearMonth(yearMonth);
        var before = running ? book.LastMonthByNow : book.Find(previousMonth);
        decimal Of(SpendingMonth? month) => month?.Lines.Where(l => l.CategoryId == categoryId).Sum(l => l.Amount) ?? 0m;
        var total = Of(book.Find(yearMonth));

        column.Children.Add(SpendingMonthsView.Headline(
            SpendingWords.Month(yearMonth, running), total,
            SpendingWords.Headline(yearMonth, running, total, before is null ? null : Of(before))));

        var year = CategoryYear.Build(book, categoryId);
        var chart = new SpendingBarsChart(year.Bars, yearMonth, usual: year.Usual, shortLabels: true);
        chart.MonthPicked += month =>
        {
            yearMonth = month;
            allCharges = false;
            _ = DrawAsync();
        };
        column.Children.Add(chart);
        if (year.Usual is not null)
        {
            column.Children.Add(SpendingMonthsView.Caption(SpendingWords.Usual(year)));
        }
        if (SpendingWords.HistoryNote(book, year.Bars) is { } note)
        {
            column.Children.Add(SpendingMonthsView.Caption(note));
        }

        if (charges is null)
        {
            column.Children.Add(Unreadable());
            return;
        }
        if (charges.Count == 0)
        {
            return;
        }

        IReadOnlyList<SpendingCharge>? earlier = null;
        if (before is not null)
        {
            earlier = await Task.Run(() => history.GetChargesAsync(categoryId, previousMonth, CancellationToken.None));
            if (running)
            {
                earlier = earlier?.Where(c => c.Date.Day <= book.AsOf.Day).ToList();
            }
        }
        column.Children.Add(WhereItWent(charges, earlier, running, book.AsOf));
    }

    private View WhereItWent(
        IReadOnlyList<SpendingCharge> charges, IReadOnlyList<SpendingCharge>? earlier, bool running, DateOnly asOf)
    {
        var note = new VerticalStackLayout
        {
            Children =
            {
                new Label { Text = SpendingWords.WhereItWent, Style = PaperResources.Token<Style>("FieldLabel"), TextColor = PaperResources.Colour("InkSoft") },
            },
        };

        if (allCharges)
        {
            foreach (var charge in charges)
            {
                var pending = charge.Pending ? " · pending" : string.Empty;
                note.Children.Add(Line(
                    charge.Merchant, $"{CalendarDay(charge.Date)}{pending} · {charge.AccountName}", charge.Amount, null,
                    () => File(charge.Merchant, charges)));
                note.Children.Add(Hairline());
            }
        }
        else
        {
            foreach (var merchant in MerchantChange.Between(charges, earlier))
            {
                note.Children.Add(Line(
                    merchant.Merchant, SpendingWords.Visits(merchant, yearMonth, running, asOf), merchant.Amount,
                    merchant.Previous is { } previous ? SpendingWords.Change(merchant.Amount, previous) : null, tapped: null));
                note.Children.Add(Hairline());
            }

            var all = new Label
            {
                Text = SpendingWords.AllCharges(charges.Count),
                FontFamily = "SansSemibold",
                FontSize = PaperResources.Token<double>("SecondarySize"),
                TextColor = PaperResources.Colour("InkSoft"),
                MinimumHeightRequest = Storyworthtelling.Maui.DesignTokens.Shape.TouchTargetDp,
                VerticalTextAlignment = TextAlignment.Center,
            };
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) =>
            {
                allCharges = true;
                _ = DrawAsync();
            };
            all.GestureRecognizers.Add(tap);
            note.Children.Add(all);
        }

        return PlanPostIt.Place(PostItView.BuildManual(bankPrimaryColorHex: null, note), PlanSpacing.CardGapDp);
    }

    // ---- board 4: merchants with no category yet ----

    private void Waiting(VerticalStackLayout column, SpendingBook book, IReadOnlyList<SpendingCharge>? charges)
    {
        var running = yearMonth == book.CurrentYearMonth;
        var total = book.Find(yearMonth)?.Lines.Where(l => l.CategoryId is null).Sum(l => l.Amount) ?? 0m;
        var merchants = UnsortedMerchant.From(charges ?? []);
        column.Children.Add(SpendingMonthsView.Headline(
            SpendingWords.Month(yearMonth, running), total, charges is null ? null : SpendingWords.UnsortedCount(merchants.Count)));
        if (charges is null)
        {
            column.Children.Add(Unreadable());
            return;
        }
        if (merchants.Count == 0)
        {
            return;
        }

        var rows = new VerticalStackLayout();
        foreach (var merchant in merchants)
        {
            if (rows.Children.Count > 0)
            {
                rows.Children.Add(SpendingMonthsView.Rule(SharedMaterials.CardBodyRuleHex));
            }
            rows.Children.Add(Line(
                merchant.Merchant, SpendingWords.Unsorted(merchant), merchant.Amount, null, () => File(merchant.Merchant, charges), opens: true));
        }
        column.Children.Add(SpendingMonthsView.Card(rows));
        column.Children.Add(SpendingMonthsView.Caption(SpendingWords.SortOnce));
    }

    private void File(string merchant, IReadOnlyList<SpendingCharge> charges)
    {
        var same = charges.Where(c => string.Equals(c.Merchant, merchant, StringComparison.OrdinalIgnoreCase)).ToList();
        _ = filing.AskAsync(
            this, new MerchantToFile(merchant, yearMonth, same.Count, same.Sum(c => c.Amount), categoryId), DrawAsync, OfferUndo);
    }

    private static string CalendarDay(DateOnly date) => Index.Domain.Time.CalendarDate.Short(Index.Domain.Time.CalendarDate.ToStored(date));

    private static View Unreadable() => new Label { Text = SpendingWords.ChargesUnreadable, Style = PaperResources.Token<Style>("SecondaryLabel") };

    private static View Hairline() => new BoxView
    {
        HeightRequest = Storyworthtelling.Maui.DesignTokens.Shape.HairlineDp,
        Color = PaperResources.Colour("Hairline"),
    };

    private static View Line(string title, string under, decimal amount, string? change, Action? tapped, bool opens = false)
    {
        var words = new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = title, FontFamily = "SansSemibold", FontSize = PaperResources.Token<double>("SecondarySize") },
                new Label { Text = under, Style = PaperResources.Token<Style>("SecondaryLabel"), TextColor = PaperResources.Colour("InkSoft") },
            },
        };
        var figures = new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label
                {
                    Text = PlanMoney.Balance(amount), FontFamily = "Mono", FontSize = PaperResources.Token<double>("SecondarySize"),
                    HorizontalTextAlignment = TextAlignment.End,
                },
            },
        };
        if (change is not null)
        {
            figures.Children.Add(new Label
            {
                Text = change, Style = PaperResources.Token<Style>("SecondaryLabel"), TextColor = PaperResources.Colour("InkSoft"),
                HorizontalTextAlignment = TextAlignment.End,
            });
        }

        var row = new Grid
        {
            ColumnSpacing = 8,
            Padding = new Thickness(0, 4),
            MinimumHeightRequest = Storyworthtelling.Maui.DesignTokens.Shape.TouchTargetDp,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto) },
        };
        row.Add(words, 0);
        row.Add(figures, 1);
        if (opens)
        {
            row.Add(SpendingMonthsView.OpensMark(), 2);
        }
        if (tapped is not null)
        {
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => tapped();
            row.GestureRecognizers.Add(tap);
        }
        return row;
    }
}
