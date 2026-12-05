using Android.App;
using Android.Views;
using Android.Widget;
using Watch.Domain.Design;
using Watch.Domain.Wave;
using Watch.Ui.Wear;

namespace Wave.Wear;

/// <summary>
/// A Wave list screen's frame (P14 C4; mock: Browse, Podcasts): true black, the time pinned at the top, a heading and rows in a
/// column the crown scrolls (WD §9), and the quiet line. Places are <see cref="WaveLayout"/>'s fractions of the face's radius.
/// </summary>
internal sealed class WaveScreen
{
    private readonly Activity screen;
    private readonly float radius;

    public WaveScreen(Activity screen, double top)
    {
        this.screen = screen;
        var metrics = screen.Resources!.DisplayMetrics!;
        radius = Math.Min(metrics.WidthPixels, metrics.HeightPixels) / 2f;
        Target = (int)Math.Ceiling(WatchPaints.TouchTarget(screen));

        Root = new FrameLayout(screen);
        Root.SetBackgroundColor(WatchPaints.Of(WatchTokens.Ground));
        Column = new LinearLayout(screen) { Orientation = Orientation.Vertical };
        Column.SetPadding(0, Math.Max(0, Px(top) - Target / 2), 0, Px(WaveLayout.ListTitleCentre) + Target);
        Scroll = new ScrollView(screen) { Focusable = true, FocusableInTouchMode = true, VerticalScrollBarEnabled = false };
        Scroll.AddView(Column, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        Root.AddView(Scroll, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        var time = new WatchTimeView(screen);
        Root.AddView(time, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Top | GravityFlags.CenterHorizontal)
        {
            TopMargin = Math.Max(0, Px(WaveLayout.TimeCentre) - time.LineHeight / 2),
        });

        Status = new WatchTextView(screen) { Tone = WatchTone.Soft, Visibility = ViewStates.Gone, Gravity = GravityFlags.CenterHorizontal };
        screen.SetContentView(Root);
        Scroll.RequestFocus();
    }

    public FrameLayout Root { get; }

    public ScrollView Scroll { get; }

    public LinearLayout Column { get; }

    public WatchTextView Status { get; }

    public int Target { get; }

    public int Px(double fraction) => (int)Math.Round(fraction * radius);

    /// <summary>A heading over the rows (mock: "Up next").</summary>
    public void Heading(string words)
    {
        var heading = new WatchTextView(screen) { Type = WatchType.Glance, Weight = WatchWeight.SemiBold, Label = words, Gravity = GravityFlags.CenterHorizontal };
        Column.AddView(heading, Centred());
    }

    /// <summary>A row: its words, and a quieter line under them when there is one, the whole row one touch target or more.</summary>
    public LinearLayout Row(string label, string? detail, WatchWeight weight)
    {
        var row = new LinearLayout(screen) { Orientation = Orientation.Vertical, Clickable = true, Focusable = true };
        row.SetMinimumHeight(Target);
        row.SetGravity(GravityFlags.Center);
        var words = new WatchTextView(screen) { Type = WatchType.Line, Weight = weight, Label = label, Gravity = GravityFlags.CenterHorizontal };
        words.SetMaxLines(1);
        row.AddView(words, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        if (!string.IsNullOrEmpty(detail))
        {
            var quiet = new WatchTextView(screen) { Type = WatchType.Small, Tone = WatchTone.Soft, Label = detail, Gravity = GravityFlags.CenterHorizontal };
            quiet.SetMaxLines(1);
            row.AddView(quiet, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        }
        row.ContentDescription = string.IsNullOrEmpty(detail) ? label : $"{label}, {detail}";
        Column.AddView(row, Centred());
        return row;
    }

    /// <summary>The quiet line (WD §6): a sentence, or nothing.</summary>
    public void Say(string? sentence)
    {
        if (sentence is null)
        {
            Status.Visibility = ViewStates.Gone;
            return;
        }
        Status.Sentence = sentence;
        Status.Visibility = ViewStates.Visible;
    }

    /// <summary>Clears the rows, keeping the quiet line at the top of the column.</summary>
    public void Clear()
    {
        Column.RemoveAllViews();
        Column.AddView(Status, Centred());
    }

    private LinearLayout.LayoutParams Centred() =>
        new(Px(WaveLayout.ListWidth), ViewGroup.LayoutParams.WrapContent) { Gravity = GravityFlags.CenterHorizontal };
}
