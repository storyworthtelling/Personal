using Index.Domain.Design;
using Index.Domain.Model;
using Index.Domain.Spending;
using Microsoft.Maui.Controls.Shapes;
using Storyworthtelling.Maui;
using SharedMaterials = Storyworthtelling.Paper.MaterialTokens;

namespace Index.Android.Views;

/// <summary>Budget's month-on-month side (boards 1, 2 and 6), the same on both phones; hers has nothing to open.</summary>
public static class SpendingMonthsView
{
    public static View Build(
        SpendingBook book, SpendingView view, string? status, Action<string> onMonth, Action<SpendingRow>? onRow)
    {
        var column = new VerticalStackLayout
        {
            Spacing = PlanSpacing.CardGapDp,
            Padding = new Thickness(PlanSpacing.WellLeftDp, 8, PlanSpacing.WellRightDp, 24),
        };
        column.Children.Add(Headline(
            SpendingWords.Month(view.YearMonth, view.IsRunning), view.Total,
            SpendingWords.Headline(view.YearMonth, view.IsRunning, view.Total, view.PreviousTotal)));
        if (status is not null)
        {
            column.Children.Add(new Label { Text = status, Style = PaperResources.Token<Style>("StatusLine") });
        }

        var chart = new SpendingBarsChart(view.Bars, view.YearMonth, view.PreviousByNow);
        chart.MonthPicked += onMonth;
        column.Children.Add(chart);
        if (SpendingWords.HistoryNote(book, view.Bars) is { } note)
        {
            column.Children.Add(Caption(note));
        }

        column.Children.Add(WhatMoved(book, view, onRow));
        return column;
    }

    /// <summary>The month, its total, and how it compares, in words.</summary>
    public static View Headline(string month, decimal total, string? comparison)
    {
        var lines = new VerticalStackLayout
        {
            Children =
            {
                new Label { Text = month, Style = PaperResources.Token<Style>("FieldLabel") },
                new Label { Text = PlanMoney.Balance(total), FontFamily = "Mono", FontSize = PaperResources.Token<double>("TitleSize") },
            },
        };
        if (comparison is not null)
        {
            lines.Children.Add(new Label { Text = comparison, FontSize = PaperResources.Token<double>("SecondarySize") });
        }
        return lines;
    }

    public static Label Caption(string text) => new() { Text = text, Style = PaperResources.Token<Style>("SecondaryLabel") };

    /// <summary>A sheet of index card stock around whatever is written on it.</summary>
    public static View Card(View content) => new Border
    {
        BackgroundColor = Color.FromArgb(SharedMaterials.NoteCardHex),
        Stroke = PaperResources.Colour("Hairline"),
        StrokeThickness = 1,
        StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(IndexCardView.CornerRadiusDp) },
        Padding = new Thickness(12, 8, 12, 4),
        Content = content,
    };

    public static View Rule(string hex) => new BoxView { HeightRequest = 1.5, Color = Color.FromArgb(hex) };

    public static View OpensMark() => new GraphicsView
    {
        Drawable = new ChevronDrawable(CardChevron.Right, PaperResources.Colour("InkMuted")),
        WidthRequest = CardChevron.SizeDp,
        HeightRequest = CardChevron.SizeDp,
        VerticalOptions = LayoutOptions.Center,
        InputTransparent = true,
    };

    private static View WhatMoved(SpendingBook book, SpendingView view, Action<SpendingRow>? onRow)
    {
        var rows = new VerticalStackLayout
        {
            Children =
            {
                new Label { Text = SpendingWords.WhatMoved, Style = PaperResources.Token<Style>("HeadingLabel"), Margin = new Thickness(0, 0, 0, 4) },
                Rule(SharedMaterials.CardHeadRuleHex),
            },
        };
        if (view.Rows.Count == 0)
        {
            rows.Children.Add(new Label { Text = SpendingWords.NothingYet, Style = PaperResources.Token<Style>("SecondaryLabel"), Margin = new Thickness(0, 12) });
            return Card(rows);
        }

        if (view.PreviousTotal is not null)
        {
            rows.Children.Add(Key(
                SpendingWords.Month(view.YearMonth, view.IsRunning), SpendingWords.PreviousKey(view.YearMonth, view.IsRunning, book.AsOf)));
        }

        var most = (double)Math.Max(1m, view.Rows.Max(r => Math.Max(r.Amount, r.Previous ?? 0m)));
        foreach (var row in view.Rows)
        {
            rows.Children.Add(Row(row, most, onRow));
            rows.Children.Add(Rule(SharedMaterials.CardBodyRuleHex));
        }
        return Card(rows);
    }

    private static View Key(string now, string before)
    {
        static View Mark(bool isNow) => new SpendingPairBar(isNow ? 1 : 0, isNow ? null : 1) { WidthRequest = 16, HeightRequest = 16 };
        static Label Words(string text) => new() { Text = text, Style = PaperResources.Token<Style>("SecondaryLabel"), VerticalOptions = LayoutOptions.Center };

        return new Microsoft.Maui.Controls.FlexLayout
        {
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Margin = new Thickness(0, 4, 0, 0),
            Children =
            {
                new HorizontalStackLayout { Spacing = 4, Margin = new Thickness(0, 0, 12, 0), Children = { Mark(true), Words(now) } },
                new HorizontalStackLayout { Spacing = 4, Children = { Mark(false), Words(before) } },
            },
        };
    }

    private static View Row(SpendingRow row, double most, Action<SpendingRow>? onRow)
    {
        var top = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto) },
        };
        top.Add(new Label { Text = row.Name, FontFamily = "SansSemibold", FontSize = PaperResources.Token<double>("SecondarySize"), VerticalOptions = LayoutOptions.Center }, 0);
        top.Add(new Label { Text = PlanMoney.Balance(row.Amount), FontFamily = "Mono", FontSize = PaperResources.Token<double>("SecondarySize"), VerticalOptions = LayoutOptions.Center }, 1);
        if (onRow is not null)
        {
            top.Add(OpensMark(), 2);
        }

        var change = row.Previous is { } previous ? SpendingWords.Change(row.Amount, previous) : null;
        var bottom = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
        };
        bottom.Add(new SpendingPairBar((double)row.Amount / most, row.Previous is { } before ? (double)before / most : null), 0);
        if (change is not null)
        {
            bottom.Add(new Label
            {
                Text = change, Style = PaperResources.Token<Style>("SecondaryLabel"), MinimumWidthRequest = 72,
                HorizontalTextAlignment = TextAlignment.End, VerticalOptions = LayoutOptions.Center,
            }, 1);
        }

        var cell = new VerticalStackLayout
        {
            MinimumHeightRequest = Storyworthtelling.Maui.DesignTokens.Shape.TouchTargetDp,
            Padding = new Thickness(0, 4),
            Children = { top, bottom },
        };
        SemanticProperties.SetDescription(cell, string.Join(", ", new[] { row.Name, PlanMoney.Balance(row.Amount), change }.OfType<string>()));
        if (onRow is not null)
        {
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => onRow(row);
            cell.GestureRecognizers.Add(tap);
        }
        return cell;
    }
}
