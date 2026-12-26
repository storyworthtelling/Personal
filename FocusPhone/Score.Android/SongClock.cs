using Android.OS;
using Android.Views;

namespace Score;

/// <summary>
/// Where the song is, often enough to follow by the beat, told only while the view that follows it is on the screen. The
/// shell's own tick comes once a second, which a chord would be late by.
/// </summary>
internal sealed class SongClock(ScorePlayback playback, Action<double> tick)
{
    private const int PlayingMs = 60;
    private const int WaitingMs = 250;

    private readonly Handler handler = new(Looper.MainLooper!);
    private View? followed;
    private bool held;
    private int run;

    /// <summary>Ticks for this view until it leaves the screen or another takes its place.</summary>
    public void Follow(View view)
    {
        followed = view;
        view.ViewAttachedToWindow += (_, _) => Start(view);
        view.ViewDetachedFromWindow += (_, _) =>
        {
            if (followed == view)
            {
                followed = null;
                run++;
            }
        };
    }

    /// <summary>Score went to the back.</summary>
    public void Hold()
    {
        held = true;
        run++;
    }

    public void Go()
    {
        held = false;
        if (followed is { IsAttachedToWindow: true } view)
        {
            Start(view);
        }
    }

    private void Start(View view)
    {
        var mine = ++run;
        Tick();

        void Tick()
        {
            if (mine != run || held || followed != view)
            {
                return;
            }

            tick(playback.Position.TotalSeconds);
            handler.PostDelayed(Tick, playback.IsPlaying ? PlayingMs : WaitingMs);
        }
    }
}
