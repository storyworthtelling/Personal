using Microsoft.Extensions.DependencyInjection;
using Folio.Android.Google;
using Folio.Domain.Model;
using Folio.Infrastructure.Services;

namespace Folio.Android.Pages;

public partial class NewProjectPage : FolioBinderPage
{
    private readonly DeviceAccountTokenProvider tokens;
    private readonly DriveDocsLister lister;

    // The current folder breadcrumb (bottom = current); starts at My Drive root.
    private readonly List<(string Id, string Name)> path = [];
    private DriveDocsLister.DriveEntry? selected;

    // Set by the caller before pushing this page to run it in "new draft" mode: the picked doc becomes
    // the next draft of this existing draft's project (ProjectService.CreateNextDraftAsync) rather than a
    // brand-new project. Null = new project.
    public Guid? PreviousDraftId { get; set; }
    public string? PreviousTitle { get; set; }

    // Set by the caller before pushing this page to run it in "next book" mode: the picked doc becomes a NEW
    // book (its own project) linked into the prior book's series (ProjectService.CreateNextBookAsync), so the
    // pipeline reuses the prior book's canon. Null = not a series book. Mutually exclusive with PreviousDraftId.
    public Guid? PreviousBookId { get; set; }
    public string? PreviousBookTitle { get; set; }

    // Set by the caller to pick a later outline of the same book: it keeps the last one's home and says what moved.
    public Guid? PreviousOutlineId { get; set; }

    public NewProjectPage(DeviceAccountTokenProvider tokens, DriveDocsLister lister)
    {
        InitializeComponent();
        Wrap(FolioArea.Work, "New manuscript");
        this.tokens = tokens;
        this.lister = lister;
        ArtStyleEntry.Text = ArtStyles.Default;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (PreviousBookId is not null)
        {
            var label = string.IsNullOrWhiteSpace(PreviousBookTitle) ? "Next book" : $"Next book after “{PreviousBookTitle}”";
            HeaderText = label;
            Title = "Next book";
            CreateButton.Text = "Add book";
            // Blank inherits the previous book's art style in the service, so a returning look stays consistent.
            ArtStyleEntry.Text = string.Empty;
            ArtStyleEntry.Placeholder = "Leave blank to keep the previous book’s style";
        }
        else if (PreviousDraftId is not null)
        {
            var label = string.IsNullOrWhiteSpace(PreviousTitle) ? "New draft" : $"New draft of “{PreviousTitle}”";
            HeaderText = label;
            Title = "New draft";
            CreateButton.Text = "Add draft";
            // Blank inherits the previous draft's art style in the service; prefilling the default would
            // override it. The user can still type a new style to change it for this draft.
            ArtStyleEntry.Text = string.Empty;
            ArtStyleEntry.Placeholder = "Leave blank to keep the previous draft’s style";
        }
        else
        {
            ChooseKind();
        }
        UpdateAccountLabel();
        if (SettingsStore.IsGoogleConfigured && path.Count == 0)
            _ = ResetToRootAsync();
    }

    private void UpdateAccountLabel() =>
        AccountLabel.Text = SettingsStore.IsGoogleConfigured
            ? $"Signed in as {SettingsStore.GoogleAccountEmail}"
            : "Not signed in";

    private async void OnSignInClicked(object sender, EventArgs e)
    {
        var activity = Platform.CurrentActivity;
        if (activity is null)
        {
            Problem("Sign-in couldn’t start: Folio has no open window. Try again.");
            return;
        }

        try
        {
            await DeviceAccountSignIn.SignIn(activity);
            UpdateAccountLabel();
            await ResetToRootAsync();
        }
        catch (Exception ex)
        {
            await Clipboard.SetTextAsync(ex.ToString());
            Problem("Sign-in didn’t finish: " + Storyworthtelling.Diagnostics.PlainError.Describe(ex, "Google") + " The details are copied.");
        }
    }

    private async void OnRefreshClicked(object sender, EventArgs e)
    {
        // Over a picked outline this button reads "Back", and goes back to the list.
        if (fetched is not null)
        {
            ShowPicked(null);
            Status(string.Empty);
            return;
        }
        await LoadCurrentFolderAsync();
    }

    private async void OnUpClicked(object sender, EventArgs e)
    {
        if (path.Count <= 1)
            return;
        path.RemoveAt(path.Count - 1);
        await LoadCurrentFolderAsync();
    }

    private Task ResetToRootAsync()
    {
        path.Clear();
        path.Add(("root", "My Drive"));
        return LoadCurrentFolderAsync();
    }

    private async Task LoadCurrentFolderAsync()
    {
        if (!SettingsStore.IsGoogleConfigured)
        {
            Problem("Sign in with Google first, so Folio can see your Drive.");
            return;
        }

        selected = null;
        CreateButton.IsEnabled = false;
        UpButton.IsEnabled = path.Count > 1;
        PathLabel.Text = string.Join(" / ", path.Select(p => p.Name));

        Busy(true, "Loading My Drive…");
        try
        {
            var token = await tokens.GetAccessToken();
            var entries = await lister.ListChildrenAsync(token, path[^1].Id, CancellationToken.None);
            DocsList.ItemsSource = entries;
            Status(entries.Count == 0 ? "Empty folder." : Storyworthtelling.Time.Quantities.Count(entries.Count, "item") + ".");
        }
        catch (Exception ex)
        {
            await Clipboard.SetTextAsync(ex.ToString());
            Problem("Drive couldn’t be listed: " + Storyworthtelling.Diagnostics.PlainError.Describe(ex, "Google Drive") + " The details are copied.");
        }
        finally
        {
            Busy(false);
        }
    }

    private async void OnEntrySelected(object? sender, SelectionChangedEventArgs e)
    {
        if (e.CurrentSelection.FirstOrDefault() is not DriveDocsLister.DriveEntry entry)
            return;
        DocsList.SelectedItem = null; // we manage selection ourselves; clear the row highlight

        if (entry.IsFolder)
        {
            path.Add((entry.Id, entry.Name));
            await LoadCurrentFolderAsync();
        }
        else
        {
            selected = entry;
            if (outlineMode)
            {
                await FetchOutline(entry);
                return;
            }
            CreateButton.IsEnabled = true;
            Status($"Selected: {entry.Name}");
        }
    }

    private async void OnCreateClicked(object sender, EventArgs e)
    {
        if (selected is null)
            return;
        if (outlineMode)
        {
            await ReadOutline();
            return;
        }

        var bookMode = PreviousBookId is not null;
        var draftMode = PreviousDraftId is not null;
        var inheritsStyle = bookMode || draftMode;
        // A new project defaults the style to the house default; a new draft or next book leaves it blank so the
        // service inherits the previous manuscript's style unless the user typed a replacement.
        var artStyle = string.IsNullOrWhiteSpace(ArtStyleEntry.Text)
            ? (inheritsStyle ? null : ArtStyles.Default)
            : ArtStyleEntry.Text.Trim();

        Busy(true, bookMode ? "Adding book…" : draftMode ? "Adding draft…" : "Creating project…");
        try
        {
            var token = await tokens.GetAccessToken();
            using (var scope = IPlatformApplication.Current!.Services.CreateScope())
            {
                var projects = scope.ServiceProvider.GetRequiredService<ProjectService>();
                if (bookMode)
                {
                    var bookId = await projects.CreateNextBookAsync(
                        PreviousBookId!.Value, selected.Id, selected.Name, token, null, artStyle, CancellationToken.None);
                    if (bookId is null)
                    {
                        Problem("The book this one follows could no longer be found.");
                        return;
                    }
                }
                else if (draftMode)
                {
                    var draftId = await projects.CreateNextDraftAsync(
                        PreviousDraftId!.Value, selected.Id, selected.Name, token, null, artStyle, CancellationToken.None);
                    if (draftId is null)
                    {
                        Problem("The draft this one replaces could no longer be found.");
                        return;
                    }
                }
                else
                {
                    _ = await projects.CreateFromDocAsync(
                        selected.Id, selected.Name, token, null, artStyle, CancellationToken.None);
                }
            }

            // Kick off an immediate drain rather than waiting for the next periodic window.
            PipelineWorker.RunNow(global::Android.App.Application.Context);

            // Success is the state change (DESIGN.md §7): the library now
            // shows the new card with live progress chips.
            await Navigation.PopAsync();
        }
        catch (Exception ex)
        {
            await Clipboard.SetTextAsync(ex.ToString());
            Problem((bookMode ? "The book wasn’t added: " : draftMode ? "The draft wasn’t added: " : "The project wasn’t created: ")
                + Storyworthtelling.Diagnostics.PlainError.Describe(ex) + " The details are copied.");
        }
        finally
        {
            Busy(false);
        }
    }

    private void Busy(bool busy, string? message = null)
    {
        Status(message ?? string.Empty);
        Enable(!busy);
    }

    // Turns the controls on or off without touching what the page is saying.
    private void Enable(bool on = true)
    {
        var busy = !on;
        SignInButton.IsEnabled = !busy;
        RefreshButton.IsEnabled = !busy;
        UpButton.IsEnabled = !busy && path.Count > 1;
        CreateButton.IsEnabled = !busy && (outlineMode ? fetched is not null : selected is not null);
        ChangeHomeButton.IsEnabled = !busy;
        KindSlot.IsEnabled = !busy;
    }

    private void Status(string sentence)
    {
        StatusLabel.Text = sentence;
        StatusLabel.TextColor = Storyworthtelling.Maui.PaperResources.Colour("ProgressText");
    }

    // A refusal said on the page, in the Problem hue, where the status line is (audit W8.2b: alerts).
    private void Problem(string sentence)
    {
        StatusLabel.Text = sentence;
        StatusLabel.TextColor = Storyworthtelling.Maui.PaperResources.Colour("ProblemText");
    }
}
