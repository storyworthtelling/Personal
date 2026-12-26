using Microsoft.Extensions.DependencyInjection;
using Folio.Domain.Readiness;
using Folio.Domain.Revising;
using Folio.Infrastructure.Services;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Maui;

namespace Folio.Android.Pages;

/// <summary>
/// The marks on the phone (the Folio card, board 4, the owner's approved mock-up): the same marks the report
/// prints, by chapter, each with its severity's colour down its side, who raised it, what it says and the passage
/// it is on, filtered from the chips. A mark fixed in the Doc is settled and struck through; settling is only a
/// note on this phone (<see cref="ManuscriptMarks"/>). A tap opens the passage (board 5); Start with the first
/// opens the first open mark the chips show.
/// </summary>
public sealed class MarksPage : FolioBinderPage
{
    private static readonly (ReadinessTier Tier, string Word)[] Chips =
    [
        (ReadinessTier.Must, "Must"),
        (ReadinessTier.Should, "Should"),
        (ReadinessTier.Consider, "Could"),
    ];

    private readonly Guid draftId;
    private readonly VerticalStackLayout body = new() { Spacing = DesignTokens.Space.X1 };
    private readonly Label quiet = new() { Style = PaperResources.Token<Style>("SecondaryLabel") };
    private readonly Label problem = new() { Style = PaperResources.Token<Style>("ErrorLabel"), IsVisible = false };
    private readonly FlexLayout chips = new() { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, Margin = new Thickness(0, DesignTokens.Space.X3, 0, 0) };
    private readonly VerticalStackLayout list = new();
    private readonly Button start = new() { Text = "Start with the first", IsEnabled = false };
    private readonly Button chapters = new() { Text = "Open a chapter", Style = PaperResources.Token<Style>("SecondaryButton"), IsEnabled = false };
    private readonly HashSet<ReadinessTier> tiers = [];
    private bool settledOnly;
    private DraftMarks? draft;

    public MarksPage(Guid draftId)
    {
        this.draftId = draftId;
        quiet.Text = "Gathering the marks.";
        body.Add(quiet);
        body.Add(problem);
        body.Add(chips);
        body.Add(list);
        Content = new ScrollView { Padding = PaperResources.Token<Thickness>("ScreenPadding"), Content = body };

        Wrap(FolioArea.Shelf, "Marks");
        start.Clicked += (_, _) => Open(null);
        chapters.Clicked += (_, _) =>
        {
            if (draft is not null)
                _ = Navigation.PushAsync(new ChaptersPage(draft));
        };
        SetBar(chapters, start);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            using (var scope = IPlatformApplication.Current!.Services.CreateScope())
            {
                draft = await Task.Run(() => scope.ServiceProvider.GetRequiredService<ManuscriptMarks>()
                    .LoadAsync(draftId, CancellationToken.None));
            }

            problem.IsVisible = false;
            chapters.IsEnabled = true;
            Show();
        }
        catch (Exception ex)
        {
            problem.Text = "The marks couldn’t be gathered: " + PlainError.Describe(ex);
            problem.IsVisible = true;
        }
    }

    private MarkFilter Filter => new(tiers.ToHashSet(), settledOnly);

    private void Show()
    {
        if (draft is null)
            return;

        var settled = draft.SettledKeys;
        var counts = MarkCounts.Of(draft.Marks, settled);
        quiet.Text = MarkWords.Quiet(draft.DraftNumber, counts);

        chips.Children.Clear();
        foreach (var (tier, word) in Chips)
        {
            var count = tier switch { ReadinessTier.Must => counts.Must, ReadinessTier.Should => counts.Should, _ => counts.Could };
            chips.Children.Add(Chip($"{word} {Storyworthtelling.Time.Quantities.Number(count)}", tiers.Contains(tier), () =>
            {
                if (!tiers.Remove(tier))
                    tiers.Add(tier);
                Show();
            }));
        }
        chips.Children.Add(Chip($"Settled {Storyworthtelling.Time.Quantities.Number(counts.Settled)}", settledOnly, () =>
        {
            settledOnly = !settledOnly;
            Show();
        }));

        list.Children.Clear();
        var shown = MarkList.Filter(draft.Marks, Filter, settled);
        var chapter = -1;
        foreach (var mark in shown)
        {
            if (mark.Chapter != chapter)
            {
                chapter = mark.Chapter;
                list.Add(new Label
                {
                    Text = MarkList.Heading(chapter, draft.Chapters),
                    FontFamily = "SerifSemibold",
                    FontSize = PaperResources.Token<double>("HeadingSize"),
                    Margin = new Thickness(0, DesignTokens.Space.X4, 0, DesignTokens.Space.X1),
                });
            }

            list.Add(Row(mark, draft.Settled.TryGetValue(mark.Key, out var at) ? at : null));
        }

        if (shown.Count == 0)
        {
            list.Add(new Label
            {
                Text = draft.Marks.Count == 0 ? "This draft’s report has no marks to fix." : "No marks match the chips that are on.",
                Style = PaperResources.Token<Style>("SecondaryLabel"),
                Margin = new Thickness(0, DesignTokens.Space.X4, 0, 0),
            });
        }

        start.IsEnabled = MarkList.NextOpen(shown, null, settled) is not null;
    }

    // One mark: its severity down its side, who and what, then the passage, or when it was settled.
    private View Row(PhoneMark mark, DateTimeOffset? settledAt)
    {
        var words = new VerticalStackLayout { Spacing = DesignTokens.Space.X1 };
        words.Add(new Label
        {
            Text = mark.Who,
            FontFamily = "SansSemibold",
            FontSize = PaperResources.Token<double>("LabelSize"),
            TextColor = PaperResources.Colour("InkSoft"),
        });
        words.Add(new Label
        {
            Text = mark.Note,
            FontSize = PaperResources.Token<double>("SecondarySize"),
            TextDecorations = settledAt is null ? TextDecorations.None : TextDecorations.Strikethrough,
        });
        words.Add(new Label
        {
            Text = settledAt is { } at ? MarkWords.Settled(at, TimeZoneInfo.Local)
                : mark.OnAPassage ? $"“{mark.Passage}”" : "About the whole chapter",
            FontFamily = settledAt is null && mark.OnAPassage ? "Serif" : "Sans",
            FontSize = PaperResources.Token<double>("LabelSize"),
            TextColor = PaperResources.Colour("InkSoft"),
        });

        var row = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(DesignTokens.Space.X1), new ColumnDefinition(GridLength.Star)],
            RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto)],
            ColumnSpacing = DesignTokens.Space.X3,
            Opacity = settledAt is null ? 1 : 0.55,
        };
        var rule = new BoxView { HeightRequest = DesignTokens.Shape.HairlineDp, Color = PaperResources.Colour("Hairline") };
        row.Add(rule);
        Grid.SetColumnSpan(rule, 2);
        var side = new BoxView { Color = SeverityInk(mark.Severity), Margin = new Thickness(0, DesignTokens.Space.X2) };
        row.Add(side, 0, 1);
        row.Add(new ContentView { Content = words, Padding = new Thickness(0, DesignTokens.Space.X2) }, 1, 1);

        SemanticProperties.SetDescription(row, $"{MarkWords.TierWord(mark.Severity)}: {mark.Who}. {mark.Note}");
        if (mark.OnAPassage)
        {
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => Open(mark.Key);
            row.GestureRecognizers.Add(tap);
        }

        return row;
    }

    private View Chip(string text, bool on, Action toggle)
    {
        var chip = new Border
        {
            Style = PaperResources.Token<Style>("PhaseChip"),
            Margin = new Thickness(0, 0, DesignTokens.Space.X2, DesignTokens.Space.X2),
            Content = new Label { Text = text, FontFamily = "SansSemibold", FontSize = PaperResources.Token<double>("LabelSize") },
        };
        PaperMaterials.Highlight(chip, FolioAreas.Identity, on);
        SemanticProperties.SetDescription(chip, $"{text}, {(on ? "on" : "off")}");
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => toggle();
        chip.GestureRecognizers.Add(tap);
        return chip;
    }

    // Opens the fix screen on a mark, or the first open one the chips show.
    private void Open(string? key)
    {
        if (draft is null)
            return;
        var shown = MarkList.Filter(draft.Marks, Filter, draft.SettledKeys);
        var first = key ?? MarkList.NextOpen(shown, null, draft.SettledKeys)?.Key;
        if (first is not null)
            _ = Navigation.PushAsync(new MarkFixPage(draft, shown, Filter, first));
    }

    /// <summary>The report's severity colours: rose for must, ochre for should, the muted ink for could.</summary>
    public static Color SeverityInk(ReadinessTier tier) => tier switch
    {
        ReadinessTier.Must => PaperResources.Colour("ProblemMark"),
        ReadinessTier.Should => PaperResources.Colour("CautionMark"),
        _ => PaperResources.Colour("InkMuted"),
    };
}
