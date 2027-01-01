using Android.Text;
using Android.Text.Style;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Reading;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Platform;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Folds;
using Storyworthtelling.Maui;
using Storyworthtelling.Maui.Diagnostics;
using static Foreword.Android.Pages.ReadingParts;
using EditText = Android.Widget.EditText;

namespace Foreword.Android.Pages;

/// <summary>
/// One verse of the owner's translation, their handwriting over what Claude read (the approved board 7). Typing is kept as it
/// goes. Next and Done say the verse was looked over, so none of its words is left to check.
/// </summary>
public sealed class TranslationCheckPage : BinderPage
{
    private const string UnsavedKey = "unsaved-verse"; // not copy: a notice's key
    private static readonly TimeSpan Rest = TimeSpan.FromSeconds(3);

    private readonly ITranslations translations = IPlatformApplication.Current!.Services.GetRequiredService<ITranslations>();
    private readonly Label status = Words("", "StatusLine");
    private readonly Label problem = new() { Style = PaperResources.Token<Style>("ErrorLabel"), IsVisible = false };
    private readonly VerticalStackLayout written = new();
    private readonly VerticalStackLayout hold = new();
    private readonly Editor editor = new() { AutoSize = EditorAutoSizeOption.TextChanges, FontFamily = "Serif", Placeholder = "Not read yet" };
    private readonly IDispatcherTimer rest;
    private readonly List<BackgroundColorSpan> highlights = [];
    private TranslationChapter chapter;
    private VerseTranslation kept;
    private VerseTranslation now;
    private bool turning;
    private Window? window;

    public TranslationCheckPage(TranslationChapter chapter, int verse)
    {
        this.chapter = chapter;
        kept = now = chapter.Of(verse)!;
        rest = Dispatcher.CreateTimer();
        rest.Interval = Rest;
        rest.IsRepeating = false;
        rest.Tick += async (_, _) => await SaveAsync();
        editor.FontSize = PaperResources.Token<double>("HeadingSize");
        editor.TextChanged += (_, _) => Typed();
        editor.HandlerChanged += (_, _) => Highlight();
        SemanticProperties.SetDescription(editor, "What it says");
        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = PaperResources.Token<Thickness>("ScreenPadding"),
                Children =
                {
                    status, problem, written, Words("What it says", "GroupLabel"),
                    new Border { Style = PaperResources.Token<Style>("HairlineCard"), Stroke = PaperResources.Colour("Ink"), Padding = new Thickness(DesignTokens.Space.X3, DesignTokens.Space.X1), Content = editor },
                    hold,
                },
            },
        };
        Wrap(ForewordArea.Today, Name(verse));
        Show();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        window = Window;
        if (window is not null)
        {
            window.Stopped += OnStopped;
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        rest.Stop();
        if (window is not null)
        {
            window.Stopped -= OnStopped;
            window = null;
        }

        _ = LeaveAsync();
    }

    // Android may stop the app before the wait is up.
    private async void OnStopped(object? sender, EventArgs args) => await SaveAsync();

    private async Task LeaveAsync()
    {
        if (await SaveAsync())
        {
            return;
        }

        var words = now.Typed?.Words ?? "";
        CarriedNotices.Shared.Carry(UnsavedKey, new DogEarNotice($"Your last changes to {Name(now.Verse)} weren’t kept",
            "Google Drive couldn’t be reached. Copy takes the verse as you typed it.", DogEarHue.Caution, "Copy", () => _ = Clipboard.Default.SetTextAsync(words)));
    }

    private string Name(int verse) => PenPlaces.Verse(chapter.Text.Book, chapter.Text.Chapter, verse);

    private void Show()
    {
        turning = true;
        HeaderText = Name(now.Verse);
        status.Text = TranslationWords.When(now);
        problem.IsVisible = false;
        written.Clear();
        written.Add(new Border { Style = PaperResources.Token<Style>("HairlineCard"), Content = new HandwritingView([.. now.Strokes], "Your handwriting") });
        editor.Text = now.Typed?.Words ?? "";
        turning = false;
        Highlight();
        ShowHold();
        var next = TranslationWords.Next(chapter, now.Verse);
        var done = Act("Done", "", DoneAsync);
        if (next is { } verse)
        {
            SetBar(Act("Next", "SecondaryButton", () => NextAsync(verse)), done);
        }
        else
        {
            SetBar(done);
        }
    }

    private void ShowHold()
    {
        hold.Clear();
        hold.Add(Row("Not finished", now.NotFinished ? "Marked, so the chapter stays on this verse" : "Keeps the chapter on this verse", Act(now.NotFinished ? "Take off" : "Mark", "QuietButton", async () =>
        {
            now = now with { NotFinished = !now.NotFinished };
            ShowHold();
            await SaveAsync();
        })));
    }

    private void Typed()
    {
        if (turning)
        {
            return;
        }

        var typed = (now.Typed ?? TypedVerse.None).Retyped(editor.Text ?? "");
        if (!ReferenceEquals(typed, now.Typed))
        {
            // The owner has all of its handwriting in front of them, so none of it is left to read.
            now = now with { Typed = typed with { Strokes = now.Strokes.Count() } };
            Highlight();
            rest.Stop();
            rest.Start();
        }
    }

    // The words still to check, drawn on the field's own text.
    private void Highlight()
    {
        if ((editor.Handler?.PlatformView as EditText)?.EditableText is not { } text)
        {
            return;
        }

        highlights.ForEach(text.RemoveSpan);
        highlights.Clear();
        foreach (var word in now.Typed?.Unsure ?? [])
        {
            if (word.End <= text.Length())
            {
                var highlight = new BackgroundColorSpan(TypedText.Highlight.ToPlatform());
                text.SetSpan(highlight, word.Start, word.End, SpanTypes.ExclusiveExclusive);
                highlights.Add(highlight);
            }
        }
    }

    private async Task NextAsync(int verse)
    {
        if (!await CheckedAsync())
        {
            return;
        }

        chapter = chapter with { Written = [.. chapter.Written.Select(held => held.Chapter == kept.Chapter && held.Verse == kept.Verse ? kept : held)] };
        kept = now = chapter.Of(verse)!;
        Show();
    }

    private async Task DoneAsync()
    {
        if (await CheckedAsync())
        {
            await Navigation.PopAsync();
        }
    }

    private async Task<bool> CheckedAsync()
    {
        now = now with { Typed = now.Typed?.Checked() };
        return await SaveAsync();
    }

    /// <summary>False when it isn't known to be in Drive; it is then tried again with the next change, and as the page goes.</summary>
    private async Task<bool> SaveAsync()
    {
        rest.Stop();
        var (typed, notFinished) = (now.Typed, now.NotFinished);
        if (ReferenceEquals(typed, kept.Typed) && notFinished == kept.NotFinished)
        {
            return true;
        }

        var verse = now;
        try
        {
            await translations.ChangeAsync(chapter.Text.Book, held => held.Chapter == verse.Chapter && held.Verse == verse.Verse ? held with { Typed = typed, NotFinished = notFinished } : held, CancellationToken.None);
            if (kept.Verse == verse.Verse)
            {
                kept = kept with { Typed = typed, NotFinished = notFinished };
            }

            problem.IsVisible = false;
            return true;
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            MauiLog.Current?.Write("Reading", LogLevel.Warning, "A verse couldn’t be kept", failure);
            problem.Text = $"Your changes aren’t in Drive yet: {PlainError.Describe(failure, "Google Drive")}";
            problem.IsVisible = true;
            return false;
        }
    }
}
