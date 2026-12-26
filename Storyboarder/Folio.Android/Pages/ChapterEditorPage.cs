using Android.Text;
using Android.Text.Style;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Platform;
using Folio.Android.Google;
using Folio.Domain.Revising;
using Folio.Infrastructure.Services;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Folds;
using Storyworthtelling.Maui;
using EditText = Android.Widget.EditText;

namespace Folio.Android.Pages;

/// <summary>
/// A chapter of the Google Doc, open to be edited anywhere (the Folio card, board 6, the owner's approved mock-up).
/// Its open marks are underlined where they are in the Doc (<see cref="MarkUnderlineSpan"/>) and a tap on one shows
/// its note on a slip. The chapter saves itself into the Doc a few seconds after the typing stops
/// (<see cref="Autosave"/>), writing only the words that changed; the Doc's italics, bold and headings are shown,
/// and nothing here changes them.
///
/// <para>Each save is worked out from what the phone itself last wrote, so words typed in the Doc meanwhile are
/// left alone. A change Folio can't place isn't written: the chapter as typed waits on the dog-ear to copy, and
/// saving stops until the chapter is opened again. Leaving saves first; words that couldn't be saved go to the
/// next page's dog-ear, to copy.</para>
/// </summary>
public sealed class ChapterEditorPage : FolioBinderPage
{
    private const string UnplacedKey = "unplaced-chapter";
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(300);

    private readonly DraftMarks draft;
    private readonly IReadOnlyList<StyleRun> styles;
    private readonly IReadOnlyList<MarkUnderline> underlines;
    private readonly Autosave autosave = new(DateTimeOffset.Now);
    private readonly Editor editor = new() { AutoSize = EditorAutoSizeOption.TextChanges, FontFamily = "Serif" };
    private readonly Label quiet = new() { Style = PaperResources.Token<Style>("StatusLine") };
    private readonly Label problem = new() { Style = PaperResources.Token<Style>("ErrorLabel"), IsVisible = false };
    private readonly ScrollView scroll;
    private readonly Border slip = new()
    {
        IsVisible = false,
        VerticalOptions = LayoutOptions.End,
        Margin = new Thickness(DesignTokens.Space.X4, 0, DesignTokens.Space.X4, DesignTokens.Space.X3),
        Stroke = PaperResources.Colour("Hairline"),
        StrokeThickness = DesignTokens.Shape.HairlineDp,
        BackgroundColor = PaperResources.Colour("PaperBright"),
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = DesignTokens.Shape.RadiusCard },
        Padding = new Thickness(DesignTokens.Space.X3),
    };
    private readonly List<MarkUnderlineSpan> spans = [];
    private readonly Button nextMark = new() { Text = "Next mark" };
    private ChapterRow chapter;
    private string savedDoc;
    private string? slipKey;
    private bool paused;
    private bool left;
    private Task saving = Task.CompletedTask;
    private Window? window;
    private IDispatcherTimer? timer;

    public ChapterEditorPage(DraftMarks draft, DocText doc, ChapterRow chapter)
    {
        this.draft = draft;
        this.chapter = chapter = ChapterEditing.Editable(doc.Text, chapter);
        savedDoc = doc.Text;
        underlines = ChapterEditing.Underlines(doc.Text, chapter, draft.Manuscript, draft.Marks, draft.SettledKeys);
        styles = [.. doc.Styles
            .Where(run => run.End > chapter.Start && run.Start < chapter.End)
            .Select(run => run with { Start = Math.Max(run.Start, chapter.Start) - chapter.Start, End = Math.Min(run.End, chapter.End) - chapter.Start })];

        editor.FontSize = PaperResources.Token<double>("BodySize");
        editor.Text = savedDoc[chapter.Start..chapter.End];
        editor.TextChanged += (_, args) =>
        {
            if (!paused && args.OldTextValue != args.NewTextValue)
                autosave.Typed(DateTimeOffset.Now);
        };
        editor.HandlerChanged += (_, _) => Dress();

        var back = new Label
        {
            Text = "‹ Chapters",
            FontFamily = "SansSemibold",
            FontSize = PaperResources.Token<double>("LabelSize"),
            TextColor = PaperResources.Colour("ActionText"),
        };
        SemanticProperties.SetDescription(back, "Back to the chapters");
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => _ = Back();
        back.GestureRecognizers.Add(tap);

        scroll = new ScrollView
        {
            Padding = PaperResources.Token<Thickness>("ScreenPadding"),
            Content = new VerticalStackLayout
            {
                Spacing = DesignTokens.Space.X2,
                Children = { back, quiet, problem, editor },
            },
        };
        Content = new Grid { Children = { scroll, slip } };

        Wrap(FolioArea.Shelf, ChapterWords.Title(chapter.Heading));
        var chapters = new Button { Text = "Chapters", Style = PaperResources.Token<Style>("SecondaryButton") };
        chapters.Clicked += (_, _) => _ = Back();
        nextMark.IsEnabled = underlines.Count > 0;
        nextMark.Clicked += (_, _) => _ = ToNextMark();
        SetBar(chapters, nextMark);
        quiet.Text = autosave.Line(DateTimeOffset.Now, TimeZoneInfo.Local);
    }

    private EditText? Native => editor.Handler?.PlatformView as EditText;

    protected override void OnAppearing()
    {
        base.OnAppearing();
        left = false;
        window = Window;
        if (window is not null)
            window.Stopped += OnStopped;
        timer = Dispatcher.CreateTimer();
        timer.Interval = Tick;
        timer.Tick += (_, _) => OnTick();
        timer.Start();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        timer?.Stop();
        timer = null;
        if (window is not null)
            window.Stopped -= OnStopped;
        window = null;
        if (!left)
            _ = Finish();
    }

    // Android's back gesture leaves the way the Chapters button does, with the words saved first.
    protected override bool OnBackButtonPressed()
    {
        if (OverlayShowing)
            return base.OnBackButtonPressed();
        _ = Back();
        return true;
    }

    // The app went to the background: what is typed is saved now, since Android may stop it before the wait is up.
    private void OnStopped(object? sender, EventArgs args)
    {
        if (autosave.Unsaved)
            _ = Save();
    }

    // Saves what isn't in the Doc yet, and carries what couldn't be saved to the next page's dog-ear.
    private async Task Finish()
    {
        await saving;
        if (autosave.Unsaved && !paused)
            await Save();
        if (autosave.Unsaved || paused)
            CarriedNotices.Shared.Carry(UnplacedKey, Unwritten());
    }

    private DogEarNotice Unwritten() => new(
        $"Your last changes to {ChapterWords.Title(chapter.Heading)} aren’t in the Doc",
        paused
            ? "The Google Doc changed where you were typing, or a scene break was changed, so Folio couldn’t tell where your words go. Copy takes the chapter as you typed it."
            : "The Google Doc couldn’t be reached. Copy takes the chapter as you typed it.",
        DogEarHue.Caution,
        "Copy",
        () => _ = Clipboard.Default.SetTextAsync(editor.Text ?? string.Empty));

    private void OnTick()
    {
        var now = DateTimeOffset.Now;
        ShowSlip();
        if (!paused)
        {
            var line = autosave.Line(now, TimeZoneInfo.Local);
            if (quiet.Text != line)
                quiet.Text = line;
            if (autosave.Due(now))
                _ = Save();
        }
    }

    // One save at a time: a second asked for meanwhile is the one already going.
    private Task Save() => saving.IsCompleted ? saving = SaveOnce() : saving;

    private async Task SaveOnce()
    {
        var typed = editor.Text ?? string.Empty;
        var before = savedDoc;
        var after = ChapterEditing.WithChapter(before, chapter, typed);
        autosave.Begin();
        quiet.Text = autosave.Line(DateTimeOffset.Now, TimeZoneInfo.Local);
        try
        {
            var token = await IPlatformApplication.Current!.Services.GetRequiredService<DeviceAccountTokenProvider>().GetAccessToken();
            DocWrite written;
            using (var scope = IPlatformApplication.Current.Services.CreateScope())
            {
                var marks = scope.ServiceProvider.GetRequiredService<ManuscriptMarks>();
                written = await Task.Run(() => marks.SaveChapterAsync(draft, before, after, token, CancellationToken.None));
            }

            if (written.Outcome == DocWriteOutcome.NotPlaced)
            {
                paused = true;
                autosave.Saved(DateTimeOffset.Now);
                quiet.Text = "Not saved. Your words are behind the corner.";
                SetNotice(UnplacedKey, Unwritten());
                return;
            }

            savedDoc = after;
            chapter = ChapterEditing.Resized(chapter, typed);
            autosave.Saved(DateTimeOffset.Now);
            problem.IsVisible = false;
        }
        catch (Exception ex)
        {
            autosave.Failed(DateTimeOffset.Now);
            problem.Text = "Folio keeps trying to save. The last try failed: " + PlainError.Describe(ex, "Google");
            problem.IsVisible = true;
        }

        quiet.Text = autosave.Line(DateTimeOffset.Now, TimeZoneInfo.Local);
    }

    // The Doc's formatting and the marks' underlines, laid over the native text once it exists.
    private void Dress()
    {
        if (Native is not { } text || text.EditableText is not { } editable)
            return;

        spans.Clear();
        var density = text.Resources?.DisplayMetrics?.Density ?? 1;
        foreach (var run in styles)
        {
            var end = Math.Min(run.End, editable.Length());
            if (run.Start >= end)
                continue;
            switch (run.Style)
            {
                case DocStyle.Heading:
                    editable.SetSpan(new RelativeSizeSpan(1.2f), run.Start, end, SpanTypes.ExclusiveExclusive);
                    editable.SetSpan(new StyleSpan(global::Android.Graphics.TypefaceStyle.Bold), run.Start, end, SpanTypes.ExclusiveExclusive);
                    break;
                case DocStyle.Bold:
                    editable.SetSpan(new StyleSpan(global::Android.Graphics.TypefaceStyle.Bold), run.Start, end, SpanTypes.ExclusiveExclusive);
                    break;
                default:
                    editable.SetSpan(new StyleSpan(global::Android.Graphics.TypefaceStyle.Italic), run.Start, end, SpanTypes.ExclusiveExclusive);
                    break;
            }
        }

        foreach (var mark in underlines)
        {
            var end = Math.Min(mark.End, editable.Length());
            if (mark.Start < end)
            {
                var line = new MarkUnderlineSpan(text, mark, MarksPage.SeverityInk(mark.Severity).ToPlatform(), density);
                spans.Add(line);
                editable.SetSpan(line, mark.Start, end, SpanTypes.ExclusiveExclusive);
            }
        }
    }

    // Where each underline is now, since the spans move as the words around them are typed.
    private IReadOnlyList<MarkUnderline> Current()
    {
        if (Native?.EditableText is not { } editable)
            return underlines;
        return [.. spans
            .Select(span => span.Mark with { Start = editable.GetSpanStart(span), End = editable.GetSpanEnd(span) })
            .Where(mark => mark.Start >= 0 && mark.End > mark.Start)
            .OrderBy(mark => mark.Start)];
    }

    // The slip for the mark the cursor is in, shown only while the page is being read or typed in.
    private void ShowSlip()
    {
        var mark = Native is { IsFocused: true } text ? ChapterEditing.MarkAt(Current(), text.SelectionStart) : null;
        if (mark?.Key == slipKey)
            return;
        slipKey = mark?.Key;
        slip.IsVisible = mark is not null;
        if (mark is null)
            return;

        slip.Content = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(DesignTokens.Space.X1), new ColumnDefinition(GridLength.Star)],
            ColumnSpacing = DesignTokens.Space.X3,
            Children =
            {
                new BoxView { Color = MarksPage.SeverityInk(mark.Severity) },
                new VerticalStackLayout
                {
                    Children =
                    {
                        new Label { Text = mark.Slip, FontFamily = "SansSemibold", FontSize = PaperResources.Token<double>("LabelSize"), TextColor = MarksPage.SeverityInk(mark.Severity) },
                        new Label { Text = mark.Note, FontSize = PaperResources.Token<double>("SecondarySize") },
                    },
                }.Column(1),
            },
        };
        SemanticScreenReader.Default.Announce($"{mark.Slip}. {mark.Note}");
    }

    private async Task ToNextMark()
    {
        if (Native is not { } text || ChapterEditing.NextMark(Current(), text.SelectionStart) is not { } mark)
            return;
        text.RequestFocus();
        text.SetSelection(mark.Start);
        if (text.Layout is { } layout)
        {
            var density = text.Resources?.DisplayMetrics?.Density ?? 1;
            var top = layout.GetLineTop(layout.GetLineForOffset(mark.Start)) / density;
            await scroll.ScrollToAsync(0, Math.Max(0, editor.Y + top - DesignTokens.Space.X8), true);
        }
    }

    private async Task Back()
    {
        if (left)
            return;
        left = true;
        editor.IsReadOnly = true;
        await Finish();
        await Navigation.PopAsync();
    }
}
