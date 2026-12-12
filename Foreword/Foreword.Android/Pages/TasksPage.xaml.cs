using Microsoft.Extensions.DependencyInjection;
using Foreword.Domain.Chores;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Tasks;
using Storyworthtelling.Maui;

namespace Foreword.Android.Pages;

/// <summary>
/// T3. Everything that could print, in one list, with the kind marked.
///
/// <para>Every task is Foreword's own, so "one list, not three" is a fact about the data rather than
/// an arrangement on a screen.</para>
/// </summary>
public partial class TasksPage : BinderPage
{
    private readonly ITaskStore store = new TaskStore();

    public TasksPage()
    {
        InitializeComponent();
        Wrap(ForewordArea.Tasks, "Tasks");
    }

    /// <summary>
    /// What the read-back screen could not do as it left (a task saved here but not in Google), said once
    /// on the list it lands on, in the Problem hue.
    /// </summary>
    public static string? CarriedProblem { get; set; }

    /// <summary>A shared chore taken off the list as this page was returned to, offered back from the dog-ear.</summary>
    public static (string Hint, Foreword.Domain.Chores.SharedChore Chore)? CarriedUndo { get; set; }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        ProblemLabel.Text = CarriedProblem ?? string.Empty;
        ProblemLabel.IsVisible = CarriedProblem is not null;
        CarriedProblem = null;
        Render();
        await RenderSharedAsync();

        if (CarriedUndo is { } undo)
        {
            CarriedUndo = null;
            OfferUndo(undo.Hint, () => _ = RestoreAsync(undo.Chore));
        }

        // Google Tasks is read once, here or in the morning, whichever comes first. Best effort: the
        // phone's own tasks are already drawn, and the next open looks again if this one could not.
        try
        {
            var before = store.All().Count;
            await IPlatformApplication.Current!.Services.GetRequiredService<GoogleTaskAbsorber>().AbsorbOnce();
            if (store.All().Count != before)
            {
                Render();
            }
        }
        catch (Exception ex)
        {
            Storyworthtelling.Maui.Diagnostics.MauiLog.Current?.Write("Tasks", Microsoft.Extensions.Logging.LogLevel.Warning, "Google tasks couldn’t be absorbed yet", ex);
        }
    }

    /// <summary>
    /// The shared section, read from this phone's copy of the chore file. A file that will not read says so under the heading
    /// rather than showing an empty list that looks like there are no chores.
    /// </summary>
    private async Task RenderSharedAsync()
    {
        SharedRows.Clear();
        SharedStatusLabel.IsVisible = false;

        try
        {
            var household = ChoreAccess.Household();
            var book = await ChoreAccess.File.ReadAsync(CancellationToken.None);
            var rows = ChoreListing.Rows(book.Chores, household.Names, DateOnly.FromDateTime(DateTime.Today));
            SharedEmptyLabel.IsVisible = rows.Count == 0;

            foreach (var row in rows)
            {
                AddSharedRow(row);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Storyworthtelling.Maui.Diagnostics.MauiLog.Current?.Write("Chores", Microsoft.Extensions.Logging.LogLevel.Warning, "The shared chores couldn’t be read", exception);
            SharedStatusLabel.IsVisible = true;
            SharedStatusLabel.Text = "Couldn’t read the shared chores: " + Storyworthtelling.Diagnostics.PlainError.Describe(exception, "Foreword") + ".";
        }
    }

    private void AddSharedRow(ChoreRow row)
    {
        if (SharedRows.Count > 0)
        {
            SharedRows.Add(new BoxView
            {
                HeightRequest = DesignTokens.Shape.HairlineDp,
                Color = PaperResources.Colour("Hairline"),
            });
        }

        var title = new Label { Text = row.Title, Style = PaperResources.Token<Style>("CardRowTitle") };
        if (row.Done)
        {
            title.TextDecorations = TextDecorations.Strikethrough;
            title.TextColor = PaperResources.Colour("InkMuted");
        }

        var grid = new Grid
        {
            Padding = new Thickness(row.IsPiece ? 32 : 16, 12, 16, 12),
            MinimumHeightRequest = DesignTokens.Shape.TouchTargetDp,
            Children =
            {
                new VerticalStackLayout
                {
                    Children =
                    {
                        title,
                        new Label { Text = row.Minutes + " · " + row.For, Style = PaperResources.Token<Style>("CardRowDescription") },
                    },
                },
            },
        };

        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await Navigation.PushAsync(new SharedChoreEditPage(row.Id));
        grid.GestureRecognizers.Add(tap);
        SharedRows.Add(grid);
    }

    private async Task RestoreAsync(Foreword.Domain.Chores.SharedChore chore)
    {
        try
        {
            await ChoreAccess.File.SaveAsync(chore, CancellationToken.None);
            await ChoreAccess.SyncAfterEditAsync();
            await RenderSharedAsync();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Storyworthtelling.Maui.Diagnostics.MauiLog.Current?.Write("Chores", Microsoft.Extensions.Logging.LogLevel.Warning, "The chore couldn’t be put back", exception);
            SharedStatusLabel.IsVisible = true;
            SharedStatusLabel.Text = "Couldn’t put the chore back: " + Storyworthtelling.Diagnostics.PlainError.Describe(exception, "Foreword") + ".";
        }
    }

    private void Render()
    {
        Rows.Clear();

        var away = store.Away;
        AwayLabel.IsVisible = away.Mornings > 0;
        AwayLabel.Text = away.Mornings > 0
            ? $"Recurring tasks {(away.PauseRecurring ? "paused" : "still printing")} "
              + $"{away.From:d MMMM}–{away.Until:d MMMM}, while away."
            : string.Empty;

        var tasks = store.All();

        EmptyLabel.IsVisible = tasks.Count == 0;

        foreach (var task in tasks)
        {
            AddRow(task, Rows.Count > 0);
        }
    }

    private void AddRow(ForewordTask task, bool needsRule)
    {
        if (needsRule)
        {
            Rows.Add(new BoxView
            {
                HeightRequest = DesignTokens.Shape.HairlineDp,
                Color = PaperResources.Colour("Hairline"),
            });
        }

        var title = new Label
        {
            Text = task.Title,
            Style = PaperResources.Token<Style>("CardRowTitle"),
        };

        // Struck through rather than removed: the owner can see why it will not print.
        if (task.CompletedInGoogle || task.DoneOn is not null)
        {
            title.TextDecorations = TextDecorations.Strikethrough;
            title.TextColor = PaperResources.Colour("InkMuted");
        }

        var row = new Grid
        {
            Padding = new Thickness(16, 12),
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
            MinimumHeightRequest = DesignTokens.Shape.TouchTargetDp,
            Children =
            {
                new VerticalStackLayout
                {
                    Children =
                    {
                        title,
                        new Label
                        {
                            Text = Describe(task),
                            Style = PaperResources.Token<Style>("CardRowDescription"),
                        },
                    },
                },
                Chip(task),
            },
        };

        // Cast, because Grid has BOTH a static SetColumn(BindableObject, int) and an instance
        // SetColumn(IView, int) from IGridLayout — and Children[1] is an IView, so the unqualified
        // call binds to the instance one and will not compile from a static context.
        Grid.SetColumn((BindableObject)row.Children[1], 1);

        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await Navigation.PushAsync(new TaskEditPage(task));
        row.GestureRecognizers.Add(tap);

        Rows.Add(row);
    }

    /// <summary>
    /// The rule in words, under the title — the same summary the edit form renders, so the list and
    /// the form can never describe one task two ways.
    /// </summary>
    private static string Describe(ForewordTask task)
    {
        if (task.CompletedInGoogle)
        {
            return "Done in Google Tasks — won’t print";
        }

        if (task.DoneOn is not null)
        {
            return "Checked off on the page — won’t print";
        }

        if (task.Unparsed)
        {
            return "Not read yet — kept as you wrote it";
        }

        return string.Join(" · ", TaskSummary.Rows(task).Select(row => row.Value));
    }

    private static View Chip(ForewordTask task) => new Border
    {
        Style = PaperResources.Token<Style>("PhaseChip"),
        VerticalOptions = LayoutOptions.Center,
        Content = new Label
        {
            Text = TaskBands.Kind(task),
            Style = PaperResources.Token<Style>("ChipLabel"),
        },
    };

    private async void OnAddClicked(object sender, EventArgs e) =>
        await Navigation.PushAsync(new NewTaskPage());

    private async void OnAddChoreClicked(object sender, EventArgs e) =>
        await Navigation.PushAsync(new NewTaskPage(shared: true));

    private async void OnAwayClicked(object sender, EventArgs e) =>
        await Navigation.PushAsync(new AwayPage());
}
