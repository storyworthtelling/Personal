using Microsoft.Extensions.DependencyInjection;
using Foreword.Domain.Chores;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Tasks;
using Storyworthtelling.Maui;

namespace Foreword.Android.Pages;

/// <summary>
/// T3. Everything that could print, as a board of post-its (Phase 2 design, the owner's approved mock-up).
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
        SharedBoard.Clear();
        SharedStatusLabel.IsVisible = false;

        try
        {
            var household = ChoreAccess.Household();
            var book = await ChoreAccess.File.ReadAsync(CancellationToken.None);
            var notes = TaskBoard.Shared(ChoreListing.Rows(book.Chores, household.Names, DateOnly.FromDateTime(DateTime.Today)));
            SharedEmptyLabel.IsVisible = notes.Count == 0;
            SharedBoard.Add(PostItBoard.Lay(notes, note => Navigation.PushAsync(new SharedChoreEditPage(note.Id))));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Storyworthtelling.Maui.Diagnostics.MauiLog.Current?.Write("Chores", Microsoft.Extensions.Logging.LogLevel.Warning, "The shared chores couldn’t be read", exception);
            SharedStatusLabel.IsVisible = true;
            SharedStatusLabel.Text = "Couldn’t read the shared chores: " + Storyworthtelling.Diagnostics.PlainError.Describe(exception, "Foreword") + ".";
        }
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
        Board.Clear();

        var away = store.Away;
        AwayLabel.IsVisible = away.Mornings > 0;
        AwayLabel.Text = away.Mornings > 0
            ? $"Recurring tasks {(away.PauseRecurring ? "paused" : "still printing")} "
              + $"{away.From:d MMMM}–{away.Until:d MMMM}, while away."
            : string.Empty;

        var tasks = store.All();
        EmptyLabel.IsVisible = tasks.Count == 0;

        var byId = tasks.ToDictionary(task => task.Id, StringComparer.Ordinal);
        foreach (var band in TaskBoard.Lay(tasks, DateOnly.FromDateTime(DateTime.Now)))
        {
            Board.Add(new Label
            {
                Text = band.Heading,
                Style = PaperResources.Token<Style>("FieldLabel"),
                TextColor = PaperResources.Colour("InkSoft"),
                Margin = new Thickness(0, 16, 0, 0),
            });
            Board.Add(PostItBoard.Lay(band.Notes, note => Navigation.PushAsync(new TaskEditPage(byId[note.Id]))));
        }
    }

    private async void OnAddClicked(object sender, EventArgs e) =>
        await Navigation.PushAsync(new NewTaskPage());

    private async void OnAddChoreClicked(object sender, EventArgs e) =>
        await Navigation.PushAsync(new NewTaskPage(shared: true));

    private async void OnAwayClicked(object sender, EventArgs e) =>
        await Navigation.PushAsync(new AwayPage());
}
