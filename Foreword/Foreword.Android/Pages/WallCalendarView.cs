using Foreword.Domain.Calendar;
using Microsoft.Maui.Controls.Shapes;
using Storyworthtelling.Maui;

namespace Foreword.Android.Pages;

/// <summary>
/// Today's wall calendar (Phase 2 design, the owner's approved mock-up B): a sheet hung from its
/// spiral, this month's picture above the month, the days gone struck through, today ringed in
/// Foreword's sunrise and a dot on each day with something on the calendar. The picture is the
/// season's, painted with the app, until a month has its own.
/// </summary>
public sealed class WallCalendarView : ContentView
{
    private const double SpiralOverlapDp = 12;
    private const double CellHeightDp = 30;
    private const double RingSizeDp = 28;
    private const double DotSizeDp = 4;
    private const double RingTiltDegrees = -6;

    private readonly Image picture = new() { Aspect = Aspect.AspectFill };
    private readonly Label monthName = new() { Style = PaperResources.Token<Style>("HeadingLabel"), HorizontalTextAlignment = TextAlignment.Center };
    private readonly Grid days = new() { RowSpacing = 0, ColumnSpacing = 0 };
    private string? shownPicture;

    public WallCalendarView()
    {
        for (var column = 0; column < 7; column++)
        {
            days.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        }

        var frame = new Border
        {
            Stroke = PaperResources.Colour("Hairline"),
            StrokeThickness = DesignTokens.Shape.HairlineDp,
            Content = picture,
        };

        var sheet = new Border
        {
            BackgroundColor = PaperResources.Colour("PaperBright"),
            Stroke = PaperResources.Colour("Hairline"),
            StrokeThickness = DesignTokens.Shape.HairlineDp,
            StrokeShape = new Rectangle(),
            Padding = new Thickness(12, 24, 12, 8),
            Margin = new Thickness(0, SpiralOverlapDp * 2, 0, 0),
            Content = new VerticalStackLayout { Spacing = 4, Children = { frame, monthName, days } },
        };

        var spiral = new Image
        {
            Source = Asset("calendar/spiral.webp"), // not copy: an asset path
            Aspect = Aspect.AspectFit,
            VerticalOptions = LayoutOptions.Start,
            HorizontalOptions = LayoutOptions.Fill,
            InputTransparent = true,
        };
        AutomationProperties.SetIsInAccessibleTree(spiral, false);
        AutomationProperties.SetIsInAccessibleTree(picture, false);

        Content = new Grid { Children = { sheet, spiral } };
        SizeChanged += (_, _) => picture.HeightRequest = Width > 0 ? (Width - 24) * 2 / 3 : -1;
    }

    /// <summary>Draws <paramref name="sheet"/> with <paramref name="picturePath"/> (an asset, or a file the month was painted into).</summary>
    public void Show(MonthSheet sheet, string picturePath)
    {
        monthName.Text = sheet.MonthName;
        SemanticProperties.SetDescription(this, sheet.Description);

        if (picturePath != shownPicture)
        {
            picture.Source = System.IO.Path.IsPathRooted(picturePath) ? ImageSource.FromFile(picturePath) : Asset(picturePath);
            shownPicture = picturePath;
        }

        days.Children.Clear();
        days.RowDefinitions.Clear();
        var rows = 1 + (sheet.Cells.Count + 6) / 7;
        for (var row = 0; row < rows; row++)
        {
            days.RowDefinitions.Add(new RowDefinition(CellHeightDp));
        }

        for (var column = 0; column < 7; column++)
        {
            Place(new Label
            {
                Text = MonthSheet.Weekdays[column],
                Style = PaperResources.Token<Style>("FieldLabel"),
                TextColor = PaperResources.Colour("InkSoft"),
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center,
            }, 0, column);
        }

        for (var index = 0; index < sheet.Cells.Count; index++)
        {
            if (sheet.Cells[index] is { } day)
            {
                Place(Day(day), 1 + index / 7, index % 7);
            }
        }

        AutomationProperties.SetIsInAccessibleTree(days, false);
    }

    private void Place(View view, int row, int column)
    {
        days.Children.Add(view);
        Grid.SetRow(view, row);
        Grid.SetColumn(view, column);
    }

    private static View Day(MonthDay day)
    {
        var cell = new Grid();
        if (day.IsToday)
        {
            cell.Children.Add(new Ellipse
            {
                Stroke = ForewordAreas.Identity,
                StrokeThickness = 2,
                WidthRequest = RingSizeDp,
                HeightRequest = RingSizeDp * 0.82,
                Rotation = RingTiltDegrees,
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
            });
        }

        cell.Children.Add(new Label
        {
            Text = day.Day.ToString(System.Globalization.CultureInfo.InvariantCulture),
            FontFamily = day.IsToday ? "SansSemibold" : "Sans",
            FontSize = PaperResources.Token<double>("LabelSize"),
            // A day gone is struck through, and a struck line may take the muted ink.
            TextColor = PaperResources.Colour(day.Gone ? "InkMuted" : "Ink"),
            TextDecorations = day.Gone ? TextDecorations.Strikethrough : TextDecorations.None,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center,
        });

        if (day.Busy)
        {
            cell.Children.Add(new Ellipse
            {
                Fill = PaperResources.Colour("ReferenceMark"),
                WidthRequest = DotSizeDp,
                HeightRequest = DotSizeDp,
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.End,
                Margin = new Thickness(0, 0, 0, 4),
            });
        }

        return cell;
    }

    private static ImageSource Asset(string path) =>
        ImageSource.FromStream(() => global::Android.App.Application.Context.Assets!.Open(path));
}
