using Android.App;
using Android.Content;
using Android.Views;
using Android.Widget;
using Watch.Domain.Beat;
using Watch.Domain.Design;
using Watch.Ui.Wear;

namespace Beat.Wear;

/// <summary>The round screen in pixels: the mockups place everything in fractions of its radius (<see cref="BeatLayout"/>).</summary>
internal sealed class Round
{
    public Round(Context context)
    {
        var metrics = context.Resources!.DisplayMetrics!;
        Radius = Math.Min(metrics.WidthPixels, metrics.HeightPixels) / 2f;
    }

    public float Radius { get; }

    public int Px(double fraction) => (int)Math.Round(fraction * Radius);
}

/// <summary>What Beat's two screens share (P14 D3): the black ground with the time at the top, and words on the mockup's lines.</summary>
internal static class Screens
{
    public static FrameLayout Build(Activity screen, Round round)
    {
        var root = new FrameLayout(screen);
        root.SetBackgroundColor(WatchPaints.Of(WatchTokens.Ground));
        var time = new WatchTimeView(screen);
        root.AddView(time, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Top | GravityFlags.CenterHorizontal)
        {
            TopMargin = Math.Max(0, round.Px(BeatLayout.TimeCentre) - time.LineHeight / 2),
        });
        screen.SetContentView(root);
        return root;
    }

    /// <summary>Words centred on a line the mockup draws at <paramref name="centre"/> (a fraction of the radius from the top).</summary>
    public static WatchTextView Line(Activity screen, FrameLayout root, Round round, double centre, WatchType type = WatchType.Line, WatchTone tone = WatchTone.Ink)
    {
        var words = new WatchTextView(screen) { Type = type, Tone = tone, Gravity = GravityFlags.CenterHorizontal };
        root.AddView(words, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Top)
        {
            LeftMargin = round.Px(BeatLayout.GlyphSide),
            RightMargin = round.Px(BeatLayout.GlyphSide),
            TopMargin = Math.Max(0, round.Px(centre) - words.LineHeight / 2),
        });
        return words;
    }

    /// <summary>
    /// Words centred at a point the mockup draws (P14 D4; mock: A run's columns): <paramref name="across"/> and
    /// <paramref name="down"/> are fractions of the radius from the left and the top, the cell half a radius wide.
    /// </summary>
    public static WatchTextView Cell(Activity screen, FrameLayout root, Round round, double across, double down, WatchType type, WatchTone tone = WatchTone.Ink)
    {
        var words = new WatchTextView(screen) { Type = type, Tone = tone, Gravity = GravityFlags.CenterHorizontal };
        var width = round.Px(BeatLayout.MovingWidth);
        root.AddView(words, new FrameLayout.LayoutParams(width, ViewGroup.LayoutParams.WrapContent, GravityFlags.Top | GravityFlags.Left)
        {
            LeftMargin = Math.Max(0, round.Px(across) - width / 2),
            TopMargin = Math.Max(0, round.Px(down) - words.LineHeight / 2),
        });
        return words;
    }

    /// <summary>The glyph at the head of a screen, where Dash's sits.</summary>
    public static BeatGlyphView Glyph(Activity screen, FrameLayout root, Round round)
    {
        var glyph = new BeatGlyphView(screen);
        root.AddView(glyph, new FrameLayout.LayoutParams(round.Px(BeatLayout.GlyphSide), round.Px(BeatLayout.GlyphSide), GravityFlags.Top | GravityFlags.CenterHorizontal)
        {
            TopMargin = round.Px(BeatLayout.GlyphTop),
        });
        return glyph;
    }

    /// <summary>A quieter choice (Stop): a word in the grey that is a whole touch target.</summary>
    public static WatchTextView Choice(Activity screen, FrameLayout root, Round round, string label, double centre)
    {
        var choice = new WatchTextView(screen) { Tone = WatchTone.Soft, Label = label, Clickable = true, Focusable = true, Gravity = GravityFlags.Center };
        var target = (int)Math.Ceiling(WatchPaints.TouchTarget(screen));
        choice.SetMinHeight(target);
        choice.SetMinWidth(target);
        root.AddView(choice, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, target, GravityFlags.Top | GravityFlags.CenterHorizontal)
        {
            TopMargin = round.Px(centre) - target / 2,
        });
        return choice;
    }

    /// <summary>Shows or hides views together.</summary>
    public static void Show(bool shown, params View[] views)
    {
        foreach (var view in views)
        {
            view.Visibility = shown ? ViewStates.Visible : ViewStates.Gone;
        }
    }

    /// <summary>Work on the pool whose result the screen draws, back on the screen's own thread, if the screen is still there.</summary>
    public static void WhenDone<T>(Activity screen, Task<T> working, T fallback, Action<T> show) =>
        working.ContinueWith(
            done =>
            {
                var result = fallback;
                if (done.IsFaulted)
                {
                    BeatLog.Quiet("BEAT work for a screen stopped", done.Exception!.GetBaseException());
                }
                else
                {
                    result = done.Result;
                }
                screen.RunOnUiThread(() =>
                {
                    if (!screen.IsFinishing && !screen.IsDestroyed)
                    {
                        show(result);
                    }
                });
            },
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default);

    /// <summary>Work nobody waits for: anything unforeseen is logged by its shape.</summary>
    public static void Unwatched(Task working) =>
        working.ContinueWith(
            static done => BeatLog.Quiet("BEAT background work stopped", done.Exception!.GetBaseException()),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
}
