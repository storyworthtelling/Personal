using Folio.Android.Google;
using Folio.Domain.Diagnostics;
using Folio.Domain.Outlines;
using Folio.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Maui.Diagnostics;
using Storyworthtelling.Maui.Views;

namespace Folio.Android.Pages;

/// <summary>
/// Adding an outline (the Folio card, board 7, the owner's approved mock-up). The same Drive list picks it; once
/// picked, the list gives way to where it came from and which book Folio thinks it is for, and Change picks
/// another. Nothing is stored or spent until "Read the outline".
/// </summary>
public partial class NewProjectPage
{
    private const string Manuscript = "A manuscript";
    private const string AnOutline = "An outline";

    private bool outlineMode;
    private FetchedOutline? fetched;
    private OutlineHome? home;
    private PaperSegmented? kind;

    // The switch, for a plain new project; a later outline of a book is an outline without being asked.
    private void ChooseKind()
    {
        if (PreviousOutlineId is not null)
        {
            HeaderText = string.IsNullOrWhiteSpace(PreviousTitle) ? "New outline" : $"New outline of “{PreviousTitle}”";
            Title = "New outline";
            SetOutline(true);
            return;
        }

        if (kind is not null)
            return;
        HeaderText = "Something new";
        kind = new PaperSegmented([Manuscript, AnOutline], Manuscript, fillWidth: true);
        kind.Picked += picked => SetOutline(picked == AnOutline);
        KindSlot.Add(kind);
        KindSlot.IsVisible = true;
    }

    private void SetOutline(bool outline)
    {
        if (outline != outlineMode)
        {
            outlineMode = outline;
            selected = null;
            Status(string.Empty);
        }
        ArtStyleLabel.IsVisible = !outline;
        ArtStyleEntry.IsVisible = !outline;
        ShowPicked(outline ? fetched : null);
    }

    // The two faces of the page: the Drive list, or what was picked from it.
    private void ShowPicked(FetchedOutline? picked)
    {
        fetched = picked;
        var chosen = picked is not null;
        OutlineChoice.IsVisible = chosen;
        DocsList.IsVisible = !chosen;
        FolderRow.IsVisible = !chosen;
        RefreshButton.Text = chosen ? "Back" : "Refresh";
        CreateButton.Text = outlineMode ? "Read the outline" : "Create";
        CreateButton.IsEnabled = outlineMode ? chosen : selected is not null;
        if (picked is null)
            return;
        FromLabel.Text = picked.FileName;
        ForLabel.Text = home!.Label;
    }

    private async Task FetchOutline(DriveDocsLister.DriveEntry entry)
    {
        Busy(true, "Reading the document…");
        try
        {
            var token = await tokens.GetAccessToken();
            FetchedOutline found;
            using (var scope = IPlatformApplication.Current!.Services.CreateScope())
            {
                found = await scope.ServiceProvider.GetRequiredService<OutlineService>()
                    .FetchAsync(entry.Id, entry.Name, token, PreviousOutlineId, CancellationToken.None);
            }
            home = found.Home;
            ShowPicked(found);
            Status(string.Empty);
        }
        catch (Exception ex)
        {
            selected = null;
            Problem("That document couldn’t be read: " + PlainError.Describe(ex, "Google"));
        }
        finally
        {
            Enable();
        }
    }

    private async void OnChangeHomeClicked(object? sender, EventArgs e)
    {
        if (fetched is not { } picked)
            return;
        // Two books may share a title, so a repeated line is offered once and means the first.
        var labels = picked.Homes.Select(choice => choice.Label).Distinct().ToList();
        var answer = await PaperCards.Choose(this, "Which book is it for?", null, labels, lead: home!.Label);
        if (answer is null)
            return;
        home = picked.Homes.First(choice => choice.Label == answer);
        ForLabel.Text = home.Label;
    }

    private async Task ReadOutline()
    {
        if (fetched is not { } picked)
            return;
        var watch = MauiTapWatch.Action(FolioKeyActions.ReadOutline, TimeSpan.FromSeconds(15));
        Busy(true, "Putting it on the desk…");
        try
        {
            using (var scope = IPlatformApplication.Current!.Services.CreateScope())
            {
                await scope.ServiceProvider.GetRequiredService<OutlineService>()
                    .AddAsync(picked, home!, PreviousOutlineId, CancellationToken.None);
            }
            PipelineWorker.RunNow(global::Android.App.Application.Context);
            watch.Succeeded();
            // Back out of whichever pages led here; its folder now lies on the desk.
            await Navigation.PopToRootAsync();
        }
        catch (Exception ex)
        {
            watch.Failed("the outline wasn’t added");
            Problem("The outline wasn’t added: " + PlainError.Describe(ex));
            Enable();
        }
    }
}
