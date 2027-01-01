using Codex.Domain.Books;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Reading;
using Foreword.Infrastructure.Reading;
using Microsoft.Extensions.Logging;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Maui;
using Storyworthtelling.Maui.Diagnostics;
using Storyworthtelling.Maui.Views;
using static Foreword.Android.Pages.ReadingParts;

namespace Foreword.Android.Pages;

/// <summary>
/// The owner's translation as text, a chapter at a time (the approved board 6). Claude reads only the lines under each verse;
/// until it has, a verse is shown in the owner's own hand. A tap opens a verse to be checked.
/// </summary>
public sealed class TranslationPage : BinderPage
{
    private const string AnotherBook = "Another book…";

    private readonly OwnReadings own = IPlatformApplication.Current!.Services.GetRequiredService<OwnReadings>();
    private readonly ITranslations translations = IPlatformApplication.Current!.Services.GetRequiredService<ITranslations>();
    private readonly TranslationTyping typing = IPlatformApplication.Current!.Services.GetRequiredService<TranslationTyping>();
    private readonly Label status = Words("", "StatusLine");
    private readonly Label problem = new() { Style = PaperResources.Token<Style>("ErrorLabel"), IsVisible = false };
    private readonly VerticalStackLayout verses = new();
    private readonly Label waiting = Words("", "CardCaption");
    private ReadingPlace place;
    private TranslationChapter? shown;
    private bool opened;

    public TranslationPage(ReadingPlace place)
    {
        this.place = place with { Day = 1 };
        Content = new ScrollView
        {
            Content = new VerticalStackLayout { Padding = PaperResources.Token<Thickness>("ScreenPadding"), Children = { status, problem, verses, waiting } },
        };
        Wrap(ForewordArea.Today, "My translation");
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await OpenAsync();
    }

    private async Task OpenAsync()
    {
        if (shown is null)
        {
            status.Text = "Opening your translation…";
        }

        problem.IsVisible = false;
        try
        {
            if (await LoadAsync() is not { Unread: false } chapter || chapter.Written.All(verse => verse.IsRead))
            {
                return;
            }

            if (!typing.IsReady)
            {
                waiting.Text += "\nThere’s no Claude key on this phone, so what hasn’t been read is shown in your handwriting.";
                return;
            }

            status.Text = "Reading your handwriting…";
            try
            {
                await typing.ReadAsync(chapter.Text.Book, CancellationToken.None);
            }
            catch (Exception failure) when (failure is not OperationCanceledException || failure is TaskCanceledException)
            {
                Say("Not every verse could be read, so those are in your handwriting", failure, "Claude");
            }

            await LoadAsync();
        }
        catch (Exception failure) when (failure is not OperationCanceledException || failure is TaskCanceledException)
        {
            Say("Your translation couldn’t be opened", failure, "The Bible’s text");
            status.Text = shown is null ? "" : TranslationWords.Status(shown);
        }
    }

    private void Say(string what, Exception failure, string service)
    {
        MauiLog.Current?.Write("Reading", LogLevel.Warning, what, failure);
        problem.Text = $"{what}: {PlainError.Describe(failure, service)}";
        problem.IsVisible = true;
    }

    // Null when the owner has turned to another chapter meanwhile.
    private async Task<TranslationChapter?> LoadAsync()
    {
        var asked = place;
        var chapter = await ChapterAsync(asked);
        if (!opened && !chapter.Unread && TranslationWords.Opens(chapter.Written, asked.Chapter) is var last && last != asked.Chapter)
        {
            // The chapter they're on is untouched, so the one written in last is what they'd want to see.
            asked = place = new ReadingPlace(asked.Book, last);
            chapter = await ChapterAsync(asked);
        }

        opened = true;
        if (asked != place)
        {
            return null;
        }

        Show(chapter);
        return chapter;
    }

    private async Task<TranslationChapter> ChapterAsync(ReadingPlace at) =>
        await own.ChapterAsync(at, CancellationToken.None) ?? throw new InvalidOperationException("There is no text to read.");

    private void Show(TranslationChapter chapter)
    {
        shown = chapter;
        status.Text = TranslationWords.Status(chapter);
        waiting.Text = TranslationWords.Waiting(chapter);
        verses.Clear();
        foreach (var verse in TranslationWords.Written(chapter))
        {
            verses.Add(VerseRow(verse));
            verses.Add(new BoxView { HeightRequest = DesignTokens.Shape.HairlineDp, Color = PaperResources.Colour("Hairline") });
        }

        var chapters = Act("Chapters", TranslationWords.ToCheck(chapter) is null ? "" : "SecondaryButton", FindAsync);
        if (TranslationWords.ToCheck(chapter) is { } check)
        {
            SetBar(chapters, Act($"Check verse {check}", "", () => CheckAsync(check)));
        }
        else
        {
            SetBar(chapters);
        }
    }

    private VerticalStackLayout VerseRow(VerseTranslation verse)
    {
        var row = new VerticalStackLayout { Padding = new Thickness(0, DesignTokens.Space.X3) };
        var number = new Span { Text = $"{verse.Verse} ", FontFamily = "SansSemibold", FontSize = PaperResources.Token<double>("LabelSize"), TextColor = ForewordAreas.RuleInk(ForewordArea.Today) };
        var words = new FormattedString { Spans = { number } };
        if (verse is { IsRead: true, Typed: { Words.Length: > 0 } typed })
        {
            TypedText.Into(words, typed);
            row.Add(new Label { FormattedText = words });
        }
        else
        {
            row.Add(new Label { FormattedText = words });
            row.Add(new HandwritingView([.. verse.Strokes], $"Verse {verse.Verse} in your handwriting"));
        }

        if (TranslationWords.Under(verse) is { Length: > 0 } under)
        {
            row.Add(new Label { Text = under, FontFamily = "SansSemibold", FontSize = PaperResources.Token<double>("LabelSize"), TextColor = PaperResources.Colour("CautionMark") });
        }

        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await CheckAsync(verse.Verse);
        row.GestureRecognizers.Add(tap);
        SemanticProperties.SetHint(row, "Opens the verse to check");
        return row;
    }

    private async Task CheckAsync(int verse)
    {
        if (shown is { } chapter)
        {
            await Navigation.PushAsync(new TranslationCheckPage(chapter, verse));
        }
    }

    private async Task FindAsync()
    {
        var chapters = TranslationWords.Chapters(place.Book, shown?.Written ?? []);
        var picked = await PaperCards.Choose(this, "Chapters", BibleCanon.Books[place.Book].Name, [.. chapters.Select(chapter => chapter.Said), AnotherBook]);
        if (picked == AnotherBook)
        {
            await FindBookAsync();
        }
        else if (picked is not null)
        {
            await TurnToAsync(new ReadingPlace(place.Book, chapters.First(chapter => chapter.Said == picked).Chapter));
        }
    }

    private async Task FindBookAsync()
    {
        if (await PaperCards.Choose(this, "Another book", null, TranslationWords.Books) is not { } name)
        {
            return;
        }

        var book = TranslationWords.Books.ToList().IndexOf(name);
        problem.IsVisible = false;
        try
        {
            // Looked at first, since a book's text is a large file to fetch for nothing.
            var held = await translations.LoadAsync(book, CancellationToken.None);
            if (held.IsKnown && held.Verses.Count > 0)
            {
                await TurnToAsync(new ReadingPlace(book, TranslationWords.Opens(held.Verses, 0)));
                return;
            }

            problem.IsVisible = true;
            problem.Text = held.IsKnown ? $"Nothing is translated in {name} yet." : "What you’ve translated couldn’t be opened.";
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            Say("That book’s translation couldn’t be opened", failure, "Google Drive");
        }
    }

    private async Task TurnToAsync(ReadingPlace to)
    {
        place = to;
        shown = null;
        verses.Clear();
        waiting.Text = "";
        await OpenAsync();
    }
}

/// <summary>A verse's words with the ones to check highlighted.</summary>
internal static class TypedText
{
    /// <summary>How strong a highlight is under the words, as the palette's washes are.</summary>
    private const float Strength = 0.3f;

    public static Color Highlight => PaperResources.Colour("CautionMark").WithAlpha(Strength);

    public static void Into(FormattedString words, TypedVerse typed)
    {
        var done = 0;
        foreach (var unsure in typed.Unsure)
        {
            words.Spans.Add(Said(typed.Words[done..unsure.Start]));
            var marked = Said(typed.Words[unsure.Start..unsure.End]);
            marked.BackgroundColor = Highlight;
            words.Spans.Add(marked);
            done = unsure.End;
        }

        words.Spans.Add(Said(typed.Words[done..]));
    }

    private static Span Said(string text) => new() { Text = text, FontFamily = "Serif", FontSize = PaperResources.Token<double>("HeadingSize"), TextColor = PaperResources.Colour("Ink") };
}
