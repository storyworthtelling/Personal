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
        if (LiveSession.Current is not null)
        {
            StartActivity(typeof(SessionActivity));
            return;
        }

        // No session runs: the watch's own Do Not Disturb is put back if Beat left it on (a crash mid-set), and any
        // finished session still on the watch is tried again (A29).
        QuietHold.Moved(this, false);
        var context = ApplicationContext!;
        Screens.Unwatched(Task.Run(() => HandBack.RetryAsync(context, HandBackCue.Opened)));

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
        trouble = reply.Trouble;
        if (reply.Today is { } today)
        {
            TodayHold.Shared.Keep(today, DateTimeOffset.Now);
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

    // Start is the owner's tap (A25): the session begins now, from today's held answer.
    private void Begin()
    {
        if (TodayHold.Shared.For(Day(DateTimeOffset.Now))?.Workout is not { Exercises.Count: > 0 } workout || LiveSession.Current is not null)
        {
            return;
        }
        LiveSession.Begin(workout, DateTimeOffset.Now);
        StartActivity(typeof(SessionActivity));
    }

    private static DateOnly Day(DateTimeOffset now) => DateOnly.FromDateTime(now.LocalDateTime);
}
