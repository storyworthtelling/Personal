using Folio.Domain.Diagnostics;
using Folio.Domain.Model;
using Folio.Domain.Outlines;
using Folio.Domain.Reading;
using Folio.Infrastructure.Persistence;
using Folio.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Maui;
using Storyworthtelling.Maui.Diagnostics;
using Storyworthtelling.Maui.Views;

namespace Folio.Android.Pages;

/// <summary>
/// One outline's reading on the phone (the Folio card, board 9, the owner's approved mock-up): the five parts,
/// each with its one-word verdict and one sentence, and on a later outline what moved. The whole reading is the
/// printed one, which the bar opens. Any reader can be asked about the outline from here.
/// </summary>
public sealed class OutlinePage : FolioBinderPage
{
    private readonly VerticalStackLayout body = new();
    private readonly Label problem = new() { Style = PaperResources.Token<Style>("ErrorLabel"), IsVisible = false };
    private readonly Button open = new() { Text = "Open the reading" };
    private readonly Button another = new() { Text = "New outline", Style = PaperResources.Token<Style>("SecondaryButton") };
    private OutlineView outline;
    private IDispatcherTimer? timer;
    private long shownAtSave;

    public OutlinePage(OutlineView outline)
    {
        this.outline = outline;
        Content = new ScrollView
        {
            Padding = PaperResources.Token<Thickness>("ScreenPadding"),
            Content = new VerticalStackLayout { Children = { body, problem } },
        };
        Wrap(FolioArea.Shelf, outline.Title);
        open.Clicked += (_, _) => _ = Open();
        another.Clicked += (_, _) => _ = Navigation.PushAsync(NewOutline(this.outline));
        SetBar(another, open);
        Show();
    }

    /// <summary>The page that picks the next outline of the same book.</summary>
    public static NewProjectPage NewOutline(OutlineView previous)
    {
        var page = IPlatformApplication.Current!.Services.GetRequiredService<NewProjectPage>();
        page.PreviousOutlineId = previous.Id;
        page.PreviousTitle = previous.Title;
        return page;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _ = Reload();
        if (!outline.Active)
            return;

        // Looks again only when the worker has saved something, as the desk does.
        timer = Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(5);
        timer.Tick += (_, _) =>
        {
            if (FolioSaves.Count != shownAtSave)
                _ = Reload();
        };
        timer.Start();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        timer?.Stop();
        timer = null;
    }

    private async Task Reload()
    {
        try
        {
            shownAtSave = FolioSaves.Count;
            OutlineView? now;
            using (var scope = IPlatformApplication.Current!.Services.CreateScope())
                now = await scope.ServiceProvider.GetRequiredService<OutlineService>().GetAsync(outline.Id, CancellationToken.None);
            if (now is null)
                return;
            outline = now;
            Show();
        }
        catch (Exception ex)
        {
            Say("The outline couldn’t be opened: " + PlainError.Describe(ex));
        }
    }

    private void Show()
    {
        body.Clear();
        body.Add(new Label { Text = outline.Quiet(TimeZoneInfo.Local), Style = PaperResources.Token<Style>("SecondaryLabel") });
        if (outline.Stage != OutlineStage.Read)
            body.Add(new Label { Text = outline.Status, Style = PaperResources.Token<Style>("StatusLine") });
        if (outline.Problem is { } wrong)
            body.Add(new Label { Text = wrong, Style = PaperResources.Token<Style>("ErrorLabel") });

        foreach (var read in outline.Reading.OrderBy(read => read.Part))
            body.Add(Row(read));

        if (outline.Stage == OutlineStage.Read)
        {
            var ask = new Button
            {
                Text = "Ask a reader about it",
                Style = PaperResources.Token<Style>("SecondaryButton"),
                HorizontalOptions = LayoutOptions.Start,
                Margin = new Thickness(0, DesignTokens.Space.X4, 0, 0),
            };
            ask.Clicked += (_, _) => _ = Ask();
            body.Add(ask);
        }

        open.IsEnabled = outline.PdfPath is not null;
        another.IsEnabled = outline.Stage == OutlineStage.Read;
    }

    private View Row(OutlineRead read)
    {
        var ink = PaperResources.Colour(read.Standing switch
        {
            OutlineStanding.Good => "ActionText",
            OutlineStanding.Work => "CautionMark",
            _ => "ProblemText",
        });
        var verdict = new Border
        {
            Style = PaperResources.Token<Style>("PhaseChip"),
            VerticalOptions = LayoutOptions.Center,
            Content = new Label
            {
                Text = OutlineWords.Verdict(read.Part, read.Standing),
                FontFamily = "SansSemibold",
                FontSize = PaperResources.Token<double>("LabelSize"),
                TextColor = ink,
            },
        };
        var top = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)] };
        top.Children.Add(new Label
        {
            Text = read.Part.ToString(),
            FontFamily = "SerifSemibold",
            FontSize = PaperResources.Token<double>("HeadingSize"),
            VerticalOptions = LayoutOptions.Center,
        });
        top.Children.Add(verdict);
        Grid.SetColumn(verdict, 1);

        var stack = new VerticalStackLayout
        {
            Padding = new Thickness(0, DesignTokens.Space.X3),
            Spacing = DesignTokens.Space.X1,
            Children =
            {
                top,
                new Label { Text = read.Line, FontSize = PaperResources.Token<double>("SecondarySize"), TextColor = PaperResources.Colour("InkSoft") },
            },
        };
        if (outline.Moved(read) is { } moved)
            stack.Add(new Label { Text = moved, FontSize = PaperResources.Token<double>("LabelSize"), TextColor = PaperResources.Colour("InkSoft") });
        return new VerticalStackLayout
        {
            Children = { stack, new BoxView { HeightRequest = DesignTokens.Shape.HairlineDp, Color = PaperResources.Colour("Hairline") } },
        };
    }

    private async Task Ask()
    {
        var picked = await PaperCards.Choose(this, "Ask a reader", "Each answers in its own voice, about the outline.",
            [.. PersonaCatalogue.Readers.Select(Name)]);
        if (PersonaCatalogue.Readers.FirstOrDefault(reader => Name(reader) == picked) is { } chosen)
            await Navigation.PushAsync(ReaderPage.ForOutline(outline, chosen));
    }

    private static string Name(Persona reader) =>
        reader.ReaderName is { } name ? $"{name} · {reader.Name}" : reader.Name;

    private async Task Open()
    {
        var watch = MauiTapWatch.Action(FolioKeyActions.OpenReport, TimeSpan.FromSeconds(15));
        try
        {
            if (await ReportFile.OpenOutlineAsync(outline.PdfPath, outline.Title))
            {
                watch.Succeeded();
                return;
            }
            watch.Failed("the reading isn’t on this phone");
            Say(outline.InDrive ? "The reading isn’t on this phone. It is in Drive, beside the outline." : "The reading isn’t on this phone.");
        }
        catch (Exception ex)
        {
            watch.Failed("the reading didn’t open");
            Say("The reading didn’t open: " + PlainError.Describe(ex));
        }
    }

    private void Say(string sentence)
    {
        problem.Text = sentence;
        problem.IsVisible = true;
    }
}
