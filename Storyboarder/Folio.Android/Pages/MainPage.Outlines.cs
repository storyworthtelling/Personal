using Folio.Domain.Diagnostics;
using Folio.Domain.Outlines;
using Folio.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;
using Storyworthtelling.Folds;
using Storyworthtelling.Maui;
using Storyworthtelling.Maui.Diagnostics;

namespace Folio.Android.Pages;

/// <summary>
/// The outlines on the desk (the Folio card, board 8, the owner's approved mock-up): each a manila folder, since
/// an outline has no jacket until it is a manuscript, with a card beside it saying what it is for and how far
/// the reading has got. A tap offers what can be done with it.
/// </summary>
public partial class MainPage
{
    private const string OpenOutlineAction = "Open the outline’s page";
    private const string OpenReadingAction = "Open the reading";
    private const string NewOutlineAction = "Start a new outline…";
    private const string PutAwayAction = "Put it away";
    private const string StopReadingAction = "Stop reading";
    private const string ReadAgainAction = "Start reading again";

    private View FolderRow(OutlineView outline, int index)
    {
        var lines = new List<View>
        {
            new Label
            {
                Text = $"{outline.Home.ForLine} · {OutlineProgress.Pages(outline.WordCount)}",
                FontFamily = "SerifSemibold", FontSize = PaperResources.Token<double>("HeadingSize"), LineHeight = 1.15,
            },
            new Label
            {
                Text = outline.Active && !outline.NeedsYou ? OutlineProgress.Detail(outline.Parts) : outline.Status,
                FontSize = PaperResources.Token<double>("SecondarySize"),
                TextColor = PaperResources.Colour(outline.NeedsYou ? "ProblemMark" : "InkBlue"),
                Margin = new Thickness(0, DesignTokens.Space.X2, 0, 0),
            },
        };
        if (outline.Problem is { } problem)
        {
            lines.Add(new Label
            {
                Text = problem,
                FontSize = PaperResources.Token<double>("LabelSize"),
                TextColor = PaperResources.Colour("ProblemMark"),
                Margin = new Thickness(0, DesignTokens.Space.X2, 0, 0),
            });
        }

        var card = DeskPaper.Card([.. lines]);
        card.Rotation = CardTilts[index % CardTilts.Length];
        card.VerticalOptions = LayoutOptions.Start;

        var folder = OutlineFolder.Build(outline.Title);
        folder.VerticalOptions = LayoutOptions.Start;
        SemanticProperties.SetDescription(folder, $"{outline.Title}, an outline");
        SemanticProperties.SetHint(folder, "Opens what you can do with it");
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => ShowOutlineActions(outline);
        folder.GestureRecognizers.Add(tap);

        var grid = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star)],
            ColumnSpacing = DesignTokens.Space.X4,
            Margin = new Thickness(0, DesignTokens.Space.X4, 0, 0),
        };
        grid.Children.Add(folder);
        grid.Children.Add(card);
        Grid.SetColumn(card, 1);
        return grid;
    }

    private void ShowOutlineActions(OutlineView outline)
    {
        var actions = new List<CardAction>();
        void Offer(string label, string glyph, ActionWeight weight = ActionWeight.Normal) =>
            actions.Add(new CardAction(label, glyph, weight, () => ChoseForOutline(label, outline)));

        var read = outline.Stage == Folio.Domain.Model.OutlineStage.Read;
        if (outline.NeedsYou)
            Offer(RetryAction, Glyphs.Again, ActionWeight.Primary);
        Offer(OpenOutlineAction, Glyphs.Book, read ? ActionWeight.Primary : ActionWeight.Normal);
        if (outline.PdfPath is not null)
            Offer(OpenReadingAction, Glyphs.Page);
        if (read)
            Offer(NewOutlineAction, Glyphs.NewPage);
        if (outline.CanPutAway)
            Offer(PutAwayAction, Glyphs.Shelve);
        if (outline.Active)
            Offer(StopReadingAction, Glyphs.Stop);
        else if (!read)
            Offer(ReadAgainAction, Glyphs.Again);
        Offer(DeleteAction, Glyphs.Bin, ActionWeight.Quiet);

        Present(ActionCard.Build(outline.Title, $"{outline.Home.ForLine}\n{outline.Status}", actions, Dismiss));
    }

    private async void ChoseForOutline(string label, OutlineView outline) =>
        await Storyworthtelling.Maui.State.GuardedWork.Run(Folds, "outline-act", "That didn’t happen", async () =>
        {
            switch (label)
            {
                case OpenOutlineAction:
                    await Navigation.PushAsync(new OutlinePage(outline));
                    break;
                case OpenReadingAction:
                    if (!await ReportFile.OpenOutlineAsync(outline.PdfPath, outline.Title))
                        LastRunLabel.Text = "That reading isn’t on this phone.";
                    break;
                case NewOutlineAction:
                    await Navigation.PushAsync(OutlinePage.NewOutline(outline));
                    break;
                case RetryAction or ReadAgainAction:
                    await MauiTapWatch.RunAsync(MauiTapWatch.Action(FolioKeyActions.Retry, TimeSpan.FromSeconds(30)), async () =>
                    {
                        await WithOutlines(service => service.RetryAsync(outline.Id, CancellationToken.None));
                        PipelineWorker.RunNow(global::Android.App.Application.Context);
                    });
                    break;
                case StopReadingAction:
                    await WithOutlines(service => service.StopAsync(outline.Id, CancellationToken.None));
                    break;
                case PutAwayAction:
                    await WithOutlines(service => service.PutAwayAsync(outline.Id, away: true, CancellationToken.None));
                    OfferUndo($"“{outline.Title}” is on its book’s page",
                        () => _ = Undo(service => service.PutAwayAsync(outline.Id, away: false, CancellationToken.None)));
                    break;
                case DeleteAction:
                    await WithOutlines(service => service.HideAsync(outline.Id, hidden: true, CancellationToken.None));
                    var reversed = false;
                    OfferUndo($"“{outline.Title}” deleted", () =>
                    {
                        reversed = true;
                        _ = Undo(service => service.HideAsync(outline.Id, hidden: false, CancellationToken.None));
                    });
                    CommitUnlessUndone(() => reversed,
                        () => WithOutlines(service => service.DeleteAsync(outline.Id, CancellationToken.None)));
                    break;
            }

            await RefreshAsync();
        });

    private async Task Undo(Func<OutlineService, Task> back)
    {
        await WithOutlines(back);
        await RefreshAsync();
    }

    private static async Task WithOutlines(Func<OutlineService, Task> work)
    {
        using var scope = IPlatformApplication.Current!.Services.CreateScope();
        await work(scope.ServiceProvider.GetRequiredService<OutlineService>());
    }
}
