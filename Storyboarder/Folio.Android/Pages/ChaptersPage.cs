using Microsoft.Extensions.DependencyInjection;
using Folio.Android.Google;
using Folio.Domain.Revising;
using Folio.Infrastructure.Services;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Maui;

namespace Folio.Android.Pages;

/// <summary>
/// The book's chapters as the Google Doc holds them today (the Folio card, board 6), each with how many of its
/// marks are open. A tap opens the chapter to be edited freely (<see cref="ChapterEditorPage"/>). The Doc is read
/// again each time the page shows, so a chapter just edited is listed as it now is.
/// </summary>
public sealed class ChaptersPage : FolioBinderPage
{
    private readonly DraftMarks draft;
    private readonly VerticalStackLayout body = new();
    private readonly Label status = new() { Style = PaperResources.Token<Style>("StatusLine") };
    private readonly Label problem = new() { Style = PaperResources.Token<Style>("ErrorLabel"), IsVisible = false };
    private readonly VerticalStackLayout rows = new();
    private OpenedChapters? opened;
    private bool loading;

    public ChaptersPage(DraftMarks draft)
    {
        this.draft = draft;
        body.Add(status);
        body.Add(problem);
        body.Add(rows);
        Content = new ScrollView { Padding = PaperResources.Token<Thickness>("ScreenPadding"), Content = body };
        Wrap(FolioArea.Shelf, "Chapters");
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _ = Load();
    }

    private async Task Load()
    {
        if (loading)
            return;
        loading = true;
        status.Text = opened is null ? "Opening the Google Doc." : string.Empty;
        try
        {
            var token = await IPlatformApplication.Current!.Services.GetRequiredService<DeviceAccountTokenProvider>().GetAccessToken();
            using var scope = IPlatformApplication.Current.Services.CreateScope();
            var marks = scope.ServiceProvider.GetRequiredService<ManuscriptMarks>();
            if (await marks.KindAsync(draft.DocId, token, CancellationToken.None) != DocKind.GoogleDoc)
            {
                rows.Children.Clear();
                status.Text = "Edits need the manuscript as a Google Doc.";
                return;
            }

            // Settled marks can change on the fix screen meanwhile, so the draft is read again with the Doc.
            var fresh = await Task.Run(() => marks.LoadAsync(draft.DraftId, CancellationToken.None));
            opened = await Task.Run(() => marks.ChaptersAsync(fresh, token, CancellationToken.None));
            problem.IsVisible = false;
            status.Text = string.Empty;
            Show(fresh);
        }
        catch (Exception ex)
        {
            status.Text = string.Empty;
            problem.Text = "The Doc couldn’t be opened: " + PlainError.Describe(ex, "Google");
            problem.IsVisible = true;
        }
        finally
        {
            loading = false;
        }
    }

    private void Show(DraftMarks fresh)
    {
        rows.Children.Clear();
        foreach (var row in opened!.Rows)
            rows.Add(Row(fresh, opened.Doc, row));
    }

    private View Row(DraftMarks fresh, DocText doc, ChapterRow row)
    {
        var words = new VerticalStackLayout
        {
            Padding = new Thickness(0, DesignTokens.Space.X3),
            Spacing = DesignTokens.Space.X1,
            Children =
            {
                new Label
                {
                    Text = ChapterWords.Title(row.Heading),
                    FontFamily = "SerifSemibold",
                    FontSize = PaperResources.Token<double>("BodySize"),
                },
                new Label { Text = ChapterWords.OpenMarks(row.OpenMarks), Style = PaperResources.Token<Style>("SecondaryLabel") },
            },
        };
        var cell = new VerticalStackLayout
        {
            Children = { words, new BoxView { HeightRequest = DesignTokens.Shape.HairlineDp, Color = PaperResources.Colour("Hairline") } },
        };
        SemanticProperties.SetDescription(cell, $"{ChapterWords.Title(row.Heading)}, {ChapterWords.OpenMarks(row.OpenMarks)}");
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => _ = Navigation.PushAsync(new ChapterEditorPage(fresh, doc, row));
        cell.GestureRecognizers.Add(tap);
        return cell;
    }
}
