using Microsoft.Extensions.DependencyInjection;
using Foreword.Domain.Chores;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Tasks;
using Storyworthtelling.Maui;
using Storyworthtelling.Maui.Views;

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

        // Trips on the calendar, and which tasks need the owner at home. Neither throws; the list is drawn again if either moved it.
        var services = IPlatformApplication.Current!.Services;
        var looked = await AwayWatch.RunIfDueAsync(services, Today, AwayWatch.Every);
        var guessed = await HomeNeedWatch.RunAsync(services, CancellationToken.None);
        if (looked || guessed)
        {
            Render();
            await RenderSharedAsync();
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
            var waiting = TaskAway.Chores(book.Chores, book.Away, household.Me, Today);
            var rows = ChoreListing.Rows(book.Chores, household.Names, Today, household.Me);
            var notes = TaskBoard.Shared(rows).Where(note => waiting.All(item => item.Id != note.Id)).ToList();
            SharedEmptyLabel.IsVisible = rows.Count == 0;
            choresAtHome = waiting;
            RenderHome();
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
        AwayLabel.Text = AwayWords.Status(away, Today) ?? string.Empty;
        AwayLabel.IsVisible = AwayLabel.Text.Length > 0;

        var all = store.All();
        EmptyLabel.IsVisible = all.Count == 0;
        tasksAtHome = TaskAway.Tasks(all, away, Today);
        RenderHome();

        var tasks = all.Where(task => tasksAtHome.All(item => item.Id != task.Id)).ToList();

        var byId = tasks.ToDictionary(task => task.Id, StringComparer.Ordinal);
        foreach (var band in TaskBoard.Lay(tasks, Today))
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

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    private IReadOnlyList<WaitingAtHome> tasksAtHome = [];
    private IReadOnlyList<WaitingAtHome> choresAtHome = [];

    /// <summary>What waits at home, a line each with the day it is back; a tap opens it.</summary>
    private void RenderHome()
    {
        HomeList.Clear();
        var waiting = tasksAtHome.Concat(choresAtHome).OrderBy(item => item.Back).ThenBy(item => item.Title, StringComparer.OrdinalIgnoreCase).ToList();
        HomeList.IsVisible = waiting.Count > 0;
        if (waiting.Count == 0)
        {
            return;
        }

        HomeList.Add(new BoxView { HeightRequest = DesignTokens.Shape.HairlineDp, Color = PaperResources.Colour("Hairline") });
        HomeList.Add(new HorizontalStackLayout
        {
            Spacing = DesignTokens.Space.X1,
            Margin = new Thickness(0, 8, 0, 0),
            Children =
            {
                new GraphicsView
                {
                    Drawable = new BinderGlyphDrawable { PathData = Storyworthtelling.Materials.TabGlyphs.House, Ink = PaperResources.Colour("Ink") },
                    WidthRequest = DesignTokens.Space.X4,
                    HeightRequest = DesignTokens.Space.X4,
                    VerticalOptions = LayoutOptions.Center,
                },
                new Label { Text = "Waiting at home", Style = PaperResources.Token<Style>("FieldLabel"), TextColor = PaperResources.Colour("Ink"), VerticalOptions = LayoutOptions.Center },
            },
        });

        foreach (var item in waiting)
        {
            var line = new Label
            {
                Text = item.Line,
                Style = PaperResources.Token<Style>("CardRowDescription"),
                MinimumHeightRequest = DesignTokens.Shape.TouchTargetDp,
                VerticalTextAlignment = TextAlignment.Center,
            };
            SemanticProperties.SetHint(line, "Opens it");
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) =>
            {
                if (item.Shared)
                {
                    await Navigation.PushAsync(new SharedChoreEditPage(item.Id));
                }
                else if (store.All().FirstOrDefault(task => task.Id == item.Id) is { } task)
                {
                    await Navigation.PushAsync(new TaskEditPage(task));
                }
            };
            line.GestureRecognizers.Add(tap);
            HomeList.Add(line);
        }
    }

    private async void OnAddClicked(object sender, EventArgs e) =>
        await Navigation.PushAsync(new NewTaskPage());

    private async void OnAddChoreClicked(object sender, EventArgs e) =>
        await Navigation.PushAsync(new NewTaskPage(shared: true));

    private async void OnAwayClicked(object sender, EventArgs e) =>
        await Navigation.PushAsync(new AwayPage());
}
