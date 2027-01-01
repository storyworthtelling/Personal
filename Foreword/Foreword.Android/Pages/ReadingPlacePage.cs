using System.Globalization;
using Codex.Domain.Books;
using Foreword.Domain.Reading;
using Foreword.Infrastructure.Reading;
using Storyworthtelling.Maui;
using Storyworthtelling.Maui.Views;
using static Foreword.Android.Pages.ReadingParts;

namespace Foreword.Android.Pages;

/// <summary>The chapter the owner's own reading goes on from (the approved board 9). The old place comes back from the dog-ear.</summary>
public sealed class ReadingPlacePage : BinderPage
{
    private const int Across = 3;
    private const string DayOne = "Day one";
    private const string DayTwo = "Day two";

    private readonly OwnReadings own = IPlatformApplication.Current!.Services.GetRequiredService<OwnReadings>();
    private readonly List<(Grid Cell, Label Name)> books = [];
    private readonly Grid chapters = new() { ColumnSpacing = DesignTokens.Space.X1, RowSpacing = DesignTokens.Space.X1 };
    private readonly PaperSegmented day;
    private readonly ScrollView shelf;
    private readonly Button start;
    private readonly Grid startWith;
    private int book;
    private int chapter;

    /// <param name="moved">Told the state before, so the page underneath can offer it back.</param>
    public ReadingPlacePage(Action<OwnReadingState>? moved = null)
    {
        var here = own.State.Place;
        (book, chapter) = here is null ? (0, 0) : (here.Book, here.Chapter);
        day = new PaperSegmented([DayOne, DayTwo], here?.Day == 2 ? DayTwo : DayOne);

        var list = new VerticalStackLayout();
        for (var i = 0; i < BibleCanon.Books.Count; i++)
        {
            var at = i;
            var cell = Cell(BibleCanon.Books[i].Name, TextAlignment.Start, () => Open(at));
            books.Add(cell);
            list.Add(cell.Cell);
        }

        shelf = new ScrollView { Content = list };
        var grid = new Grid
        {
            Padding = PaperResources.Token<Thickness>("ScreenPadding"),
            RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto)],
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star)],
            ColumnSpacing = DesignTokens.Space.X4,
            RowSpacing = DesignTokens.Space.X3,
        };
        void Put(View view, int row, int column, int span = 1)
        {
            Grid.SetRow((BindableObject)view, row);
            Grid.SetColumn((BindableObject)view, column);
            Grid.SetColumnSpan((BindableObject)view, span);
            grid.Add(view);
        }

        for (var i = 0; i < Across; i++)
        {
            chapters.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        }

        Put(Words("Tomorrow starts here", "StatusLine"), 0, 0, 2);
        Put(shelf, 1, 0);
        Put(new ScrollView { Content = chapters }, 1, 1);
        startWith = Row("Start with", "", day);
        Put(startWith, 2, 0, 2);
        Content = grid;
        Wrap(ForewordArea.Today, "Change my place");

        start = Act("Start from here", "", async () =>
        {
            var before = own.State;
            var place = new ReadingPlace(book, chapter, day.Value == DayTwo && !Translates ? 2 : 1);
            if (place != before.Place || before.Off)
            {
                own.Change(state => state.At(place) with { Off = false, Printed = null });
                moved?.Invoke(before);
            }

            await Navigation.PopAsync();
        });
        SetBar(Act("Cancel", "SecondaryButton", async () => await Navigation.PopAsync()), start);
        Paint();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        Dispatcher.Dispatch(async () => await shelf.ScrollToAsync(books[book].Cell, ScrollToPosition.Center, animated: true));
    }

    private void Open(int picked)
    {
        if (picked != book)
        {
            // A book of one chapter needs no second tap.
            (book, chapter) = (picked, BibleCanon.Books[picked].Verses.Count == 1 ? 1 : 0);
        }

        Paint();
    }

    private void Paint()
    {
        for (var i = 0; i < books.Count; i++)
        {
            Mark(books[i], i == book);
        }

        chapters.Clear();
        chapters.RowDefinitions.Clear();
        for (var number = 1; number <= BibleCanon.Books[book].Verses.Count; number++)
        {
            var at = number;
            var cell = Cell(number.ToString(CultureInfo.InvariantCulture), TextAlignment.Center, () =>
            {
                chapter = at;
                Paint();
            });
            Mark(cell, number == chapter);
            if ((number - 1) % Across == 0)
            {
                chapters.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            }

            Grid.SetRow((BindableObject)cell.Cell, (number - 1) / Across);
            Grid.SetColumn((BindableObject)cell.Cell, (number - 1) % Across);
            chapters.Add(cell.Cell);
        }

        start.IsEnabled = chapter > 0;
        startWith.IsVisible = !Translates;
    }

    // A chapter to translate takes as long as it takes, so it has no days.
    private bool Translates => own.State.At(new ReadingPlace(book, 1)).Translating;

    private static (Grid Cell, Label Name) Cell(string text, TextAlignment align, Action picked)
    {
        var name = Words(text, "CardRowTitle");
        name.HorizontalTextAlignment = align;
        name.VerticalOptions = LayoutOptions.Center;
        var cell = new Grid { MinimumHeightRequest = DesignTokens.Shape.TouchTargetDp, Padding = new Thickness(DesignTokens.Space.X2, 0), Children = { name } };
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => picked();
        cell.GestureRecognizers.Add(tap);
        return (cell, name);
    }

    private static void Mark((Grid Cell, Label Name) cell, bool on)
    {
        PaperMaterials.Highlight(cell.Cell, PaperResources.Colour("ActionMark"), on);
        cell.Name.FontFamily = on ? "SansSemibold" : "Sans";
        SemanticProperties.SetDescription(cell.Cell, on ? cell.Name.Text + ", chosen" : cell.Name.Text);
    }
}
