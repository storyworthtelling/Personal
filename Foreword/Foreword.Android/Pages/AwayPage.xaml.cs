using Foreword.Domain.Interfaces;
using Foreword.Domain.Tasks;
using Storyworthtelling.Maui;
using Storyworthtelling.Maui.Views;

namespace Foreword.Android.Pages;

/// <summary>
/// A1, for away days (Lapses, the owner's approved board 1): the trips found on the calendar, two dates of the owner's own,
/// and what happens meanwhile. "Not away" lets a trip go at once and is taken back from the dog-ear. No Save: each answer
/// is kept as it is given, and the household is told the dates.
/// </summary>
public partial class AwayPage : BinderPage
{
    private readonly ITaskStore store = new TaskStore();

    public AwayPage()
    {
        InitializeComponent();
        Wrap(ForewordArea.Tasks, "Away");

        // Dates behind today are a trip that is over, so the page starts from "Not set" again.
        store.Away = store.Away.Current(Today);

        RenderTrips();
        RenderDays();
        RenderToggles();
    }

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        // Never throws: a look that fails leaves the trips the last one found.
        if (await AwayWatch.RunIfDueAsync(IPlatformApplication.Current!.Services, Today, AwayWatch.OnTheAwayPage))
        {
            RenderTrips();
        }
    }

    // ---- on the calendar ----

    private void RenderTrips()
    {
        TripRows.Clear();
        var trips = store.Away.Standing().Where(trip => trip.Until >= Today).ToList();

        foreach (var trip in trips)
        {
            var notAway = new Button { Text = "Not away", Style = PaperResources.Token<Style>("SecondaryButton") };
            SemanticProperties.SetDescription(notAway, "Not away for " + trip.Title);
            notAway.Clicked += (_, _) => LetGo(trip);
            AddRow(TripRows, trip.Title, AwayWords.Trip(trip), notAway);
        }

        TripsCard.IsVisible = trips.Count > 0;
        TripsLabel.IsVisible = trips.Count == 0;
        TripsLabel.Text = "No trips in the next six weeks. Foreword looks for all-day trips and hotel bookings.";
    }

    private void LetGo(AwayTrip trip)
    {
        Commit(store.Away.NotAway(trip.Key));
        RenderTrips();
        OfferUndo("Not away for " + trip.Title, () =>
        {
            Commit(store.Away.AwayAfterAll(trip.Key));
            RenderTrips();
        });
    }

    // ---- days you add ----

    private void RenderDays()
    {
        DayRows.Clear();
        var away = store.Away;
        AddRow(DayRows, "From", null, DayPicker(away.From, "From", day => store.Away.Starting(day)));
        AddRow(DayRows, "Until", null, DayPicker(away.Until, "Until", day => store.Away.Ending(day)));
        ClearButton.IsVisible = away.From is not null || away.Until is not null;
    }

    /// <summary>
    /// A date, or "Not set". The picker is under the words and takes the tap, so an empty one opens like a full one; built
    /// again after each pick, since picking one end can move the other.
    /// </summary>
    private View DayPicker(DateOnly? day, string name, Func<DateOnly, AwayPause> picked)
    {
        var picker = new DatePicker
        {
            Date = day?.ToDateTime(TimeOnly.MinValue),
            // A trip already under way keeps the day it began.
            MinimumDate = day is { } begun && begun < Today ? begun.ToDateTime(TimeOnly.MinValue) : DateTime.Today,
            MinimumWidthRequest = DesignTokens.Shape.TouchTargetDp * 2,
            HorizontalOptions = LayoutOptions.End,
        };
        SemanticProperties.SetDescription(picker, name + (day is { } set ? ", " + AwayWords.Day(set) : ", not set"));
        picker.DateSelected += (_, e) =>
        {
            if (e.NewDate is { } date && DateOnly.FromDateTime(date) != day)
            {
                Commit(picked(DateOnly.FromDateTime(date)));
                Dispatcher.Dispatch(RenderDays);
            }
        };

        var cell = new Grid { Children = { picker } };
        if (day is null)
        {
            cell.Add(new Label
            {
                Text = "Not set",
                Style = PaperResources.Token<Style>("CardRowTitle"),
                InputTransparent = true,
                HorizontalOptions = LayoutOptions.End,
                VerticalOptions = LayoutOptions.Center,
            });
        }

        return cell;
    }

    private void OnClearClicked(object sender, EventArgs e)
    {
        var (from, until) = (store.Away.From, store.Away.Until);
        Commit(store.Away with { From = null, Until = null });
        RenderDays();
        OfferUndo("Cleared the days", () =>
        {
            Commit(store.Away with { From = from, Until = until });
            RenderDays();
        });
    }

    // ---- while you're away ----

    private void RenderToggles()
    {
        Toggles.Clear();
        var away = store.Away;

        AddToggle("Tasks that need you at home", AwayWords.Examples(store.All()), ["Print", "Wait"], away.PauseRecurring,
            waits => Commit(store.Away with { PauseRecurring = waits }));
        AddToggle("Work blocks", null, ["Print", "Pause"], away.PauseWorkBlocks,
            paused => Commit(store.Away with { PauseWorkBlocks = paused }));

        // The other way round, because going out is the default and the useful thing.
        AddToggle("The morning still goes out", null, ["Yes", "No"], !away.StillDeliver,
            held => Commit(store.Away with { StillDeliver = !held }));
    }

    private void AddToggle(string title, string? detail, string[] options, bool second, Action<bool> commit)
    {
        var segmented = new PaperSegmented(options, options[second ? 1 : 0]);
        segmented.Picked += picked => commit(picked == options[1]);
        AddRow(Toggles, title, detail, segmented);
    }

    private static void AddRow(Layout rows, string title, string? detail, View control)
    {
        if (rows.Count > 0)
        {
            rows.Add(new BoxView { HeightRequest = DesignTokens.Shape.HairlineDp, Color = PaperResources.Colour("Hairline") });
        }

        var words = new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.Center,
            Children = { new Label { Text = title, Style = PaperResources.Token<Style>("CardRowTitle") } },
        };
        if (!string.IsNullOrEmpty(detail))
        {
            words.Add(new Label { Text = detail, Style = PaperResources.Token<Style>("CardRowDescription") });
        }

        Grid.SetColumn(control, 1);
        control.VerticalOptions = LayoutOptions.Center;
        rows.Add(new Grid
        {
            Padding = new Thickness(16, 12),
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
            ColumnSpacing = DesignTokens.Space.X3,
            Children = { words, control },
        });
    }

    private void Commit(AwayPause away)
    {
        store.Away = away;

        // Logged and never thrown.
        _ = ChoreAccess.TellAwayAsync(IPlatformApplication.Current!.Services, Today);
    }
}
