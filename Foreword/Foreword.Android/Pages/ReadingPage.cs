using System.Globalization;
using Codex.Domain.Books;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Reading;
using Foreword.Infrastructure.Reading;
using Microsoft.Extensions.Logging;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Maui;
using Storyworthtelling.Maui.Diagnostics;
using Storyworthtelling.Time;
using static Foreword.Android.Pages.ReadingParts;

namespace Foreword.Android.Pages;

/// <summary>
/// Where the owner is in their own reading and what comes next (the approved board 8). Nothing here is dated or behind:
/// the place moves on when a page's Read Bible box is checked.
/// </summary>
public sealed class ReadingPage : BinderPage
{
    private readonly OwnReadings own = IPlatformApplication.Current!.Services.GetRequiredService<OwnReadings>();
    private readonly PrayerSettings prayer = IPlatformApplication.Current!.Services.GetRequiredService<PrayerSettings>();
    private readonly Septuagint septuagint = IPlatformApplication.Current!.Services.GetRequiredService<Septuagint>();
    private readonly Label status = Words("", "StatusLine");
    private readonly VerticalStackLayout place = new();
    private readonly VerticalStackLayout tomorrow = new();
    private readonly VerticalStackLayout then = new();
    private readonly IPenNotes pen = IPlatformApplication.Current!.Services.GetRequiredService<IPenNotes>();
    private readonly Label notes = Words("", "CardRowDescription");
    private readonly Label lists = Words("", "CardRowDescription");
    private readonly Label translated = Words("", "CardRowDescription");
    private readonly VerticalStackLayout yours = new();
    private readonly Grid written;
    private readonly Grid kept;
    private readonly Grid translation;

    public ReadingPage()
    {
        kept = Row("Prayer lists", "", Act("Open", "QuietButton", OpenListsAsync));
        ((VerticalStackLayout)kept.Children[0]).Add(lists);
        written = Row("Your notes", "", Act("Open", "QuietButton", async () => await Navigation.PushAsync(new PenNotesPage())));
        ((VerticalStackLayout)written.Children[0]).Add(notes);
        translation = Row("My translation", "", Act("Open", "QuietButton", OpenTranslationAsync));
        ((VerticalStackLayout)translation.Children[0]).Add(translated);
        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = PaperResources.Token<Thickness>("ScreenPadding"),
                Children = { status, place, tomorrow, then, yours },
            },
        };
        Wrap(ForewordArea.Today, "Reading");
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        ShowBar();
        await Task.WhenAll(ShowAsync(), ShowNotesAsync(), ShowListsAsync());
    }

    private void ShowBar()
    {
        var here = own.State.Place;
        ShowYours();
        if (here is not null && own.State.Translating)
        {
            // The commentaries beside a translation have no days to be moved between.
            SetBar(Act("My place", "SecondaryButton", async () => await Navigation.PushAsync(new ReadingPlacePage(Moved))), Act("My translation", "", OpenTranslationAsync));
            return;
        }

        var change = Act(here is null ? "Choose a place" : "Change place", "", async () => await Navigation.PushAsync(new ReadingPlacePage(Moved)));
        if (here is null)
        {
            SetBar(change);
            return;
        }

        SetBar(Act("Commentaries", "SecondaryButton", async () => await Navigation.PushAsync(new CommentariesPage(here))), change);
    }

    // The translation is first among what is the owner's, once there is one to make.
    private void ShowYours()
    {
        foreach (var row in new[] { translation, written, kept })
        {
            (row.Parent as Layout)?.Remove(row);
        }

        yours.Clear();
        yours.Add(Words(own.State.Translating ? "Yours" : "Kept", "GroupLabel"));
        yours.Add(Card(own.State.Translating ? [translation, written, kept] : [written, kept]));
    }

    private async Task OpenTranslationAsync()
    {
        if (own.State.Place is { } here)
        {
            await Navigation.PushAsync(new TranslationPage(here));
        }
    }

    private void Moved(OwnReadingState before) => OfferUndo("Changed your place", () =>
    {
        own.Change(now => now with { Place = before.Place, Off = before.Off, Printed = before.Printed, Translating = before.Translating });
        ShowBar();
        _ = ShowAsync();
    });

    private async Task ShowAsync()
    {
        var day = DateOnly.FromDateTime(DateTime.Today).AddDays(1);
        var state = own.State;
        status.Text = state switch
        {
            { Place: null } => "Choose the chapter you’re on, and it’s bound into your prayer pages with whatever is scanned for it.",
            { Off: true } => "Your own reading is off. Turn it on in Settings.",
            _ => "In your own time",
        };

        place.Clear();
        tomorrow.Clear();
        then.Clear();
        var rows = new List<View>();
        try
        {
            if (state is { Reading: { } chapter, Translating: true })
            {
                place.Add(Card(Row(chapter.Name, "Opening your translation…")));
                translated.Text = "";
                var text = await own.ChapterAsync(chapter, CancellationToken.None) ?? throw new InvalidOperationException("There is no text to read.");
                if (own.State.Reading != chapter)
                {
                    return;
                }

                place.Clear();
                place.Add(Card(Place(chapter.Name, text)));
                translated.Text = text.Unread ? "" : TranslationWords.Place(text);
                rows.Add(Row(chapter.Name, TranslationWords.Tomorrow(text)));
                if (TranslationWords.Names(await own.BesideAsync(chapter, CancellationToken.None)) is { Length: > 0 } names)
                {
                    rows.Add(Row(names, $"On chapter {Quantities.Number(chapter.Chapter)}"));
                }
            }
            else if (state.Reading is { } here)
            {
                // Said at once; what is scanned for it can take a moment the first time.
                place.Add(Card(Row(here.Name, "Looking in your Library…")));
                var plan = await own.PlanAsync(here, CancellationToken.None);
                if (own.State.Reading != here)
                {
                    return;
                }

                place.Clear();
                var books = ReadingWords.Day(plan, here.Day);
                place.Add(Card(Row(here.Name, ReadingWords.Where(plan) + (books.Length > 0 ? "\n" + books : ""))));
                if (here.Day == 1 && plan.HasDay(1) && plan.HasDay(2))
                {
                    rows.Add(Row("Day two, once day one is checked", ReadingWords.Day(plan, 2)));
                }

                then.Clear();
                then.Add(Words("Then", "GroupLabel"));
                then.Add(Card(Row(here.NextChapter().Name, "Two days, whenever you get there")));
            }
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            Say("Your own reading couldn’t be looked at", failure, state.Translating ? "The Bible’s text" : "Google Drive");
        }

        try
        {
            if (await IPlatformApplication.Current!.Services.GetRequiredService<IReadingPlan>().ForAsync(day, CancellationToken.None) is { } planned)
            {
                rows.Insert(0, Row($"{planned.Label}, {day.ToString("MMMM d", CultureInfo.InvariantCulture)}", planned.Line));
            }
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            Say("The reading plan couldn’t be read", failure, "Google Drive");
        }

        tomorrow.Clear();
        if (rows.Count > 0)
        {
            tomorrow.Add(Words("Tomorrow", "GroupLabel"));
            tomorrow.Add(Card(rows));
        }

        await OfferSeptuagintAsync(state);
    }

    /// <summary>The chapter, how much of it is translated, and when it moves on.</summary>
    private static Grid Place(string name, TranslationChapter chapter)
    {
        var row = Row(name, TranslationWords.Where(chapter));
        if (!chapter.Unread)
        {
            var done = (double)chapter.Done / chapter.Text.Verses.Count;
            var bar = new Grid
            {
                HeightRequest = DesignTokens.Space.X1,
                Margin = new Thickness(0, DesignTokens.Space.X2, 0, 0),
                BackgroundColor = PaperResources.Colour("Hairline"),
                ColumnDefinitions = [new ColumnDefinition(new GridLength(done, GridUnitType.Star)), new ColumnDefinition(new GridLength(1 - done, GridUnitType.Star))],
                Children = { new BoxView { Color = PaperResources.Colour("ActionMark"), IsVisible = done > 0 } },
            };
            AutomationProperties.SetIsInAccessibleTree(bar, false);
            ((VerticalStackLayout)row.Children[0]).Add(bar);
        }

        return row;
    }

    // Asked for once, when the Old Testament is next or open.
    private async Task OfferSeptuagintAsync(OwnReadingState state)
    {
        var last = BibleCanon.Books.Count - 1;
        if (state.Reading is not { } here || !(here.Book == last || (state.Translating && here.Book < InterlinearChapter.FirstOfTheNew)))
        {
            return;
        }

        if (!await septuagint.IsReadyAsync(CancellationToken.None))
        {
            then.Clear();
            then.Add(Words("Before Genesis", "GroupLabel"));
            then.Add(Card(Row("The Septuagint", "It prints beside the Hebrew once you’ve asked for it.", Act("Open", "QuietButton", async () => await Navigation.PushAsync(new SeptuagintPage())))));
        }
    }

    private async Task ShowNotesAsync()
    {
        try
        {
            var read = await pen.LoadAsync(CancellationToken.None);
            notes.Text = PenWords.Trouble(read.Status) ?? PenWords.Line(read.Notes);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            notes.Text = PlainError.Describe(failure, "Google Drive");
        }
    }

    private async Task ShowListsAsync()
    {
        try
        {
            await prayer.Load();
            var going = prayer.Rotations.Count(rotation => !rotation.Paused);
            lists.Text = going == 0 ? prayer.Rotations.Count == 0 ? prayer.Sentence() : "All paused" : $"{Quantities.Count(going, "list")}, one name from each a day";
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            lists.Text = PlainError.Describe(failure, "Google Drive");
        }
    }

    private async Task OpenListsAsync() =>
        await Navigation.PushAsync(IPlatformApplication.Current!.Services.GetRequiredService<RotationsPage>());

    private void Say(string what, Exception failure, string service)
    {
        MauiLog.Current?.Write("Reading", LogLevel.Warning, what, failure);
        status.Text = $"{what}: {PlainError.Describe(failure, service)}";
    }
}
