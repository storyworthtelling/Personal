using Microsoft.Extensions.DependencyInjection;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Tasks;
using Storyworthtelling.Maui;
using Storyworthtelling.Maui.Views;

namespace Foreword.Android.Pages;

/// <summary>
/// T7 and T8 — one screen, rendering only the rows the kind uses.
///
/// <para>A form that grows to the rule is fine; a form that shows every rule's controls to every
/// task is not. "Vitamins, every day" has no window to place itself in, so it has no window row, no
/// preferred day, no dry-hours stepper and no fallback — three rows, because that is all it has to
/// say.</para>
///
/// <para>There is no Save (D35). Every control commits as it changes, so leaving by the back arrow
/// never loses anything — and never asks.</para>
/// </summary>
public partial class TaskEditPage : BinderPage
{
    private readonly bool unsaved;
    private ForewordTask task;

    /// <param name="unsaved">
    /// True when this is a freshly parsed rule reached from the read-back's Edit button. It has
    /// never been stored, so the commit-as-you-type rule would otherwise save a rule the owner has
    /// not accepted — which is the one thing T4 exists to prevent.
    /// </param>
    public TaskEditPage(ForewordTask task, bool unsaved = false)
    {
        InitializeComponent();
        this.task = task;
        this.unsaved = unsaved;

        Wrap(ForewordArea.Tasks, task.Title);
        Render();
    }

    private void Render()
    {
        Fields.Clear();

        AddRow("Task", new Entry
        {
            Text = task.Title,
            Style = PaperResources.Token<Style>("MonoEntry"),
        }.Committing(value => Commit(task with { Title = value })));

        AddRow("When", Segmented(
            ["Not set", "Morning", "During the day", "Evening"], WhenName(task.When),
            picked => Commit(task with { When = WhenOf(picked) })));

        AddRow("Takes", Steps(Storyworthtelling.Time.Quantities.Minutes(TaskMinutes.For(task)),
            () => Commit(task with { Minutes = TaskMinutes.Clamp(Math.Max(1, TaskMinutes.For(task) - 5)) }),
            () => Commit(task with { Minutes = TaskMinutes.Clamp(TaskMinutes.For(task) + 5) })));

        switch (task.Kind)
        {
            case TaskKind.Rule:
                RenderRule();
                break;
            case TaskKind.Smart:
                RenderSmart();
                break;
            default:
                RenderOnce();
                break;
        }

        // Last, and only on what comes round: a task with a date of its own prints wherever they are (the approved board 2).
        if (task.Kind != TaskKind.Once)
        {
            AddRow("Needs you at home", Segmented(["Yes", "No"], TaskAway.NeedsHome(task) ? "Yes" : "No",
                picked => Commit(HomeNeeds.Said(task, picked == "Yes"))));
        }

        FootLabel.Text = Foot();
        RetypeButton.IsVisible = task.Kind != TaskKind.Once;
    }

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    /// <summary>
    /// The repeating-task editor (Release 2, the owner's approved mock-up): the rule said out loud, a row at a
    /// time, growing to the rule. The next three times it prints are under it.
    /// </summary>
    private void RenderRule()
    {
        AddRow("Repeats", Chips(
            ["Days", "Weeks", "Months", "Years", "After it’s done"], RepeatsName(task),
            picked => Commit(Repeats(task, picked))));

        AddRow("Every", Steps(Recurrence.Interval(task),
            () => Commit(task.FromDone ? Recurrence.StepAfterDone(task, -1) : task with { Every = Math.Max(1, task.Every - 1) }),
            () => Commit(task.FromDone ? Recurrence.StepAfterDone(task, +1) : task with { Every = Math.Min(99, task.Every + 1), Starts = task.Starts ?? Today })));

        if (!task.FromDone && task.Repeat == Repeat.Weekly)
        {
            AddRow("On", WeekDays(Recurrence.WeekDays(task), days => Commit(task with { Days = days, On = null })));
        }

        if (!task.FromDone && task.Repeat is Repeat.Monthly or Repeat.Yearly)
        {
            var choices = Recurrence.MonthChoices(task.Starts ?? Today, task.Repeat);
            AddRow("On", Chips(
                choices.Select(choice => choice.Words), choices.First(choice => choice.By == task.MonthlyBy).Words,
                picked => Commit(task with { MonthlyBy = choices.First(choice => choice.Words == picked).By, Starts = task.Starts ?? Today }),
                stacked: true));
        }

        if (task.FromDone)
        {
            AddRow("Last done", Reading(Recurrence.LastDone(task)));
        }

        AddRow("Season", SeasonRow());
    }

    private static string RepeatsName(ForewordTask task) => task.FromDone ? "After it’s done" : task.Repeat switch
    {
        Repeat.Weekly => "Weeks",
        Repeat.Monthly => "Months",
        Repeat.Yearly => "Years",
        _ => "Days",
    };

    /// <summary>A new unit keeps what it can and gives a rule the day it counts from, today, when it has none.</summary>
    private static ForewordTask Repeats(ForewordTask task, string picked) => picked switch
    {
        "Weeks" => task with
        {
            FromDone = false,
            Repeat = Repeat.Weekly,
            Days = Recurrence.WeekDays(task).Count > 0 ? Recurrence.WeekDays(task) : [Today.DayOfWeek],
            Starts = task.Starts ?? Today,
        },
        "Months" => task with { FromDone = false, Repeat = Repeat.Monthly, Starts = task.Starts ?? Today },
        "Years" => task with { FromDone = false, Repeat = Repeat.Yearly, Starts = task.Starts ?? Today },
        "After it’s done" => task with
        {
            FromDone = true,
            Repeat = task.Repeat == Repeat.Daily && task.Every == 1 ? Repeat.Monthly : task.Repeat,
            Starts = task.Starts ?? Today,
        },
        _ => task with { FromDone = false, Repeat = Repeat.Daily },
    };

    private void RenderSmart()
    {
        AddRow("Window", Segmented(
            ["Any day", "The weekend", "Weekdays"], WindowName(task.Window),
            picked => Commit(task with { Window = WindowOf(picked) })));

        AddRow("Prefers", Days(task.Prefers, day => Commit(task with { Prefers = day })));

        if (task.DryHoursNeeded is { } hours)
        {
            AddRow("Needs", Stepper(hours, value => Commit(task with { DryHoursNeeded = value })));
        }

        AddRow("Season", SeasonRow());

        // Not editable: it is what the engine does, stated so the owner knows when the choice is
        // made rather than discovering it on a Saturday morning.
        AddRow("Decided", Reading("When the window opens"));

        AddRow(task.DryHoursNeeded is null ? "If no day qualifies" : "If no dry day",
            Segmented(
                ["Print anyway", "Skip the week"],
                task.IfNoDay == NoDayFallback.SkipTheWeek ? "Skip the week" : "Print anyway",
                picked => Commit(task with
                {
                    IfNoDay = picked == "Skip the week" ? NoDayFallback.SkipTheWeek : NoDayFallback.PrintAnyway,
                })));
    }

    private void RenderOnce()
    {
        AddRow("Due", new DatePicker
        {
            Date = (task.Due ?? DateOnly.FromDateTime(DateTime.Today)).ToDateTime(TimeOnly.MinValue),
            HorizontalOptions = LayoutOptions.End,
        }.Committing(date => Commit(task with { Due = DateOnly.FromDateTime(date) })));
    }

    private View SeasonRow() => Segmented(
        ["All year", "April – October", "November – February"],
        task.Season.IsAllYear ? "All year"
            : task.Season.FromMonth == 4 ? "April – October"
            : task.Season.FromMonth == 11 ? "November – February"
            : "All year",
        picked => Commit(task with
        {
            Season = picked switch
            {
                "April – October" => new SeasonRange(4, 10),
                "November – February" => new SeasonRange(11, 2),
                _ => SeasonRange.AllYear,
            },
        }));

    /// <summary>
    /// What the screen says under the form.
    /// </summary>
    private string Foot() => task.Kind switch
    {
        TaskKind.Rule => AwayWords.NeedsHome(task) + "\n\n" + Recurrence.NextLine(task, Today, new TaskStore().Away),
        TaskKind.Smart => AwayWords.NeedsHome(task),
        _ => string.Empty,
    };

    private void Commit(ForewordTask updated)
    {
        var redraw = updated with { Title = task.Title } != task with { Title = task.Title };
        task = updated;
        HeaderText = updated.Title;

        // The form grows to the rule, so anything but the title redraws it. The title's own field is left alone
        // while it is typed in.
        if (redraw)
        {
            Dispatcher.Dispatch(Render);
        }

        // An unaccepted rule is not stored. The read-back screen is where it becomes real, and
        // committing here would save something the owner has not agreed to.
        if (unsaved)
        {
            return;
        }

        Save();
    }

    private void Save()
    {
        var result = IPlatformApplication.Current!.Services
            .GetRequiredService<TaskEditor>().Save(task);

        StatusLabel.IsVisible = !result.Saved;
        StatusLabel.Text = result.Message;
    }

    private async void OnDeleteClicked(object sender, EventArgs e)
    {
        // Audit 11 §15: an async void with no try crashed the app on a failure; it is said on the page instead.
        try
        {
            var result = IPlatformApplication.Current!.Services
                .GetRequiredService<TaskEditor>().Delete(task);

            if (!result.Saved)
            {
                StatusLabel.IsVisible = true;
                StatusLabel.Text = result.Message;
                return;
            }

            await Navigation.PopAsync();
        }
        catch (Exception failure)
        {
            Storyworthtelling.Maui.Diagnostics.MauiLog.Current?.Write("Tasks", Microsoft.Extensions.Logging.LogLevel.Warning, "The task couldn’t be deleted", failure);
            StatusLabel.IsVisible = true;
            StatusLabel.Text = "Couldn’t delete the task: " + Storyworthtelling.Diagnostics.PlainError.Describe(failure, "Google Tasks") + ".";
        }
    }

    private async void OnRetypeClicked(object sender, EventArgs e) =>
        await Navigation.PushAsync(new NewTaskPage());

    // ---- the controls ----

    private void AddRow(string label, View control)
    {
        if (Fields.Count > 0)
        {
            Fields.Add(new BoxView
            {
                HeightRequest = DesignTokens.Shape.HairlineDp,
                Color = PaperResources.Colour("Hairline"),
            });
        }

        Fields.Add(new VerticalStackLayout
        {
            Padding = new Thickness(16, 12),
            Spacing = DesignTokens.Space.X2,
            Children =
            {
                new Label { Text = label, Style = PaperResources.Token<Style>("CardRowDescription") },
                control,
            },
        });
    }

    private static View Reading(string value) => new Label
    {
        Text = value,
        Style = PaperResources.Token<Style>("CardRowTitle"),
    };

    private static View Segmented(IEnumerable<string> options, string picked, Action<string> commit)
    {
        var control = new PaperSegmented(options, picked);
        control.Picked += commit;
        return control;
    }

    /// <summary>
    /// The seven days as one row of circles. A picker rather than a list because the answer is one
    /// of seven and a dropdown would hide six of them behind a tap.
    /// </summary>
    private static View Days(DayOfWeek? picked, Action<DayOfWeek> commit)
    {
        var row = new HorizontalStackLayout { Spacing = DesignTokens.Space.X1 };

        foreach (var day in (DayOfWeek[])[DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday,
            DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday])
        {
            var isPicked = day == picked;

            var letter = new Label
            {
                // One letter, which is all that fits — and enough, because the row is in order.
                Text = day.ToString()[..1],
                Style = PaperResources.Token<Style>(isPicked ? "ChipLabelActive" : "ChipLabel"),
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center,
            };

            // §8 Selected: the highlighter band behind the picked day's letter, inside its circle.
            PaperMaterials.Highlight(letter, PaperResources.Colour("ActionMark"), isPicked);

            var circle = new Border
            {
                WidthRequest = DesignTokens.Shape.TouchTargetDp,
                HeightRequest = DesignTokens.Shape.TouchTargetDp,
                Stroke = PaperResources.Colour("Hairline"),
                StrokeThickness = DesignTokens.Shape.HairlineDp,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle
                {
                    CornerRadius = DesignTokens.Shape.TouchTargetDp / 2,
                },
                Content = letter,
            };

            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => commit(day);
            circle.GestureRecognizers.Add(tap);

            row.Add(circle);
        }

        return row;
    }

    /// <summary>
    /// A wrapping row of pencil chips, one picked, the highlighter band behind it (§8 Selected). Wraps rather than
    /// splitting the width, because "After it’s done" does not fit a fifth of a phone.
    /// </summary>
    private static View Chips(IEnumerable<string> options, string picked, Action<string> commit, bool stacked = false)
    {
        Layout row = stacked
            ? new VerticalStackLayout { Spacing = DesignTokens.Space.X1 }
            : new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };

        foreach (var option in options)
        {
            row.Add(Chip(option, option == picked, () => commit(option), stacked));
        }

        return row;
    }

    private static View Chip(string words, bool on, Action tapped, bool stacked = false)
    {
        var label = new Label
        {
            Text = words,
            Style = PaperResources.Token<Style>(on ? "ChipLabelActive" : "ChipLabel"),
            VerticalTextAlignment = TextAlignment.Center,
            HorizontalTextAlignment = TextAlignment.Center,
        };
        PaperMaterials.Highlight(label, PaperResources.Colour("ActionMark"), on);

        var chip = new Border
        {
            MinimumHeightRequest = DesignTokens.Shape.TouchTargetDp,
            Padding = new Thickness(DesignTokens.Space.X3, 0),
            Margin = new Thickness(0, 0, DesignTokens.Space.X1, DesignTokens.Space.X1),
            HorizontalOptions = stacked ? LayoutOptions.Start : LayoutOptions.Fill,
            Stroke = PaperResources.Colour(on ? "Ink" : "Hairline"),
            StrokeThickness = DesignTokens.Shape.HairlineDp,
            Content = label,
        };
        SemanticProperties.SetDescription(chip, on ? words + ", chosen" : words);

        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => tapped();
        chip.GestureRecognizers.Add(tap);
        return chip;
    }

    /// <summary>A week's days, Sunday first as the wall calendar has them; several may be chosen, never none.</summary>
    private static View WeekDays(IReadOnlyList<DayOfWeek> picked, Action<IReadOnlyList<DayOfWeek>> commit)
    {
        var row = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
        foreach (var day in Enum.GetValues<DayOfWeek>())
        {
            var on = picked.Contains(day);
            var chip = Chip(day.ToString()[..1], on, () =>
            {
                var days = on ? picked.Where(other => other != day).ToList() : [.. picked, day];
                if (days.Count > 0)
                {
                    commit([.. days.OrderBy(other => other)]);
                }
            });
            chip.WidthRequest = DesignTokens.Shape.TouchTargetDp;
            SemanticProperties.SetDescription(chip, on ? day + ", chosen" : day.ToString());
            row.Add(chip);
        }

        return row;
    }

    /// <summary>A value between a pencil − and +, each a full touch target.</summary>
    private static View Steps(string value, Action fewer, Action more)
    {
        Button Step(string glyph, string words, Action act)
        {
            var button = new Button
            {
                Text = glyph,
                Style = PaperResources.Token<Style>("SecondaryButton"),
                WidthRequest = DesignTokens.Shape.TouchTargetDp,
                Padding = new Thickness(0),
            };
            SemanticProperties.SetDescription(button, words);
            button.Clicked += (_, _) => act();
            return button;
        }

        return new HorizontalStackLayout
        {
            Spacing = DesignTokens.Space.X3,
            Children =
            {
                Step("−", "Fewer", fewer),
                new Label { Text = value, Style = PaperResources.Token<Style>("CardRowTitle"), VerticalOptions = LayoutOptions.Center },
                Step("+", "More", more),
            },
        };
    }

    private static View Stepper(int value, Action<int> commit)
    {
        var reading = new Label
        {
            Text = $"{value} dry hours",
            Style = PaperResources.Token<Style>("CardRowTitle"),
            VerticalOptions = LayoutOptions.Center,
        };

        var stepper = new Stepper
        {
            Minimum = 1,
            Maximum = 12,
            Increment = 1,
            Value = value,
        };

        stepper.ValueChanged += (_, e) =>
        {
            var hours = (int)e.NewValue;
            reading.Text = hours == 1 ? "1 dry hour" : $"{hours} dry hours";
            commit(hours);
        };

        return new HorizontalStackLayout
        {
            Spacing = DesignTokens.Space.X3,
            Children = { stepper, reading },
        };
    }

    private static string WhenName(TaskBand? when) => when switch
    {
        TaskBand.Morning => "Morning",
        TaskBand.DuringTheDay => "During the day",
        TaskBand.Evening => "Evening",
        _ => "Not set",
    };

    private static TaskBand? WhenOf(string name) => name switch
    {
        "Morning" => TaskBand.Morning,
        "During the day" => TaskBand.DuringTheDay,
        "Evening" => TaskBand.Evening,
        _ => null,
    };

    private static string WindowName(TaskWindow window) => window switch
    {
        TaskWindow.Weekend => "The weekend",
        TaskWindow.Weekdays => "Weekdays",
        _ => "Any day",
    };

    private static TaskWindow WindowOf(string name) => name switch
    {
        "The weekend" => TaskWindow.Weekend,
        "Weekdays" => TaskWindow.Weekdays,
        _ => TaskWindow.AnyDay,
    };
}

/// <summary>
/// Commit-as-you-change, in one place. D35: there is no Save on any of these screens, and a value
/// the owner typed and then navigated away from is exactly the one they meant to set.
/// </summary>
internal static class CommittingControls
{
    public static Entry Committing(this Entry entry, Action<string> commit)
    {
        entry.TextChanged += (_, e) => commit((e.NewTextValue ?? string.Empty).Trim());
        return entry;
    }

    /// <summary>
    /// <c>DateChangedEventArgs.NewDate</c> is nullable in this MAUI version. A cleared date commits
    /// nothing rather than committing today: "due today" and "no date" are different tasks, and
    /// guessing between them on the owner's behalf is the wrong way round.
    /// </summary>
    public static DatePicker Committing(this DatePicker picker, Action<DateTime> commit)
    {
        picker.DateSelected += (_, e) =>
        {
            if (e.NewDate is { } date)
            {
                commit(date);
            }
        };

        return picker;
    }
}
