using System.Globalization;
using Codex.Domain.Books;
using Foreword.Domain.Reading;
using Foreword.Infrastructure.Reading;
using Microsoft.Extensions.Logging;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Maui;
using Storyworthtelling.Maui.Diagnostics;
using Storyworthtelling.Maui.Views;
using Storyworthtelling.Time;
using static Foreword.Android.Pages.ReadingParts;

namespace Foreword.Android.Pages;

/// <summary>
/// What is scanned for one book of the Bible and which day each is read on (the approved boards 10 and 11). Holding a book
/// moves it to the other day, for the whole of that book of the Bible.
/// </summary>
public sealed class CommentariesPage : BinderPage
{
    // The bar's stretches in turn; each row beside it says its own pages.
    private static readonly string[] Fills = ["ActionFill", "ReferenceFill", "ResolvedFill"];

    private readonly OwnReadings own = IPlatformApplication.Current!.Services.GetRequiredService<OwnReadings>();
    private readonly Label status = Words("", "StatusLine");
    private readonly VerticalStackLayout days = new();
    private ReadingPlace place;

    public CommentariesPage(ReadingPlace place)
    {
        this.place = place;
        Content = new ScrollView
        {
            Content = new VerticalStackLayout { Padding = PaperResources.Token<Thickness>("ScreenPadding"), Children = { status, days } },
        };
        Wrap(ForewordArea.Today, BibleCanon.Books[place.Book].Name);
        SetBar(Act("Another book", "SecondaryButton", AnotherAsync), Act("Done", "", async () => await Navigation.PopAsync()));
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await ShowAsync();
    }

    private async Task ShowAsync()
    {
        var asked = place;
        status.Text = "Looking in your Library…";
        try
        {
            var plan = await own.PlanAsync(asked, CancellationToken.None);
            if (asked != place)
            {
                return;
            }

            status.Text = ReadingWords.Status(plan);
            days.Clear();
            ShowDay(plan, 1);
            ShowDay(plan, 2);
            if (ReadingWords.SilentRows(plan) is { Count: > 0 } silent)
            {
                days.Add(Words("Not on this chapter", "GroupLabel"));
                days.Add(Card(silent.Select(row => Row(row.Name, row.About))));
            }

            days.Add(Words(
                $"Page counts are for chapter {asked.Chapter.ToString(CultureInfo.InvariantCulture)}, without your reading plan. Hold a book to move it to the other day. A book that isn’t scanned is left out of the morning, and joins in the day after you scan it.",
                "CardCaption"));
            if (plan.Unplaced.Count > 0)
            {
                days.Add(Words("Which book of the Bible?", "GroupLabel"));
                days.Add(Card(plan.Unplaced.Select(book => Row(book.Title, "Nothing in it says what it’s about", Act("Choose", "QuietButton", () => NameAsync(book))))));
            }
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            MauiLog.Current?.Write("Reading", LogLevel.Warning, "The commentaries couldn’t be looked at", failure);
            status.Text = PlainError.Describe(failure, "Google Drive");
        }
    }

    private void ShowDay(ChapterPlan plan, int day)
    {
        var rows = ReadingWords.Rows(plan, day);
        if (rows.Count == 0)
        {
            return;
        }

        days.Add(Words(day == 1 ? "Day one" : "Day two", "GroupLabel"));
        var stretches = new Grid { HeightRequest = DesignTokens.Space.X2, ColumnSpacing = DesignTokens.Space.X1 };
        foreach (var row in rows.Where(row => row.Pages > 0))
        {
            var stretch = new BoxView { Color = PaperResources.Colour(Fills[stretches.Count % Fills.Length]) };
            Grid.SetColumn((BindableObject)stretch, stretches.Count);
            stretches.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(row.Pages, GridUnitType.Star)));
            stretches.Add(stretch);
        }

        AutomationProperties.SetIsInAccessibleTree(stretches, false);
        var head = Row(Quantities.Count(plan.Pages(day), "page"), "");
        ((VerticalStackLayout)head.Children[0]).Add(stretches);
        ((VerticalStackLayout)head.Children[0]).Spacing = DesignTokens.Space.X2;
        days.Add(Card(rows.Select(row => (View)BookRow(row, day)).Prepend(head)));
    }

    private Grid BookRow(StudyRow row, int day)
    {
        var view = Row(row.Name, row.About);
        if (row.Id is { } id)
        {
            Hold(view, "Move to the other day", () => Move(id, row.Name, day));
        }

        return view;
    }

    private void Move(string id, string name, int from)
    {
        var (book, before) = (place.Book, own.State.Moved);
        own.Change(state => state.Move(book, id, 3 - from));
        OfferUndo($"Moved {name} to {ReadingPlace.DayWords(3 - from)}", () =>
        {
            own.Change(state => state with { Moved = before });
            _ = ShowAsync();
        });
        _ = ShowAsync();
    }

    private async Task AnotherAsync()
    {
        if (await ChooseBookAsync("Another book", null) is { } book)
        {
            // The chapter being read where it is that book, else its first.
            place = own.State.Place is { } here && here.Book == book ? here : new ReadingPlace(book, 1);
            HeaderText = BibleCanon.Books[book].Name;
            days.Clear();
            await ShowAsync();
        }
    }

    private async Task NameAsync(StudyBook book)
    {
        if (await ChooseBookAsync(book.Title, "Which book of the Bible is it about?") is { } about)
        {
            var before = own.State.Named;
            own.Change(state => state.Name(book.Id, [about]));
            OfferUndo($"It’s about {BibleCanon.Books[about].Name}", () =>
            {
                own.Change(state => state with { Named = before });
                _ = ShowAsync();
            });
            await ShowAsync();
        }
    }

    private async Task<int?> ChooseBookAsync(string title, string? under)
    {
        var names = BibleCanon.Books.Select(book => book.Name).ToList();
        return await PaperCards.Choose(this, title, under, names) is { } picked ? names.IndexOf(picked) : null;
    }
}
