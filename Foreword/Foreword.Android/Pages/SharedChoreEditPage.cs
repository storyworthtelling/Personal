using Foreword.Domain.Chores;
using Foreword.Domain.Tasks;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Maui;
using Storyworthtelling.Maui.Diagnostics;
using Storyworthtelling.Time;

namespace Foreword.Android.Pages;

/// <summary>
/// One shared chore: what it is, who it is for, and the four things done to it — send it to the other person, break it into
/// pieces, change its minutes, take it off the list. Nothing here ticks it done: only the printed page does that.
/// </summary>
public sealed class SharedChoreEditPage : BinderPage
{
    private readonly string choreId;
    private readonly VerticalStackLayout rows = new();

    // The job's parts, each opened from here: on the Tasks board they are the stack behind the job.
    private readonly VerticalStackLayout pieces = new();
    private readonly Label status = new() { Style = PaperResources.Token<Style>("ErrorLabel"), IsVisible = false };
    private readonly Entry pieceTitle = new() { Placeholder = "A piece of it, like “sort the shelves”" };
    private readonly Entry pieceMinutes = new() { Placeholder = "Minutes", Keyboard = Keyboard.Numeric };
    private readonly ContentView homeNeed = new();
    private readonly Label homeNeedCaption = new() { Style = PaperResources.Token<Style>("CardCaption") };
    private readonly Button sendButton = new() { Style = PaperResources.Token<Style>("SecondaryButton") };

    public SharedChoreEditPage(string choreId)
    {
        this.choreId = choreId;

        var addPiece = new Button { Text = "Add a piece", Style = PaperResources.Token<Style>("SecondaryButton") };
        addPiece.Clicked += async (_, _) => await Guarded(AddPieceAsync);
        sendButton.Clicked += async (_, _) => await Guarded(SendAsync);
        var remove = new Button { Text = "Take off the list", Style = PaperResources.Token<Style>("QuietButton") };
        remove.Clicked += async (_, _) => await Guarded(RemoveAsync);

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = PaperResources.Token<Thickness>("ScreenPadding"),
                Spacing = 0,
                Children =
                {
                    status,
                    new Border { Style = PaperResources.Token<Style>("GroupCard"), Content = rows },
                    new Label { Text = "Break it down", Style = PaperResources.Token<Style>("GroupLabel"), Margin = new Thickness(0, 24, 0, 0) },
                    new Border
                    {
                        Style = PaperResources.Token<Style>("GroupCard"),
                        Content = new VerticalStackLayout { Padding = new Thickness(16, 12), Spacing = 8, Children = { pieces, pieceTitle, pieceMinutes, addPiece } },
                    },
                    new Label
                    {
                        Text = "Pieces can land on different days and with different people. A job with pieces is planned by its pieces.",
                        Style = PaperResources.Token<Style>("CardCaption"),
                    },
                    new Label { Text = "Minutes", Style = PaperResources.Token<Style>("GroupLabel"), Margin = new Thickness(0, 24, 0, 0) },
                    MinutesStepper(),
                    new Label { Text = "Needs somebody at home", Style = PaperResources.Token<Style>("GroupLabel"), Margin = new Thickness(0, 24, 0, 0) },
                    homeNeed,
                    homeNeedCaption,
                    new HorizontalStackLayout { Spacing = 8, Margin = new Thickness(0, 24, 0, 0), Children = { sendButton, remove } },
                },
            },
        };

        Wrap(ForewordArea.Tasks, "Shared chore");
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await Guarded(ShowAsync);
    }

    private View MinutesStepper()
    {
        var label = new Label { VerticalOptions = LayoutOptions.Center, Style = PaperResources.Token<Style>("CardRowTitle") };
        var less = new Button { Text = "Less", Style = PaperResources.Token<Style>("SecondaryButton") };
        var more = new Button { Text = "More", Style = PaperResources.Token<Style>("SecondaryButton") };

        async Task Change(bool up)
        {
            var chore = await Find();
            var minutes = ChoreCapSteps.Next(Foreword.Domain.Tasks.TaskMinutes.For(chore.Task), up);
            await ChoreAccess.File.SaveAsync(chore with { Task = chore.Task with { Minutes = Math.Max(1, minutes) } }, CancellationToken.None);
            await ChoreAccess.SyncAfterEditAsync();
            await ShowAsync();
        }

        less.Clicked += async (_, _) => await Guarded(() => Change(false));
        more.Clicked += async (_, _) => await Guarded(() => Change(true));
        minutesLabel = label;
        return new HorizontalStackLayout { Spacing = 8, Children = { less, label, more } };
    }

    private Label minutesLabel = new();

    private async Task<SharedChore> Find() =>
        (await ChoreAccess.File.ReadAsync(CancellationToken.None)).Chores
            .FirstOrDefault(chore => string.Equals(chore.Id, choreId, StringComparison.OrdinalIgnoreCase))
        ?? throw new KeyNotFoundException("That chore is no longer on the list.");

    private async Task ShowAsync()
    {
        var household = ChoreAccess.Household();
        var chore = await Find();
        var book = await ChoreAccess.File.ReadAsync(CancellationToken.None);
        var row = ChoreListing.Rows(book.Chores, household.Names, DateOnly.FromDateTime(DateTime.Today), household.Me).First(r => string.Equals(r.Id, choreId, StringComparison.OrdinalIgnoreCase));

        rows.Clear();
        rows.Add(new VerticalStackLayout
        {
            Padding = new Thickness(16, 12),
            Children =
            {
                new Label { Text = chore.Task.Title, Style = PaperResources.Token<Style>("CardRowTitle") },
                new Label { Text = row.Minutes + " · " + row.For, Style = PaperResources.Token<Style>("CardRowDescription") },
            },
        });

        pieces.Clear();
        var listing = ChoreListing.Rows(book.Chores, household.Names, DateOnly.FromDateTime(DateTime.Today), household.Me);
        var at = listing.ToList().FindIndex(r => string.Equals(r.Id, choreId, StringComparison.OrdinalIgnoreCase));
        for (var next = at + 1; at >= 0 && !row.IsPiece && next < listing.Count && listing[next].IsPiece; next++)
        {
            pieces.Add(PieceRow(listing[next]));
        }

        minutesLabel.Text = Quantities.Minutes(Foreword.Domain.Tasks.TaskMinutes.For(chore.Task));
        var needs = new Storyworthtelling.Maui.Views.PaperSegmented(["Yes", "No"], TaskAway.NeedsHome(chore.Task) ? "Yes" : "No");
        needs.Picked += async picked => await Guarded(() => SayNeedsHomeAsync(picked == "Yes"));
        homeNeed.Content = needs;
        homeNeedCaption.Text = AwayWords.ChoreNeedsHome(chore.Task);
        sendButton.IsVisible = household.Other is not null;
        sendButton.Text = household.Other is { } other ? "Send to " + other.Name : string.Empty;
    }

    private View PieceRow(ChoreRow piece)
    {
        var title = new Label { Text = piece.Title, Style = PaperResources.Token<Style>("CardRowTitle") };
        if (piece.Done)
        {
            title.TextDecorations = TextDecorations.Strikethrough;
            title.TextColor = PaperResources.Colour("InkMuted");
        }

        var view = new VerticalStackLayout
        {
            MinimumHeightRequest = DesignTokens.Shape.TouchTargetDp,
            Children = { title, new Label { Text = piece.Minutes + " · " + piece.For, Style = PaperResources.Token<Style>("CardRowDescription") } },
        };
        SemanticProperties.SetDescription(view, piece.Title + ". " + piece.Minutes + " · " + piece.For);
        SemanticProperties.SetHint(view, "Opens the part");
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await Navigation.PushAsync(new SharedChoreEditPage(piece.Id));
        view.GestureRecognizers.Add(tap);
        return view;
    }

    private async Task AddPieceAsync()
    {
        var title = pieceTitle.Text?.Trim();
        if (string.IsNullOrEmpty(title))
        {
            throw new InvalidOperationException("Say what the piece is first.");
        }

        var minutes = int.TryParse(pieceMinutes.Text, out var parsed) ? parsed : 15;
        var chore = await Find();
        await ChoreAccess.File.SaveAsync(ChoreMaking.Piece(chore, title, minutes, Guid.NewGuid().ToString("n")), CancellationToken.None);
        await ChoreAccess.SyncAfterEditAsync();
        pieceTitle.Text = string.Empty;
        pieceMinutes.Text = string.Empty;
        await ShowAsync();
    }

    private async Task SayNeedsHomeAsync(bool needsHome)
    {
        var chore = await Find();
        await ChoreAccess.File.SaveAsync(chore with { Task = HomeNeeds.Said(chore.Task, needsHome) }, CancellationToken.None);
        await ChoreAccess.SyncAfterEditAsync();
        await ShowAsync();
    }

    private async Task SendAsync()
    {
        if (ChoreAccess.Household().Other is not { } other)
        {
            return;
        }

        await ChoreAccess.File.ReassignAsync(choreId, other.Id, CancellationToken.None);
        await ChoreAccess.SyncAfterEditAsync();
        await ShowAsync();
    }

    /// <summary>Takes it off at once and offers it back from the dog-ear (§7).</summary>
    private async Task RemoveAsync()
    {
        var chore = await Find();
        await ChoreAccess.File.DeleteAsync(choreId, CancellationToken.None);
        await ChoreAccess.SyncAfterEditAsync();
        TasksPage.CarriedUndo = ("Took “" + chore.Task.Title + "” off the list", chore);
        await Navigation.PopAsync();
    }

    private async Task Guarded(Func<Task> work)
    {
        try
        {
            status.IsVisible = false;
            await work();
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            MauiLog.Current?.Write("Chores", Microsoft.Extensions.Logging.LogLevel.Warning, "A chore couldn’t be changed", failure);
            status.IsVisible = true;
            status.Text = failure is InvalidOperationException or KeyNotFoundException
                ? failure.Message
                : "Couldn’t change the chore: " + PlainError.Describe(failure, "Foreword") + ".";
        }
    }
}
