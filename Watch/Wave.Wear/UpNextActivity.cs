using Android.App;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Widget;
using Watch.Domain;
using Watch.Domain.Design;
using Watch.Domain.Wave;
using Watch.Ui.Wear;

namespace Wave.Wear;

/// <summary>
/// Up next (P14 C4, W-6.1.3, W-6.1.4, A18; mock: Podcasts): what a queue plays after the item playing (<see cref="UpNext"/>), a
/// song as its title over its artist, an episode as its show over its title and the time left. A row opens its choices, Play
/// and Remove. Remove is undo-first (WD §9, O5), as Dash's file and delete are: the item leaves the queue at once (one edit,
/// sent as the queue is), the screen becomes the Undo ring in Wave's glass, and a tap inside the window puts it back where it
/// was as a later edit; when the ring empties the removal stands. The podcasts' list ends with All shows, into browse.
/// </summary>
[Activity(Name = WatchIdentity.WaveUpNextName, Exported = false)]
public sealed class UpNextActivity : Activity
{
    private const string MediumExtra = "medium"; // not copy: an extra's name, holding which queue (music or podcasts)

    private WaveScreen screen = null!;
    private WaveMedium medium;
    private UndoRingView ring = null!;
    private WatchTextView removedLine = null!;
    private WatchTextView prompt = null!;
    private QueueUndo? undo;
    private long openedAt;

    public static Intent For(Context context, WaveMedium medium) =>
        new Intent(context, typeof(UpNextActivity)).PutExtra(MediumExtra, medium.ToString());

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        medium = Enum.TryParse<WaveMedium>(Intent?.GetStringExtra(MediumExtra), out var asked) ? asked : WaveMedium.Podcast;
        screen = new WaveScreen(this, WaveLayout.ListTitleCentre);

        ring = new UndoRingView(this) { App = WatchApp.Wave, GlyphCentre = WaveLayout.UndoGlyphCentre, Visibility = ViewStates.Gone };
        screen.Root.AddView(ring, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        removedLine = Centred(WatchType.Line, WatchWeight.SemiBold, WaveLayout.UndoTitleCentre);
        prompt = Centred(WatchType.Small, WatchWeight.Regular, WaveLayout.UndoPromptCentre);
        prompt.Label = WaveWords.TapToUndo;
        DrawList();
    }

    protected override void OnResume()
    {
        base.OnResume();
        if (undo is null)
        {
            DrawList();
        }
    }

    private void DrawList()
    {
        screen.Clear();
        screen.Heading(WaveWords.UpNext);
        var rows = UpNext.Rows(WaveSession.Playback.Queue(medium), WaveSession.Library, WaveQueueSend.Playing(medium));
        screen.Say(rows.Count == 0 ? WaveWords.NothingUpNext : null);
        foreach (var row in rows)
        {
            var view = screen.Row(row.Label, row.Detail, WatchWeight.Medium);
            view.Click += (_, _) => DrawChoices(row);
        }
        if (medium == WaveMedium.Podcast)
        {
            screen.Row(WaveWords.AllShows, null, WatchWeight.Regular).Click += (_, _) => StartActivity(BrowseActivity.For(this, new BrowseTarget(BrowseKind.Shows)));
        }
        screen.Scroll.ScrollTo(0, 0);
        screen.Scroll.RequestFocus();
    }

    private void DrawChoices(UpNextRow row)
    {
        screen.Clear();
        screen.Heading(row.Label);
        screen.Say(null);
        foreach (var choice in UpNext.Choices)
        {
            var view = screen.Row(WaveWords.For(choice), null, WatchWeight.Regular);
            view.Click += (_, _) =>
            {
                if (choice == ItemChoice.Remove)
                {
                    Remove(row);
                }
                else
                {
                    Play(row);
                }
            };
        }
    }

    private void Play(UpNextRow row)
    {
        var held = WaveSession.Playback.Queue(medium);
        var change = QueueEdits.PlayNow(held, row.Id, WaveSide.Watch, DateTimeOffset.UtcNow);
        var resume = change.Queue.Items.FirstOrDefault(entry => entry.Id == row.Id)?.Resume ?? TimeSpan.Zero;
        var start = new StartHere(medium, row.Id, resume, true, PlaybackRate.Recorded);
        var context = ApplicationContext!;
        Background(Task.Run(async () =>
        {
            await WaveQueueSend.SendAsync(context, change.Queue);
            WaveSession.Said = await WristStarter.StartAsync(context, start);
        }), failure => WaveLog.Quiet("WAVE playing from up next stopped", failure));
        StartActivity(new Intent(this, typeof(NowPlayingActivity)).AddFlags(ActivityFlags.ClearTop | ActivityFlags.SingleTop));
        Finish();
    }

    private void Remove(UpNextRow row)
    {
        if (QueueEdits.Remove(WaveSession.Playback.Queue(medium), row.Id, WaveSide.Watch, DateTimeOffset.UtcNow) is not { } removal)
        {
            DrawList();
            return;
        }
        var context = ApplicationContext!;
        Background(Task.Run(() => WaveQueueSend.SendAsync(context, removal.Queue)), failure => WaveLog.Quiet("WAVE removing from up next stopped", failure));

        var window = UndoRingView.WindowFor(this);
        undo = new QueueUndo(removal, window);
        openedAt = SystemClock.UptimeMillis();
        screen.Scroll.Visibility = ViewStates.Gone;
        removedLine.Label = WaveWords.Removed(row.Label);
        removedLine.Visibility = ViewStates.Visible;
        prompt.Visibility = ViewStates.Visible;
        ring.Visibility = ViewStates.Visible;
        ring.Open(window, Undo, Closed);
    }

    private void Undo()
    {
        if (undo?.Undo(WaveSession.Playback.Queue(medium), TimeSpan.FromMilliseconds(SystemClock.UptimeMillis() - openedAt), WaveSide.Watch, DateTimeOffset.UtcNow) is { } restored)
        {
            var context = ApplicationContext!;
            Background(Task.Run(() => WaveQueueSend.SendAsync(context, restored)), failure => WaveLog.Quiet("WAVE putting back into up next stopped", failure));
        }
        Closed();
    }

    private void Closed()
    {
        undo?.Close();
        undo = null;
        ring.Visibility = ViewStates.Gone;
        removedLine.Visibility = ViewStates.Gone;
        prompt.Visibility = ViewStates.Gone;
        screen.Scroll.Visibility = ViewStates.Visible;
        if (!IsFinishing && !IsDestroyed)
        {
            DrawList();
        }
    }

    private WatchTextView Centred(WatchType type, WatchWeight weight, double centre)
    {
        var view = new WatchTextView(this) { Type = type, Weight = weight, Tone = type == WatchType.Small ? WatchTone.Soft : WatchTone.Ink, Visibility = ViewStates.Gone, Gravity = GravityFlags.CenterHorizontal };
        view.SetMaxLines(1);
        screen.Root.AddView(view, new FrameLayout.LayoutParams(screen.Px(WaveLayout.ListWidth), ViewGroup.LayoutParams.WrapContent, GravityFlags.Top | GravityFlags.CenterHorizontal)
        {
            TopMargin = Math.Max(0, screen.Px(centre) - view.LineHeight / 2),
        });
        return view;
    }

    // Work on the pool whose failure is logged by the line the caller names.
    private static void Background(Task working, Action<Exception> stopped) =>
        working.ContinueWith(
            done => stopped(done.Exception!.GetBaseException()),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
}
