using Folio.Domain.Diagnostics;
using Storyworthtelling.Maui.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Folio.Domain.Analysis;
using Folio.Domain.Readiness;
using Folio.Domain.Reading;
using Folio.Domain.Series;
using Folio.Domain.Shelf;
using Folio.Infrastructure.Services;
using Storyworthtelling.Maui;
using Storyworthtelling.Maui.Views;

namespace Folio.Android.Pages;

/// <summary>One draft in the list under the chart.</summary>
public sealed record DraftRow(Guid Id, int Number, string Date, string Words, bool ReportReady);

/// <summary>One reader's score on the book page: who, on what question, the number and why.</summary>
public sealed record ScoreRow(string Name, string Question, string Line, string Reason)
{
    /// <summary>The reader's persona id, for asking it a question (the Folio card).</summary>
    public string PersonaId { get; init; } = string.Empty;

    /// <summary>"Agent · read draft 3 · 7/10", the line over its conversation.</summary>
    public string AskLine { get; init; } = string.Empty;

    /// <summary>This reader's scores across drafts, for its trend line; fewer than two draws nothing.</summary>
    public IReadOnlyList<DraftScore> History { get; init; } = [];
}

/// <summary>What the book page needs to draw itself.</summary>
public sealed record BookPageModel(
    string Title,
    ImageSource? Jacket,
    string Standing,
    string Drafts,
    string Measure,
    IReadOnlyList<DraftFindings> Readiness,
    IReadOnlyList<DraftRow> Rows)
{
    /// <summary>"Readers · draft 3", or null when no draft has been read with scores yet.</summary>
    public string? ScoresHeading { get; init; }

    /// <summary>The newest scored draft's readers, in reading order, each with how it moved.</summary>
    public IReadOnlyList<ScoreRow> Scores { get; init; } = [];

    /// <summary>Whether the jacket carries its own title, so the cover draws no band over it.</summary>
    public bool JacketLettered { get; init; }

    /// <summary>
    /// The read, phrased. Every sentence here is assembled by a tested function in Domain
    /// (<see cref="BookLines"/>, <see cref="LengthGap"/>) and this only puts the pieces on the page —
    /// so the shelf and this screen cannot come to different words about the same book.
    /// </summary>
    public static BookPageModel From(BookRecord book) => new(
        book.Title,
        book.CoverPath is { } path && File.Exists(path) ? ImageSource.FromFile(path) : null,
        BookLines.Standing(book.InSeries, book.SeriesSequence, book.SeriesLength, book.Stage),
        BookLines.Drafts(book.Drafts.Count, book.Drafts.Count > 0 ? book.Drafts[^1].Created : null),
        MeasureLine(book),
        book.Readiness,
        // Newest first, which is the opposite of the chart beneath which it sits — and deliberately:
        // the chart is a history and reads left to right, the list is a record and the draft the
        // author is working on belongs at the top of it.
        [.. book.Drafts.OrderByDescending(draft => draft.Number).Select(Row)])
    {
        JacketLettered = book.JacketLettered,
        ScoresHeading = book.ScoredDraftNumber is { } number ? $"Readers · draft {number}" : null,
        Scores = [.. book.ReaderScores.Select(score => new ScoreRow(
            score.Name, $"{score.Role} · {score.Question}", ReaderScores.Line(score.Score, score.Previous), score.Reason)
        {
            History = score.History,
            PersonaId = score.PersonaId,
            AskLine = $"{score.Role} · read draft {book.ScoredDraftNumber} · {score.Score}/10",
        })],
    };

    private static DraftRow Row(BookDraft draft) => new(
        draft.Id,
        draft.Number,
        draft.Created.ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture),
        draft.WordCount > 0 ? draft.WordCount.ToString("N0", CultureInfo.CurrentCulture) : "—",
        draft.ReportReady);

    // "Literary · 94,200 words, inside the genre norm" — the genre only when one was inferred.
    private static string MeasureLine(BookRecord book)
    {
        var length = LengthGap.Brief(book.Length.WordCount, book.Length.TargetLow, book.Length.TargetHigh);
        return string.IsNullOrWhiteSpace(book.Genre)
            ? length
            : string.IsNullOrEmpty(length) ? book.Genre : $"{book.Genre} · {length}";
    }
}

/// <summary>
/// One book: what it is, how ready it is, and its drafts.
///
/// <para><b>The ground is paper here.</b> Only the Work desk is wood — the desk is where books are
/// being handled, and this is a record of one.</para>
///
/// <para><b>Readiness is counts, never a score.</b> Musts falling and Greats rising is what getting
/// better looks like, drawn from findings the report already produced, so the chart never
/// compresses the book into a number. The readers' scores below it are a different thing (the
/// owner's ruling): six numbers, each one reader's answer to its own question, never added up.</para>
///
/// <para>The bar carries the primary and one secondary that §7 allows: <b>Open report</b>, which is
/// what closes the risk that dropping the in-app reader left the product with no way to reach its
/// own output, and <b>New draft</b> beside it.</para>
/// </summary>
public class BookPage : FolioBinderPage
{
    private static readonly IReadOnlyDictionary<ReadinessTier, string> TierNames =
        new Dictionary<ReadinessTier, string>
        {
            [ReadinessTier.Must] = "Must",
            [ReadinessTier.Should] = "Should",
            [ReadinessTier.Consider] = "Consider",
            [ReadinessTier.Great] = "Great",
        };

    private readonly VerticalStackLayout body = new();
    private readonly BookRecord record;
    private readonly Button openButton;
    private readonly Dictionary<Guid, Label> marks = [];
    private readonly ContentView marksSlot = new();
    private readonly VerticalStackLayout outlinesSlot = new();

    private readonly Label placementLine = new()
    {
        FontSize = PaperResources.Token<double>("SecondarySize"),
        TextColor = PaperResources.Colour("ActionText"),
        Padding = new Thickness(0, DesignTokens.Space.X3),
    };
    private StoryPlacement? placement;

    // Which draft's report "Open report" opens. The newest draft is the default; tapping another
    // draft in the list below picks that one instead.
    private Guid selectedDraft;

    public BookPage(BookRecord book) : this(BookPageModel.From(book), book)
    {
    }

    private BookPage(BookPageModel model, BookRecord book)
    {
        record = book;
        placement = book.Placement;
        selectedDraft = book.LatestDraftId;

        Content = new ScrollView
        {
            Padding = PaperResources.Token<Thickness>("ScreenPadding"),
            Content = body,
        };

        Wrap(FolioArea.Shelf, model.Title);
        Show(model);

        var draft = new Button
        {
            Text = "New draft",
            Style = PaperResources.Token<Style>("SecondaryButton"),
        };
        draft.Clicked += (_, _) => _ = NewDraft();

        openButton = new Button();
        openButton.Clicked += (_, _) => _ = OpenReport();
        SelectDraft(book.LatestDraftId);

        // The primary on the right, the suite's order (owner's ruling, audit W8.3a).
        SetBar(draft, openButton);
    }

    /// <summary>
    /// Opens the rendered report.
    ///
    /// <para>There is no in-app reader behind this any more (D85). The report is a printed document
    /// with a marked-up manuscript in the middle of it, and the screen that paraphrased it was a
    /// second, thinner copy that drifted from the page it was copying. Which makes this button the
    /// whole of the product's reachability, and why <see cref="ReportFile"/> is guarded.</para>
    /// </summary>
    private async Task OpenReport()
    {
        var opening = MauiTapWatch.Action(FolioKeyActions.OpenReport, TimeSpan.FromSeconds(15));
        var opened = await ReportFile.OpenAsync(selectedDraft, record.Title);
        if (opened) opening.Succeeded(); else opening.Failed("the report isn’t on this phone");
        if (!opened)
        {
            // Said on the page, not in a dialog: the report has been delivered and cleared off the
            // device, or has not been rendered yet. Either way there is nothing here to open.
            Note("The report isn’t on this phone. It is in the Drive folder beside the manuscript.");
        }
    }

    // Points "Open report" at one draft's report, and marks that draft in the list. The button names
    // the draft only when it is not the newest, so the default reads as plainly "Open report".
    private void SelectDraft(Guid id)
    {
        selectedDraft = id;
        var draft = record.Drafts.First(d => d.Id == id);
        openButton.Text = id == record.LatestDraftId ? "Open report" : $"Open draft {draft.Number} report";
        openButton.IsEnabled = draft.ReportReady;

        foreach (var (draftId, mark) in marks)
            mark.Text = draftId == id ? "●" : string.Empty;
    }

    private async Task NewDraft()
    {
        var page = IPlatformApplication.Current!.Services.GetRequiredService<NewProjectPage>();
        page.PreviousDraftId = record.LatestDraftId;
        page.PreviousTitle = record.Title;
        await Navigation.PushAsync(page);
    }

    // The owner confirms or changes where the book sits (R21). The line changes in place: no toast.
    private async Task ChoosePlacement()
    {
        var options = PlacementCard.Options(placement, record.OtherBooks);
        var picked = await PaperCards.Choose(
            this, PlacementCard.Title, PlacementCard.Subtitle(placement),
            [.. options.Select(option => option.Label)], lead: placement is { Confirmed: false } ? options[0].Label : null);
        if (picked is null)
            return;

        var chosen = options.First(option => option.Label == picked).Placement;
        if (chosen is null)
        {
            var era = await PaperCards.AskText(this, PlacementCard.Title, "In the series' own terms",
                "e.g. a thousand years before the first book", placement is { Kind: PlacementKind.Era } ? placement.Era : null,
                "Save", text => text.Length == 0 ? "Say when it takes place." : null);
            if (era is null)
                return;
            chosen = StoryPlacement.InEra(era);
        }

        using (var scope = IPlatformApplication.Current!.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ProjectService>()
                .ConfirmPlacementAsync(record.LatestDraftId, chosen, CancellationToken.None);
        }
        placement = chosen.Confirm();
        placementLine.Text = placement.Line;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _ = LoadMarks();
        _ = LoadOutlines();
    }

    // The outlines of this book, and of the books its series has planned (the Folio card, board 9).
    private async Task LoadOutlines()
    {
        try
        {
            IReadOnlyList<OutlineView> outlines;
            using (var scope = IPlatformApplication.Current!.Services.CreateScope())
            {
                outlines = await scope.ServiceProvider.GetRequiredService<OutlineService>()
                    .ForDraftAsync(record.LatestDraftId, CancellationToken.None);
            }

            outlinesSlot.Clear();
            if (outlines.Count == 0)
                return;
            outlinesSlot.Add(SectionLabel("Outlines"));
            foreach (var outline in outlines)
            {
                var row = new VerticalStackLayout
                {
                    Padding = new Thickness(0, DesignTokens.Space.X3),
                    Children =
                    {
                        new Label { Text = outline.Title, FontFamily = "SerifSemibold", FontSize = PaperResources.Token<double>("HeadingSize") },
                        Quiet(outline.Stage == Folio.Domain.Model.OutlineStage.Read ? outline.Quiet(TimeZoneInfo.Local) : $"{outline.Home.ForLine} · {outline.Status}"),
                    },
                };
                SemanticProperties.SetHint(row, "Opens the outline");
                var tap = new TapGestureRecognizer();
                tap.Tapped += (_, _) => _ = Navigation.PushAsync(new OutlinePage(outline));
                row.GestureRecognizers.Add(tap);
                outlinesSlot.Add(row);
            }
        }
        catch (Exception ex)
        {
            outlinesSlot.Clear();
            outlinesSlot.Add(Quiet("The outlines couldn’t be listed: " + Storyworthtelling.Diagnostics.PlainError.Describe(ex)));
        }
    }

    // The newest read draft's marks, counted, and whether its manuscript is a Google Doc Folio can write into.
    private async Task LoadMarks()
    {
        var read = record.Drafts.Where(draft => draft.ReportReady).OrderByDescending(draft => draft.Number).FirstOrDefault();
        if (read is null)
            return;

        try
        {
            DraftMarks gathered;
            using (var scope = IPlatformApplication.Current!.Services.CreateScope())
            {
                gathered = await Task.Run(() => scope.ServiceProvider.GetRequiredService<ManuscriptMarks>()
                    .LoadAsync(read.Id, CancellationToken.None));
            }

            Folio.Domain.Revising.DocKind? kind = null;
            if (gathered.Marks.Count > 0)
            {
                try
                {
                    var token = await IPlatformApplication.Current!.Services.GetRequiredService<Folio.Android.Google.DeviceAccountTokenProvider>().GetAccessToken();
                    using var scope = IPlatformApplication.Current!.Services.CreateScope();
                    kind = await scope.ServiceProvider.GetRequiredService<ManuscriptMarks>().KindAsync(gathered.DocId, token, CancellationToken.None);
                }
                // Offline or signed out: the list still opens, and the fix screen says what's wrong.
                catch (Exception ex)
                {
                    MauiLog.Current?.Write("Folio", Microsoft.Extensions.Logging.LogLevel.Warning,
                        "MARKS couldn’t tell whether the manuscript is a Google Doc.", ex);
                }
            }

            marksSlot.Content = MarksRow(gathered, kind);
        }
        catch (Exception ex)
        {
            marksSlot.Content = Quiet("The marks couldn’t be gathered: " + Storyworthtelling.Diagnostics.PlainError.Describe(ex));
        }
    }

    // "41 marks, 6 settled · Open", the tiers under it; a manuscript from a file offers to become a Google Doc.
    private View MarksRow(DraftMarks gathered, Folio.Domain.Revising.DocKind? kind)
    {
        if (gathered.Marks.Count == 0)
            return Quiet("This draft’s report has no marks to fix.");

        var counts = Folio.Domain.Revising.MarkCounts.Of(gathered.Marks, gathered.SettledKeys);
        var row = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
            RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto)],
            ColumnSpacing = DesignTokens.Space.X3,
        };
        row.Add(new Label
        {
            Text = Folio.Domain.Revising.MarkWords.Summary(counts),
            FontFamily = "SerifSemibold",
            FontSize = PaperResources.Token<double>("HeadingSize"),
        }, 0, 0);
        row.Add(new Label { Text = Folio.Domain.Revising.MarkWords.Tiers(counts), Style = PaperResources.Token<Style>("SecondaryLabel") }, 0, 1);

        if (kind == Folio.Domain.Revising.DocKind.File)
        {
            var convert = new Button
            {
                Text = "Convert to a Google Doc",
                Style = PaperResources.Token<Style>("SecondaryButton"),
                HorizontalOptions = LayoutOptions.Start,
                Margin = new Thickness(0, DesignTokens.Space.X2, 0, 0),
            };
            var line = new Label { Text = "Edits need the manuscript as a Google Doc", Style = PaperResources.Token<Style>("SecondaryLabel") };
            convert.Clicked += (_, _) => _ = ConvertToDoc(gathered, convert, line);
            var block = new VerticalStackLayout { Children = { line, convert } };
            row.Add(block, 0, 2);
            Grid.SetColumnSpan(block, 2);
            return row;
        }

        var open = new Label
        {
            Text = "Open",
            FontFamily = "SansSemibold",
            FontSize = PaperResources.Token<double>("SecondarySize"),
            TextColor = PaperResources.Colour("ActionText"),
            VerticalOptions = LayoutOptions.Center,
            Padding = new Thickness(DesignTokens.Space.X3, DesignTokens.Space.X3, 0, DesignTokens.Space.X3),
        };
        SemanticProperties.SetDescription(open, "Open the marks");
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => _ = Navigation.PushAsync(new MarksPage(gathered.DraftId));
        open.GestureRecognizers.Add(tap);
        row.Add(open, 1, 0);
        Grid.SetRowSpan(open, 2);
        return row;
    }

    // Makes a Google Doc of the manuscript beside the file, then the row offers the marks.
    private async Task ConvertToDoc(DraftMarks gathered, Button convert, Label line)
    {
        var watch = MauiTapWatch.Action(FolioKeyActions.ConvertToDoc, TimeSpan.FromMinutes(1));
        convert.IsEnabled = false;
        line.Text = "Making a Google Doc of the manuscript beside it.";
        try
        {
            var token = await IPlatformApplication.Current!.Services.GetRequiredService<Folio.Android.Google.DeviceAccountTokenProvider>().GetAccessToken();
            using (var scope = IPlatformApplication.Current!.Services.CreateScope())
            {
                await scope.ServiceProvider.GetRequiredService<ManuscriptMarks>()
                    .ConvertAsync(gathered.DraftId, gathered.DocId, token, CancellationToken.None);
            }

            watch.Succeeded();
            await LoadMarks();
        }
        catch (Exception ex)
        {
            watch.Failed("the manuscript wasn’t converted");
            line.Text = "The Google Doc wasn’t made: " + Storyworthtelling.Diagnostics.PlainError.Describe(ex, "Google");
            convert.IsEnabled = true;
        }
    }

    private static Label Quiet(string text) => new() { Text = text, Style = PaperResources.Token<Style>("SecondaryLabel") };

    // A status sentence under the bar, per §8 — not a toast, and never an alert.
    private void Note(string sentence)
    {
        body.Add(new Label
        {
            Text = sentence,
            Style = PaperResources.Token<Style>("SecondaryLabel"),
            Margin = new Thickness(0, DesignTokens.Space.X4, 0, 0),
        });
    }

    private void Show(BookPageModel book)
    {
        body.Add(Hero(book));

        // Where the book sits in its series (R21): Folio's guess until the owner says. A tap opens the card.
        // The series bible (R26) opens from here too, to be read and corrected.
        if (record.InSeries)
        {
            body.Add(SectionLabel("Series"));
            if (record.Placement is not null)
            {
                placementLine.Text = this.placement!.Line;
                var change = new TapGestureRecognizer();
                change.Tapped += (_, _) => _ = ChoosePlacement();
                placementLine.GestureRecognizers.Add(change);
                body.Add(placementLine);
            }

            var bible = new Label
            {
                Text = "The series bible",
                FontSize = PaperResources.Token<double>("SecondarySize"),
                TextColor = PaperResources.Colour("ActionText"),
                Padding = new Thickness(0, DesignTokens.Space.X3),
            };
            var open = new TapGestureRecognizer();
            open.Tapped += (_, _) => _ = Navigation.PushAsync(new SeriesBiblePage(record.LatestDraftId));
            bible.GestureRecognizers.Add(open);
            body.Add(bible);
        }

        body.Add(SectionLabel("Readiness"));
        body.Add(Chart(book.Readiness));
        body.Add(Legend(book.Readiness));

        if (book.ScoresHeading is { } heading && book.Scores.Count > 0)
        {
            body.Add(SectionLabel(heading));
            foreach (var score in book.Scores)
            {
                body.Add(Score(score, last: ReferenceEquals(score, book.Scores[^1]), Ask(score)));
            }
        }

        // The report's marks, to fix in the Doc from the phone (the Folio card, board 1): shown once a draft's
        // report is ready, filled in as they are gathered.
        if (record.Drafts.Any(draft => draft.ReportReady))
        {
            body.Add(SectionLabel("Marks"));
            marksSlot.Content = Quiet("Gathering the marks.");
            body.Add(marksSlot);
        }

        body.Add(outlinesSlot);

        body.Add(SectionLabel("Drafts"));
        foreach (var row in book.Rows)
        {
            body.Add(Row(row, last: ReferenceEquals(row, book.Rows[^1])));
        }
    }

    // The volume itself, cover-out, with what is known about it beside it.
    private static View Hero(BookPageModel book)
    {
        var row = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star)],
            ColumnSpacing = 16,
        };

        var cover = new FlatBook(book.Title, book.Jacket, 104, 130, tilt: 0, lettered: book.JacketLettered)
        {
            VerticalOptions = LayoutOptions.Start,
        };

        var meta = new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.Start,
            Children =
            {
                new Label { Text = book.Standing, FontFamily = "SerifSemibold", FontSize = PaperResources.Token<double>("HeadingSize"), LineHeight = 1.2 },
                new Label
                {
                    Text = book.Drafts,
                    FontSize = PaperResources.Token<double>("SecondarySize"),
                    TextColor = PaperResources.Colour("InkSoft"),
                    Margin = new Thickness(0, 4, 0, 0),
                },
                new Label
                {
                    Text = book.Measure,
                    FontSize = PaperResources.Token<double>("SecondarySize"),
                    TextColor = PaperResources.Colour("InkSoft"),
                    Margin = new Thickness(0, 8, 0, 0),
                },
            },
        };

        row.Children.Add(cover);
        row.Children.Add(meta);
        Grid.SetColumn(cover, 0);
        Grid.SetColumn(meta, 1);
        return row;
    }

    private static View Chart(IReadOnlyList<DraftFindings> readiness)
    {
        var chart = new GraphicsView
        {
            Drawable = new ReadinessChartDrawable
            {
                Plot = ReadinessChart.Plot(readiness),
                Labels = TierNames.ToDictionary(
                    entry => entry.Key,
                    entry => $"{entry.Value} {Latest(readiness, entry.Key)}"),
            },
            HeightRequest = ReadinessChartDrawable.FrameHeight,
            Margin = new Thickness(0, 12, 0, 0),
            InputTransparent = true,
        };

        // The chart in one sentence for a screen reader (§17, audit W9.3): how many drafts, and the latest counts.
        SemanticProperties.SetDescription(chart,
            $"Findings across {readiness.Count} {(readiness.Count == 1 ? "draft" : "drafts")}; latest: "
            + string.Join(", ", TierNames.Select(entry => $"{entry.Value} {Latest(readiness, entry.Key)}")) + ".");
        return chart;
    }

    // The name at a line's end carries its latest count, as the frame prints it: "Must 5".
    private static int Latest(IReadOnlyList<DraftFindings> readiness, ReadinessTier tier) =>
        readiness.Count > 0 && readiness[^1].Counts.TryGetValue(tier, out var count) ? count : 0;

    /// <summary>
    /// A legend as well as the direct labels. §17 exempts this single-owner suite from colourblind
    /// redundancy on screen; both are here anyway, because a name beside a line costs nothing and
    /// survives any vision.
    /// </summary>
    private static View Legend(IReadOnlyList<DraftFindings> readiness)
    {
        var row = new HorizontalStackLayout { Spacing = 12, Margin = new Thickness(0, 8, 0, 0) };

        foreach (var tier in Enum.GetValues<ReadinessTier>())
        {
            if (!readiness.Any(draft => draft.Counts.ContainsKey(tier)))
            {
                continue;
            }

            row.Children.Add(new HorizontalStackLayout
            {
                Spacing = 4,
                Children =
                {
                    new Border
                    {
                        WidthRequest = 9,
                        HeightRequest = 9,
                        StrokeThickness = 0,
                        BackgroundColor = ReadinessChartDrawable.InkFor(tier),
                        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = Storyworthtelling.Maui.DesignTokens.Shape.RadiusCard },
                        VerticalOptions = LayoutOptions.Center,
                    },
                    new Label
                    {
                        Text = TierNames[tier],
                        FontSize = PaperResources.Token<double>("LabelSize"),
                        TextColor = PaperResources.Colour("InkSoft"),
                        VerticalOptions = LayoutOptions.Center,
                    },
                },
            });
        }

        return row;
    }

    // One reader: the name and its question, the score and how it moved, and the sentence saying why.
    // The chip under a reader's score that opens its conversation (the Folio card, board 1).
    private Button Ask(ScoreRow row)
    {
        var reader = Folio.Domain.Reading.PersonaCatalogue.ById(row.PersonaId);
        var chip = new Button
        {
            Text = $"Ask {Folio.Domain.Asking.ReaderAsk.FirstName(reader)}",
            Style = PaperResources.Token<Style>("SecondaryButton"),
            HorizontalOptions = LayoutOptions.Start,
            Margin = new Thickness(0, DesignTokens.Space.X2, 0, 0),
        };
        var scored = record.Drafts.FirstOrDefault(draft => draft.Number == record.ScoredDraftNumber);
        chip.IsEnabled = scored is not null;
        chip.Clicked += (_, _) =>
        {
            if (scored is not null)
                _ = Navigation.PushAsync(new ReaderPage(scored.Id, row.PersonaId, scored.Number, row.AskLine));
        };
        return chip;
    }

    private static View Score(ScoreRow row, bool last, View ask)
    {
        var line = new Grid
        {
            ColumnDefinitions =
            [
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Auto),
            ],
            ColumnSpacing = 12,
        };
        var who = new Label { Text = row.Name, FontFamily = "SerifSemibold", FontSize = PaperResources.Token<double>("HeadingSize") };
        var number = new Label
        {
            Text = row.Line,
            Style = PaperResources.Token<Style>("MonoLabel"),
            FontSize = PaperResources.Token<double>("LabelSize"),
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Center,
        };
        line.Children.Add(who);
        Grid.SetColumn(who, 0);

        // The reader's scores across drafts (R13, R37), beside today's, once there are two to join.
        if (row.History.Count >= 2)
        {
            var trend = new GraphicsView
            {
                Drawable = new ScoreTrendDrawable { History = row.History },
                WidthRequest = ScoreTrendDrawable.Width,
                HeightRequest = ScoreTrendDrawable.Height,
                VerticalOptions = LayoutOptions.Center,
                InputTransparent = true,
            };
            line.Children.Add(trend);
            Grid.SetColumn(trend, 1);
        }

        line.Children.Add(number);
        Grid.SetColumn(number, 2);

        var stack = new VerticalStackLayout
        {
            Padding = new Thickness(0, 12),
            Children =
            {
                line,
                new Label { Text = row.Question, FontSize = PaperResources.Token<double>("LabelSize"), TextColor = PaperResources.Colour("InkSoft") },
                new Label
                {
                    Text = row.Reason,
                    FontSize = PaperResources.Token<double>("SecondarySize"),
                    TextColor = PaperResources.Colour("InkSoft"),
                    Margin = new Thickness(0, 4, 0, 0),
                },
                ask,
            },
        };

        return last
            ? stack
            : new VerticalStackLayout
            {
                Children =
                {
                    stack,
                    new BoxView { HeightRequest = DesignTokens.Shape.HairlineDp, Color = PaperResources.Colour("Hairline") },
                },
            };
    }

    private static View SectionLabel(string text) => new Label
    {
        Text = text,
        FontFamily = "SansSemibold",
        FontSize = PaperResources.Token<double>("LabelSize"),
        TextColor = PaperResources.Colour("InkSoft"),
        Margin = new Thickness(0, 24, 0, 8),
    };

    // A draft: its number, when it arrived, and how long it was. The count is monospaced and
    // tabular so the column reads down as numbers rather than as words that happen to be digits.
    private View Row(DraftRow row, bool last)
    {
        var line = new Grid
        {
            ColumnDefinitions =
            [
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
            ],
            ColumnSpacing = 12,
            Padding = new Thickness(0, 12),
        };

        var number = new Label { Text = row.Number.ToString(), FontFamily = "SerifSemibold", FontSize = PaperResources.Token<double>("HeadingSize") };
        var date = new Label
        {
            Text = row.Date,
            FontSize = PaperResources.Token<double>("LabelSize"),
            TextColor = PaperResources.Colour("InkSoft"),
            VerticalOptions = LayoutOptions.End,
        };
        var words = new Label
        {
            Text = row.Words,
            Style = PaperResources.Token<Style>("MonoLabel"),
            FontSize = PaperResources.Token<double>("LabelSize"),
            TextColor = PaperResources.Colour("InkSoft"),
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.End,
        };

        var mark = new Label
        {
            FontSize = PaperResources.Token<double>("LabelSize"),
            TextColor = PaperResources.Colour("InkSoft"),
            VerticalOptions = LayoutOptions.Center,
        };
        marks[row.Id] = mark;
        var pick = new TapGestureRecognizer();
        pick.Tapped += (_, _) => SelectDraft(row.Id);
        line.GestureRecognizers.Add(pick);

        var label = new HorizontalStackLayout { Spacing = 8, Children = { number, mark } };
        line.Children.Add(label);
        line.Children.Add(date);
        line.Children.Add(words);
        Grid.SetColumn(label, 0);
        Grid.SetColumn(date, 1);
        Grid.SetColumn(words, 2);

        if (last)
        {
            return line;
        }

        return new VerticalStackLayout
        {
            Children =
            {
                line,
                new BoxView
                {
                    HeightRequest = DesignTokens.Shape.HairlineDp,
                    Color = PaperResources.Colour("Hairline"),
                },
            },
        };
    }
}
