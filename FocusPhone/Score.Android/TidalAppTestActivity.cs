using Android.App;
using Android.Content;
using Android.Media.Session;
using Android.OS;
using Android.Views;
using Android.Widget;
using Codex.Domain.Design;
using Codex.Domain.Diagnostics;
using Codex.Domain.Music;
using Codex.Ui;
using Storyworthtelling.Diagnostics;

namespace Score;

/// <summary>
/// Diagnostics → Test TIDAL's app. Asks TIDAL's own app for one saved song through Android's media controls and says
/// whether the right song played, whether it was the whole song and whether anything came up over Score. It decides
/// whether Score can play TIDAL songs with TIDAL out of sight; nothing else in Score uses it.
/// </summary>
[Activity(Label = "Test TIDAL’s app", Exported = false, LaunchMode = Android.Content.PM.LaunchMode.SingleTop,
    Theme = "@style/Theme.FocusPhone.Paper")]
public class TidalAppTestActivity : Activity
{
    // TIDAL is left in front longer than Flyleaf's ten seconds, or the shelf would hide it as opened and closed.
    private static readonly TimeSpan InFront = TimeSpan.FromSeconds(14);

    private static readonly TimeSpan ComingBack = TimeSpan.FromSeconds(4);

    private static readonly TimeSpan Look = TimeSpan.FromMilliseconds(500);

    private readonly List<TidalAppAttempt> attempts = [];

    private TidalApp? tidal;
    private LinearLayout? column;
    private Track? song;
    private string? status;
    private string? problem;
    private bool running;
    private bool resumed;
    private bool covered;
    private bool gone;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        TapWatch.Attach(this, "Test TIDAL’s app");
        PaperTransitions.Apply(this);
        // A dark screen would pause Score and read as TIDAL coming up over it.
        Window!.AddFlags(WindowManagerFlags.KeepScreenOn);

        tidal = new TidalApp(this);
        song = TidalAppTest.Choose(new SavedTidalTracksStore(this).Load());

        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var scroll = new ScrollView(this);
        column = new LinearLayout(this) { Orientation = Orientation.Vertical };
        scroll.AddView(column);

        var framed = BinderFrame.Wrap(
            this, "Test TIDAL’s app", ScoreShellAreas.All[ScoreShellAreas.Settings].Hue, scroll,
            ScoreShellAreas.All, ScoreShellAreas.Settings, SwitchArea);
        root.AddView(framed, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });
        BinderFrame.SetBar(framed, PaperUi.BottomBar(this,
            PaperUi.SecondaryButton(this, "Open TIDAL", () => Run(TestInFrontAsync)),
            PaperUi.PrimaryButton(this, "Run the test", () => Run(TestBehindAsync))));
        SetContentView(root);
        Bind();
    }

    protected override void OnResume()
    {
        base.OnResume();
        resumed = true;
    }

    protected override void OnPause()
    {
        resumed = false;
        covered = true;
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        gone = true;
        tidal?.Dispose();
        base.OnDestroy();
    }

    private void SwitchArea(int index)
    {
        ScoreActivity.PendingArea = index;
        var intent = new Intent(this, typeof(ScoreActivity));
        intent.AddFlags(ActivityFlags.ReorderToFront);
        StartActivity(intent);
        Finish();
    }

    private void Bind()
    {
        if (gone)
        {
            return;
        }

        column!.RemoveAllViews();
        Add(PaperUi.Body(this, song is null
            ? "Save a TIDAL song from Discover first. The test needs one to play."
            : $"This asks TIDAL’s own app to play “{song.DisplayTitle}” while Score stays on the screen. It takes "
              + "about two minutes. Leave the phone alone until it’s done."));
        if (status is not null)
        {
            Add(PaperUi.StatusLine(this, status));
        }

        if (problem is not null)
        {
            Add(PaperUi.ProblemLine(this, problem));
            if (!TidalApp.HasAccess(this))
            {
                Add(PaperUi.QuietButton(this, "Notification access", () => StartActivity(TidalApp.AccessSettings())));
            }
        }

        if (attempts.Count > 0 && !running)
        {
            Add(PaperUi.Heading(this, TidalAppTest.Verdict(attempts)));
        }

        foreach (var attempt in attempts)
        {
            Add(PaperUi.Secondary(this, TidalAppTest.Words(attempt)));
        }

        Add(PaperUi.Secondary(this, "Open TIDAL plays the song by bringing TIDAL to the front for a moment, then tries to "
            + "bring Score back over it."));
    }

    private void Add(View view) => column!.AddView(view,
        new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            BottomMargin = PaperTheme.Dp(this, DesignTokens.Space.X4),
        });

    private void Say(string words)
    {
        status = words;
        Bind();
    }

    private async void Run(Func<Track, Task> test)
    {
        if (running || song is null)
        {
            return;
        }

        running = true;
        problem = null;
        var action = TapWatch.Action(ScoreKeyActions.TidalAppTest, TimeSpan.FromMinutes(4));
        try
        {
            await test(song);
            action.Succeeded();
        }
        catch (Exception e)
        {
            AudioDiagnostics.LogWarning("Tidal", "The test of TIDAL’s app stopped", e);
            action.Failed("the test stopped");
            problem = PlainError.Describe(e, "TIDAL");
        }
        finally
        {
            running = false;
            status = null;
            Bind();
        }
    }

    private async Task TestBehindAsync(Track track)
    {
        attempts.Clear();
        Say("Looking for TIDAL…");
        var reach = await tidal!.ReachAsync();
        AudioDiagnostics.LogInfo("Tidal", TidalAppTest.ReachLine(reach,
            tidal.Says(PlaybackState.ActionPlayFromUri), tidal.Says(PlaybackState.ActionPlayFromSearch),
            tidal.Says(PlaybackState.ActionSeekTo)));
        problem = TidalAppTest.Problem(reach);
        if (problem is not null)
        {
            return;
        }

        foreach (var request in new[] { TidalAppRequest.Link, TidalAppRequest.Search })
        {
            Say(request == TidalAppRequest.Link ? "Asking TIDAL by the song’s link…" : "Asking TIDAL by the song’s name…");
            tidal.Pause();
            await Task.Delay(Look);
            covered = !resumed;
            var watch = new TidalAppWatch(track.DisplayTitle, DateTimeOffset.UtcNow);
            tidal.Ask(request, track);
            var outcome = await FollowAsync(watch);
            Keep(new TidalAppAttempt(request, outcome, covered, watch.Took, watch.StartedFrom, watch.Length));
            if (gone || attempts[^1].IsOutOfSight)
            {
                return;
            }
        }
    }

    private async Task TestInFrontAsync(Track track)
    {
        Say("Looking for TIDAL…");
        var reach = await tidal!.ReachAsync();
        // Opening TIDAL is what gives it a session, so having none yet is no reason to stop.
        problem = reach == TidalAppReach.NothingOpen ? null : TidalAppTest.Problem(reach);
        if (problem is not null)
        {
            return;
        }

        Say("Opening the song in TIDAL…");
        tidal.Pause();
        attempts.RemoveAll(attempt => attempt.Request == TidalAppRequest.InFront);
        var asked = DateTimeOffset.UtcNow;
        var watch = new TidalAppWatch(track.DisplayTitle, asked);
        StartActivity(TidalApp.Opening(track));
        var cameBack = false;
        var outcome = await FollowAsync(watch, async () =>
        {
            if (cameBack || DateTimeOffset.UtcNow - asked < InFront)
            {
                return;
            }

            StartActivity(new Intent(this, typeof(TidalAppTestActivity))
                .AddFlags(ActivityFlags.ReorderToFront | ActivityFlags.SingleTop));
            await Task.Delay(ComingBack);
            cameBack = resumed;
        }, asked + InFront + ComingBack);
        Keep(new TidalAppAttempt(TidalAppRequest.InFront, outcome, true, watch.Took, watch.StartedFrom, watch.Length, cameBack));
    }

    /// <summary>Reads TIDAL's session twice a second until the watch has its answer, and pauses the song.</summary>
    private async Task<TidalAppOutcome> FollowAsync(
        TidalAppWatch watch, Func<Task>? eachLook = null, DateTimeOffset noSoonerThan = default)
    {
        TidalAppOutcome? outcome = null;
        while (!gone)
        {
            await Task.Delay(Look);
            if (eachLook is not null)
            {
                await eachLook();
            }

            tidal!.FindSession();
            outcome ??= watch.Observe(tidal.Read(), DateTimeOffset.UtcNow);
            if (outcome is { } settled && DateTimeOffset.UtcNow >= noSoonerThan)
            {
                tidal.Pause();
                return settled;
            }
        }

        return outcome ?? TidalAppOutcome.Ignored;
    }

    private void Keep(TidalAppAttempt attempt)
    {
        attempts.Add(attempt);
        AudioDiagnostics.LogInfo("Tidal", TidalAppTest.AttemptLine(attempt));
        Bind();
    }
}
