using Android.App;
using Android.OS;
using Android.Views;
using Android.Widget;
using Watch.Domain;
using Watch.Domain.Beat;
using Watch.Domain.Design;
using Watch.Ui.Wear;

[assembly: Application(Label = "Beat", Icon = "@mipmap/ic_launcher", AllowBackup = false, Theme = "@android:style/Theme.DeviceDefault.NoActionBar")] // not copy: the app's name, which only the watch's settings and app list show (A48)

namespace Beat.Wear;

/// <summary>
/// Today's workout, Beat's first screen (P14 D3, W-7.1.2, A25; mock: Today's workout): the time and Beat's glyph at the top,
/// today's session by its kind, its length and how many exercises, Start, and the morning's change under it ("Swapped from a
/// run"). A rest day says so and offers no Start. Asked of Constitution each time the screen comes back and today's answer is
/// older than <see cref="TodayHold.Fresh"/>, and held in memory only (<see cref="TodayHold"/>); while asked, or when the phone
/// could not be reached, one plain sentence (WD §6). Coming back while a session runs, it hands the owner straight back to it;
/// with none running, it puts the watch's Do Not Disturb back if Beat left it on, and tries again any session still held.
/// Since the release D fix round, part 2, Do Not Disturb is told on every return (<see cref="TodayResume"/>), a live session
/// included: held only while the session's service keeps it in a set, so a session whose screen and service went no longer
/// leaves priority mode on; a live session no service keeps is checkpointed and let go. Each return, and each answer, also
/// lets Beat's log go to Constitution when the phone is near (<see cref="BeatLogRelay"/>).
/// </summary>
[Activity(Name = WatchIdentity.BeatTodayActivityName, MainLauncher = true, Exported = true, Icon = "@mipmap/ic_launcher")]
public sealed class TodayActivity : Activity
{
    private BeatGlyphView glyph = null!;
    private WatchTextView title = null!;
    private WatchTextView summary = null!;
    private WatchPillView start = null!;
    private WatchTextView change = null!;
    private WatchTextView quiet = null!;
    private BeatTrouble? trouble;
    private bool asking;

    // Set as the session screen is opened from a permission's answer, which comes just before this screen resumes: the resume
    // must not open it a second time.
    private bool opening;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        var round = new Round(this);
        var root = Screens.Build(this, round);
        glyph = Screens.Glyph(this, root, round);
        title = Screens.Line(this, root, round, BeatLayout.TodayTitle, WatchType.Glance);
        title.Weight = WatchWeight.SemiBold;
        summary = Screens.Line(this, root, round, BeatLayout.TodaySummary, tone: WatchTone.Soft);

        start = new WatchPillView(this) { App = WatchApp.Beat, Label = BeatWords.Start, DrawnHeight = round.Px(BeatLayout.PillHeight) };
        start.SetMinWidth(round.Px(BeatLayout.StartWidth));
        var height = (int)Math.Ceiling(WatchPaints.TouchTarget(this));
        root.AddView(start, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, height, GravityFlags.Top | GravityFlags.CenterHorizontal)
        {
            TopMargin = round.Px(BeatLayout.StartCentre) - height / 2,
        });
        start.Click += (_, _) => Begin();

        change = Screens.Line(this, root, round, BeatLayout.TodayChange, WatchType.Small, WatchTone.Soft);
        quiet = Screens.Line(this, root, round, BeatLayout.TodayQuiet, WatchType.Small, WatchTone.Soft);
    }

    protected override void OnResume()
    {
        base.OnResume();
        var context = ApplicationContext!;
        var live = LiveSession.Current;
        var step = TodayResume.Decide(live is not null, SessionService.Kept, live?.HoldsQuiet == true);

        // Do Not Disturb is told first, whatever runs: held for a set the service keeps, else put back if Beat left it on (a
        // crash mid-set, a session whose service went).
        QuietHold.Moved(this, step.QuietInSet);
        if (step.EndStale && live is not null)
        {
            SessionService.LetGo(context, live);
        }
        if (step.OpenSession)
        {
            if (!opening)
            {
                StartActivity(typeof(SessionActivity));
            }
            opening = false;
            return;
        }

        // No session runs: any finished session still on the watch, and any checkpoint a dead process left, is tried again (A29).
        Screens.Unwatched(Task.Run(async () =>
        {
            await HandBack.RetryAsync(context, HandBackCue.Opened);
            await BeatLogRelay.Paced(context);
        }));
        Screens.Unwatched(Task.Run(() => HealthSession.EndLeftOverAsync(context)));

        var now = DateTimeOffset.Now;
        if (!asking && TodayHold.Shared.NeedsAsk(Day(now), now))
        {
            asking = true;
            Screens.WhenDone(this, Task.Run(() => ConstitutionLink.Shared.AskTodayAsync(context)), new TodayReply(null, BeatTrouble.NoAnswer), Answered);
        }
        Render();
    }

    private void Answered(TodayReply reply)
    {
        asking = false;
        var context = ApplicationContext!;
        Screens.Unwatched(Task.Run(() => BeatLogRelay.Paced(context)));
        trouble = reply.Trouble;
        if (reply.Today is { } today)
        {
            TodayHold.Shared.Keep(today, DateTimeOffset.Now);

            // The eating-out card (P14 E2): with the phone answering, its own ask on beat/dinner (release E fix round) sets the next
            // check, or lets the alarm go when the household has no dinner hour.
            Screens.Unwatched(Task.Run(() => DinnerCheck.RunAsync(context, carried: null)));
        }
        Render();
    }

    private void Render()
    {
        var today = TodayHold.Shared.For(Day(DateTimeOffset.Now));
        var screen = TodayScreen.Of(today, trouble, asking);
        glyph.Quiet = today?.Workout is null;
        Say(title, screen.Title);
        Say(summary, screen.Summary);
        Say(change, screen.Change);
        Say(quiet, screen.Quiet);
        Screens.Show(screen.Startable, start);
    }

    private static void Say(WatchTextView words, string? line)
    {
        words.Label = line ?? string.Empty;
        Screens.Show(line is not null, words);
    }

    // Start is the owner's tap (A25): the sensors the session needs are asked for first, on this screen, and the session
    // begins with whatever the answer allows (P14 D4).
    private void Begin()
    {
        if (Workout() is not { } workout || LiveSession.Current is not null)
        {
            return;
        }
        var missing = SensorAccess.Missing(this, workout.Kind);
        if (missing.Length == 0)
        {
            Go(workout, true, true, false);
            return;
        }
        BeatLog.Info(BeatLogLines.Health(BeatHealthEvent.SensorsAsked));
        RequestPermissions(missing, SensorAccess.Request);
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Android.Content.PM.Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode != SensorAccess.Request || Workout() is not { } workout || LiveSession.Current is not null)
        {
            return;
        }
        var missing = SensorAccess.Missing(this, workout.Kind);
        var heart = !missing.Contains(SensorAccess.Heart);
        var steps = !missing.Contains(SensorAccess.Steps);
        var trouble = HealthPlan.Trouble(workout.Kind, heart, steps);
        BeatLog.Info(BeatLogLines.Health(trouble switch
        {
            SensorTrouble.HeartRefused => BeatHealthEvent.HeartRefused,
            SensorTrouble.StepsRefused => BeatHealthEvent.StepsRefused,
            _ => BeatHealthEvent.SensorsAllowed,
        }));
        Go(workout, heart, steps, true);
    }

    private void Go(BeatWorkout workout, bool heart, bool steps, bool answered)
    {
        LiveSession.Begin(workout, DateTimeOffset.Now, heart, steps);
        SessionService.Begin(this);
        opening = answered;
        StartActivity(typeof(SessionActivity));
    }

    private BeatWorkout? Workout() =>
        TodayHold.Shared.For(Day(DateTimeOffset.Now))?.Workout is { Exercises.Count: > 0 } workout ? workout : null;

    private static DateOnly Day(DateTimeOffset now) => DateOnly.FromDateTime(now.LocalDateTime);
}
