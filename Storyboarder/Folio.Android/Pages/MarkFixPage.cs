using Microsoft.Extensions.DependencyInjection;
using Folio.Android.Google;
using Folio.Domain.Diagnostics;
using Folio.Domain.Revising;
using Folio.Infrastructure.Services;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Folds;
using Storyworthtelling.Maui;
using Storyworthtelling.Maui.Diagnostics;

namespace Folio.Android.Pages;

/// <summary>
/// Fixing a marked passage (the Folio card, board 5, the owner's approved mock-up). The note is on top, the
/// passage on ruled paper with a few lines either side, and only the marked paragraph is open for typing. Away
/// from the keyboard the paragraph shows the change: what is taken out struck in rose, what is added underlined in
/// green, so it is seen before it goes.
///
/// <para>The passage is the Doc's as it is today, found by the mark's own words; a passage rewritten in the Doc
/// since the draft was read isn't opened. <b>Write to the Doc</b> writes only the changed words, settles the mark
/// and turns to the next on this same page, so the dog-ear's <b>Undo</b> (which puts the old words back in the
/// Doc) stays within reach. A change Folio can't place isn't written: it waits on the dog-ear with the words, to
/// copy. <b>Skip</b> leaves the mark open.</para>
/// </summary>
public sealed class MarkFixPage : FolioBinderPage
{
    private const string UnplacedKey = "unplaced";

    private readonly DraftMarks draft;
    private readonly IReadOnlyList<PhoneMark> marks;
    private readonly MarkFilter filter;
    private readonly HashSet<string> settled;
    private readonly HashSet<string> passed = new(StringComparer.Ordinal);
    private readonly VerticalStackLayout body = new() { Spacing = DesignTokens.Space.X3 };
    private readonly Label quiet = new() { Style = PaperResources.Token<Style>("SecondaryLabel") };
    private readonly ContentView noteSlot = new();
    private readonly VerticalStackLayout paper = new() { Spacing = DesignTokens.Space.X2 };
    private readonly Editor editor = new() { AutoSize = EditorAutoSizeOption.TextChanges, FontFamily = "Serif" };
    private readonly Label change = new() { FontFamily = "Serif", LineHeight = 1.3, IsVisible = false };
    private readonly Label status = new() { Style = PaperResources.Token<Style>("StatusLine") };
    private readonly Label problem = new() { Style = PaperResources.Token<Style>("ErrorLabel"), IsVisible = false };
    private readonly Button skip = new() { Text = "Skip", Style = PaperResources.Token<Style>("SecondaryButton") };
    private readonly Button write = new() { Text = "Write to the Doc", IsEnabled = false };
    private PhoneMark mark;
    private OpenedPassage? opened;

    public MarkFixPage(DraftMarks draft, IReadOnlyList<PhoneMark> marks, MarkFilter filter, string key)
    {
        this.draft = draft;
        this.marks = marks;
        this.filter = filter;
        settled = draft.SettledKeys.ToHashSet(StringComparer.Ordinal);
        mark = marks.First(candidate => candidate.Key == key);

        editor.FontSize = PaperResources.Token<double>("BodySize");
        change.FontSize = PaperResources.Token<double>("BodySize");
        editor.TextChanged += (_, _) => Changed();
        editor.Unfocused += (_, _) => ShowChange();
        var edit = new TapGestureRecognizer();
        edit.Tapped += (_, _) =>
        {
            change.IsVisible = false;
            editor.IsVisible = true;
            editor.Focus();
        };
        change.GestureRecognizers.Add(edit);

        body.Add(quiet);
        body.Add(noteSlot);
        body.Add(paper);
        body.Add(status);
        body.Add(problem);
        Content = new ScrollView { Padding = PaperResources.Token<Thickness>("ScreenPadding"), Content = body };

        Wrap(FolioArea.Shelf, MarkList.Heading(mark.Chapter, draft.Chapters));
        skip.Clicked += (_, _) =>
        {
            passed.Add(mark.Key);
            _ = Next();
        };
        write.Clicked += (_, _) => _ = Write();
        SetBar(skip, write);
        _ = Open();
    }

    private string Original => opened?.Window.Passage ?? string.Empty;

    // Reads the Doc and finds the marked passage in it as it is today.
    private async Task Open()
    {
        opened = null;
        HeaderText = MarkList.Heading(mark.Chapter, draft.Chapters);
        var index = marks.ToList().FindIndex(candidate => candidate.Key == mark.Key);
        quiet.Text = MarkWords.Position(index, marks.Count, filter);
        noteSlot.Content = Note(mark);
        paper.Children.Clear();
        problem.IsVisible = false;
        write.IsEnabled = false;
        status.Text = "Opening the passage in the Google Doc.";
        try
        {
            var token = await Token();
            using var scope = IPlatformApplication.Current!.Services.CreateScope();
            opened = await scope.ServiceProvider.GetRequiredService<ManuscriptMarks>()
                .OpenAsync(draft, mark, token, CancellationToken.None);
        }
        catch (Exception ex)
        {
            status.Text = string.Empty;
            Problem("The Doc couldn’t be opened: " + PlainError.Describe(ex, "Google"));
            return;
        }

        if (opened is null)
        {
            status.Text = string.Empty;
            Problem($"This passage has changed in the Doc since draft {draft.DraftNumber} was read, so it can’t be fixed from here.");
            return;
        }

        foreach (var line in opened.Window.Before)
            paper.Add(Context(line));
        editor.Text = Original;
        editor.IsVisible = true;
        change.IsVisible = false;
        paper.Add(new Border
        {
            Stroke = FolioAreas.Identity,
            StrokeThickness = DesignTokens.Shape.HairlineDp * 2,
            BackgroundColor = PaperResources.Colour("PaperBright"),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = DesignTokens.Shape.RadiusCard },
            Padding = new Thickness(DesignTokens.Space.X2),
            Content = new Grid { Children = { editor, change } },
        });
        foreach (var line in opened.Window.After)
            paper.Add(Context(line));
        status.Text = string.Empty;
    }

    private void Changed()
    {
        var changed = opened is not null && (editor.Text ?? string.Empty) != Original;
        write.IsEnabled = changed;
        status.Text = changed ? "Your words go into the Google Doc in place of the struck ones." : string.Empty;
    }

    // Away from the keyboard, the paragraph shows what is struck and what is added.
    private void ShowChange()
    {
        var edited = editor.Text ?? string.Empty;
        if (opened is null || edited == Original)
            return;

        var words = new FormattedString();
        foreach (var segment in TextChange.Segments(Original, edited))
        {
            words.Spans.Add(segment.Kind switch
            {
                SegmentKind.Gone => new Span { Text = segment.Text, TextColor = PaperResources.Colour("ProblemText"), TextDecorations = TextDecorations.Strikethrough },
                SegmentKind.New => new Span { Text = segment.Text, TextColor = PaperResources.Colour("ActionText"), TextDecorations = TextDecorations.Underline },
                _ => new Span { Text = segment.Text },
            });
        }

        change.FormattedText = words;
        SemanticProperties.SetDescription(change, "Your change. Tap to keep writing.");
        editor.IsVisible = false;
        change.IsVisible = true;
    }

    private async Task Write()
    {
        if (opened is null)
            return;

        var edited = editor.Text ?? string.Empty;
        var before = opened.Doc.Text;
        var after = opened.Window.With(before, edited);
        var fixedMark = mark;
        var watch = MauiTapWatch.Action(FolioKeyActions.WriteToDoc, TimeSpan.FromSeconds(30));
        write.IsEnabled = false;
        skip.IsEnabled = false;
        problem.IsVisible = false;
        status.Text = "Writing to the Google Doc.";
        try
        {
            var token = await Token();
            DocWrite written;
            using (var scope = IPlatformApplication.Current!.Services.CreateScope())
            {
                written = await scope.ServiceProvider.GetRequiredService<ManuscriptMarks>()
                    .FixAsync(draft, fixedMark, before, after, token, CancellationToken.None);
            }

            watch.Succeeded();
            switch (written.Outcome)
            {
                case DocWriteOutcome.NotPlaced:
                    SetNotice(UnplacedKey, Unplaced(edited));
                    status.Text = "The passage changed in the Doc, so nothing was written. Your words are behind the corner.";
                    write.IsEnabled = true;
                    break;
                case DocWriteOutcome.NothingChanged:
                    status.Text = string.Empty;
                    break;
                default:
                    settled.Add(fixedMark.Key);
                    passed.Add(fixedMark.Key);
                    SetNotice(UnplacedKey, null);
                    OfferUndo("Written to the Doc", () => _ = Undo(fixedMark, after, before));
                    await Next();
                    break;
            }
        }
        catch (Exception ex)
        {
            watch.Failed("the Doc wasn’t written");
            status.Text = string.Empty;
            Problem("The Doc wasn’t written: " + PlainError.Describe(ex, "Google"));
            write.IsEnabled = true;
        }
        finally
        {
            skip.IsEnabled = true;
        }
    }

    // The dog-ear's Undo: the old words back in the Doc, and the mark open again.
    private async Task Undo(PhoneMark undone, string fixedText, string originalText)
    {
        try
        {
            var token = await Token();
            DocWrite written;
            using (var scope = IPlatformApplication.Current!.Services.CreateScope())
            {
                written = await scope.ServiceProvider.GetRequiredService<ManuscriptMarks>()
                    .UndoAsync(draft, undone, fixedText, originalText, token, CancellationToken.None);
            }

            if (written.Outcome == DocWriteOutcome.NotPlaced)
            {
                SetNotice(UnplacedKey, new DogEarNotice(
                    "The old words couldn’t be put back",
                    "The passage changed in the Doc since it was written. Change it back there.",
                    DogEarHue.Caution));
                return;
            }

            settled.Remove(undone.Key);
            status.Text = "The old words are back in the Doc.";
        }
        catch (Exception ex)
        {
            Problem("The old words weren’t put back: " + PlainError.Describe(ex, "Google"));
        }
    }

    // Turns to the next open mark the list shows, on this page.
    private async Task Next()
    {
        var done = settled.Concat(passed).ToHashSet(StringComparer.Ordinal);
        var next = MarkList.NextOpen(marks, mark.Key, done) ?? MarkList.NextOpen(marks, null, done);
        if (next is null)
        {
            opened = null;
            paper.Children.Clear();
            noteSlot.Content = null;
            quiet.Text = string.Empty;
            status.Text = "Every mark the list shows is settled or skipped.";
            write.IsEnabled = false;
            return;
        }

        mark = next;
        await Open();
    }

    private DogEarNotice Unplaced(string words) => new(
        "This change wasn’t written",
        "The passage changed in the Doc after it was opened here, so Folio couldn’t tell where your words go. They’re below to copy.\n\n" + words,
        DogEarHue.Caution,
        "Copy",
        () => _ = Clipboard.Default.SetTextAsync(words));

    private void Problem(string sentence)
    {
        problem.Text = sentence;
        problem.IsVisible = true;
    }

    private static Task<string> Token() =>
        IPlatformApplication.Current!.Services.GetRequiredService<DeviceAccountTokenProvider>().GetAccessToken();

    // The note on top, its severity down its side.
    private static View Note(PhoneMark mark) => new Border
    {
        Stroke = PaperResources.Colour("Hairline"),
        StrokeThickness = DesignTokens.Shape.HairlineDp,
        BackgroundColor = PaperResources.Colour("PaperBright"),
        Padding = new Thickness(0),
        Content = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(DesignTokens.Space.X1), new ColumnDefinition(GridLength.Star)],
            ColumnSpacing = DesignTokens.Space.X3,
            Children =
            {
                new BoxView { Color = MarksPage.SeverityInk(mark.Severity) },
                new VerticalStackLayout
                {
                    Padding = new Thickness(0, DesignTokens.Space.X2, DesignTokens.Space.X3, DesignTokens.Space.X2),
                    Children =
                    {
                        new Label { Text = mark.Who, FontFamily = "SansSemibold", FontSize = PaperResources.Token<double>("LabelSize"), TextColor = MarksPage.SeverityInk(mark.Severity) },
                        new Label { Text = mark.Note, FontSize = PaperResources.Token<double>("SecondarySize") },
                    },
                }.Column(1),
            },
        },
    };

    private static Label Context(string line) => new()
    {
        Text = line,
        FontFamily = "Serif",
        FontSize = PaperResources.Token<double>("BodySize"),
        TextColor = PaperResources.Colour("InkSoft"),
        LineHeight = 1.3,
    };
}

/// <summary>Sets a view's grid column where it is built.</summary>
internal static class GridPlacing
{
    public static T Column<T>(this T view, int column) where T : BindableObject
    {
        Grid.SetColumn(view, column);
        return view;
    }
}
