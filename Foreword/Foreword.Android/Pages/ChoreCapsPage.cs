using Foreword.Domain.Chores;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Maui;
using Storyworthtelling.Maui.Diagnostics;
using Storyworthtelling.Time;

namespace Foreword.Android.Pages;

/// <summary>
/// The most chore time a person gives each weekday, set separately for each adult (Settings). Zero means no chores that day.
/// A day with no gap that fits adds nothing whatever the cap says.
/// </summary>
public sealed class ChoreCapsPage : BinderPage
{
    private static readonly DayOfWeek[] Week =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];

    private readonly VerticalStackLayout body = new() { Padding = PaperResources.Token<Thickness>("ScreenPadding"), Spacing = 0 };
    private readonly Label status = new() { Style = PaperResources.Token<Style>("ErrorLabel"), IsVisible = false };

    public ChoreCapsPage()
    {
        Content = new ScrollView { Content = body };
        Wrap(ForewordArea.Settings, "Chore time");
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await Guarded(ShowAsync);
    }

    private async Task ShowAsync()
    {
        var household = ChoreAccess.Household();
        var book = await ChoreAccess.File.ReadAsync(CancellationToken.None);

        body.Clear();
        body.Add(status);
        body.Add(new Label
        {
            Text = "The most chore time each person gives a day. Zero means no chores that day.",
            Style = PaperResources.Token<Style>("CardCaption"),
        });

        foreach (var (id, name) in household.Names)
        {
            body.Add(new Label { Text = name, Style = PaperResources.Token<Style>("GroupLabel"), Margin = new Thickness(0, 24, 0, 0) });
            var rows = new VerticalStackLayout();
            foreach (var day in Week)
            {
                if (rows.Count > 0)
                {
                    rows.Add(new BoxView { HeightRequest = DesignTokens.Shape.HairlineDp, Color = PaperResources.Colour("Hairline") });
                }

                rows.Add(DayRow(id, day, book.Caps.MinutesFor(id, day)));
            }

            body.Add(new Border { Style = PaperResources.Token<Style>("GroupCard"), Content = rows });
        }

        if (household.Names.Count == 0)
        {
            body.Add(new Label
            {
                Text = "Add the adults on the Household screen first.",
                Style = PaperResources.Token<Style>("CardCaption"),
            });
        }
    }

    private View DayRow(string personId, DayOfWeek day, int minutes)
    {
        var value = new Label
        {
            Text = minutes == 0 ? "None" : Quantities.Minutes(minutes),
            Style = PaperResources.Token<Style>("CardRowDescription"),
            VerticalOptions = LayoutOptions.Center,
            HorizontalTextAlignment = TextAlignment.Center,
            WidthRequest = 96,
        };

        async Task Step(bool up)
        {
            var next = ChoreCapSteps.Next(minutes, up);
            await ChoreAccess.File.SetCapAsync(personId, day, next, CancellationToken.None);
            await ChoreAccess.SyncAfterEditAsync();
            await ShowAsync();
        }

        var less = new Button { Text = "Less", Style = PaperResources.Token<Style>("SecondaryButton") };
        var more = new Button { Text = "More", Style = PaperResources.Token<Style>("SecondaryButton") };
        less.Clicked += async (_, _) => await Guarded(() => Step(false));
        more.Clicked += async (_, _) => await Guarded(() => Step(true));

        return new Grid
        {
            Padding = new Thickness(16, 8),
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto)],
            ColumnSpacing = 8,
            Children =
            {
                new Label { Text = day.ToString(), Style = PaperResources.Token<Style>("CardRowTitle"), VerticalOptions = LayoutOptions.Center },
                Placed(less, 1),
                Placed(value, 2),
                Placed(more, 3),
            },
        };
    }

    private static View Placed(View view, int column)
    {
        Grid.SetColumn((BindableObject)view, column);
        return view;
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
            MauiLog.Current?.Write("Chores", Microsoft.Extensions.Logging.LogLevel.Warning, "Chore time couldn’t be changed", failure);
            status.IsVisible = true;
            status.Text = "Couldn’t change chore time: " + PlainError.Describe(failure, "Foreword") + ".";
        }
    }
}
