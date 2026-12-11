using Microsoft.Extensions.DependencyInjection;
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

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        ProblemLabel.Text = CarriedProblem ?? string.Empty;
        ProblemLabel.IsVisible = CarriedProblem is not null;
        CarriedProblem = null;
        Render();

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
        if (task.CompletedInGoogle)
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

    private async void OnAwayClicked(object sender, EventArgs e) =>
        await Navigation.PushAsync(new AwayPage());
}
