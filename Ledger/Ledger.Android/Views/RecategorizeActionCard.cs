using Microsoft.Maui.Controls.Shapes;
using Index.Domain.Design;
using Index.Domain.Spending;
using Storyworthtelling.Maui;

namespace Index.Android.Views;

/// <summary>One row's worth of what the recategorize card needs to know about a category.</summary>
public sealed record RecategorizeCategoryOption(Guid CategoryId, string Name, bool IsCurrent);

/// <summary>
/// The card that files a merchant under a category (mockup 7, frame 2; board 5): the merchant and its charges, every
/// active category with the current one said in words, a new one, and what picking means, before any tap.
/// </summary>
public static class RecategorizeActionCard
{
    // Past this the list scrolls inside the card rather than running off the page.
    private const double ListMaxDp = 400;

    public static View Build(
        string title,
        string subtitle,
        IReadOnlyList<RecategorizeCategoryOption> categories,
        Action<Guid> onPick,
        Action onNewCategory,
        Action onDismiss)
    {
        var list = new VerticalStackLayout();
        foreach (var category in categories)
        {
            list.Children.Add(BuildRow(
                category.IsCurrent ? $"{category.Name} · current" : category.Name, category.IsCurrent, null,
                () => { onDismiss(); onPick(category.CategoryId); }));
        }
        list.Children.Add(BuildRow(
            SpendingWords.NewCategory, strong: false, PaperResources.Colour("ActionText"), () => { onDismiss(); onNewCategory(); }));

        var rows = new VerticalStackLayout
        {
            Children =
            {
                BuildHeader(title, subtitle),
                new ScrollView { Content = list, MaximumHeightRequest = ListMaxDp },
                new Label
                {
                    Text = SpendingWords.EarlierMoveToo,
                    Style = PaperResources.Token<Style>("SecondaryLabel"),
                    Padding = new Thickness(16, 12, 16, 16),
                },
            },
        };

        var card = new Border
        {
            BackgroundColor = PaperResources.Colour("PaperBright"),
            Stroke = PaperResources.Colour("Hairline"),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(Storyworthtelling.Maui.DesignTokens.Shape.RadiusCard) },
            WidthRequest = 300,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            Content = rows,
        };

        var scrim = new Grid
        {
            // Paper does not go dark (§5): the same PaperDeep haze every action card sits over.
            BackgroundColor = PaperResources.Colour("PaperDeep").WithAlpha((float)MaterialTokens.HazeAlpha),
            Children = { card },
        };
        var dismissTap = new TapGestureRecognizer();
        dismissTap.Tapped += (_, _) => onDismiss();
        scrim.GestureRecognizers.Add(dismissTap);

        return scrim;
    }

    private static View BuildHeader(string summary, string subtitle) => new VerticalStackLayout
    {
        Padding = new Thickness(16, 16, 16, 12),
        Children =
        {
            new Label { Text = summary, Style = PaperResources.Token<Style>("HeadingLabel") },
            new Label { Text = subtitle, Style = PaperResources.Token<Style>("SecondaryLabel") },
        },
    };

    private static View BuildRow(string text, bool strong, Color? ink, Action onTap)
    {
        // The current category says so in words, not with a glyph (audit W11).
        var name = new Label
        {
            Text = text,
            Style = PaperResources.Token<Style>("CardRowTitle"),
            FontFamily = strong ? "SansSemibold" : "Sans",
        };
        if (ink is not null)
        {
            name.TextColor = ink;
        }
        var row = new Grid { Padding = new Thickness(16, 12), Children = { name } };

        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => onTap();
        row.GestureRecognizers.Add(tap);

        return new VerticalStackLayout
        {
            Children =
            {
                new BoxView { HeightRequest = 1, Color = PaperResources.Colour("PaperDeep") },
                row,
            },
        };
    }
}
