using Android.App;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.App;
using Codex.Domain.Design;
using Codex.Domain.Plate;
using Codex.Ui;
using Storyworthtelling.Materials.Android;
using Storyworthtelling.Time;

namespace Plate;

/// <summary>
/// One video, open (owner's approval, Dec 2026): it plays here, full width, with a pencil line for where it is. A tap
/// on the picture plays or pauses it; the pencilled play mark shows while it is still. There are no editing tools for a
/// video. Send and Delete answer the Darkroom exactly as the picture editor's do, so a video leaves the room by the
/// same one road: Send writes it to the camera roll, Delete is undo-first.
/// </summary>
[Activity(Label = "Plate", Theme = "@style/Theme.FocusPhone.Paper.AppCompat")]
public class ClipActivity : AppCompatActivity
{
    private string itemId = string.Empty;
    private VideoView? player;
    private PlayMarkView? mark;
    private ClipLine? line;
    private TextView? where;
    private TextView? total;
    private readonly Handler ticks = new(Looper.MainLooper!);
    private long lastSaidSecond = -1;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        TapWatch.Attach(this);
        PaperTransitions.Apply(this);

        var store = new DarkroomStore(this);
        itemId = Intent?.GetStringExtra(EditorActivity.ItemExtra) ?? string.Empty;
        var item = store.Load().Items.FirstOrDefault(entry => entry.Id == itemId);
        var file = new Java.IO.File(store.Directory(), itemId);
        if (item is null || !file.Exists())
        {
            // Deleted from under us, or never written: a player with nothing in it is a dead end.
            Finish();
            return;
        }

        SetContentView(BuildLayout(item, file));
    }

    private View BuildLayout(DarkroomItem item, Java.IO.File file)
    {
        var gap = PaperTheme.Dp(this, DesignTokens.Space.X2);
        var page = new LinearLayout(this) { Orientation = Orientation.Vertical };
        page.AddView(PaperUi.Secondary(this, DarkroomWords.Origin(item)));

        var stage = new FrameLayout(this);
        stage.SetBackgroundColor(PaperTheme.PaperShade);
        player = new VideoView(this);
        player.SetVideoPath(file.AbsolutePath);
        player.Prepared += (_, args) =>
        {
            // The first frame, still, under the play mark, rather than a blank box.
            player.SeekTo(1);
            Said(0, player.Duration);
        };
        player.Completion += (_, _) => Stopped();
        player.Error += (_, args) =>
        {
            HeadLog.Warn("Plate", $"A video wouldn’t play: {args.What}"); // not copy: a log line
            args.Handled = true;
            page.AddView(PaperUi.ProblemLine(this, "This video won’t play here. It can still be sent."), 1);
        };
        stage.AddView(player, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent, GravityFlags.Center));
        mark = new PlayMarkView(this);
        var markSide = PaperTheme.Dp(this, DesignTokens.Space.X16);
        stage.AddView(mark, new FrameLayout.LayoutParams(markSide, markSide, GravityFlags.Center));

        // The whole picture is the button: tap to play or pause.
        stage.Clickable = true;
        stage.ContentDescription = Describe(item, playing: false);
        stage.Click += (_, _) =>
        {
            if (player.IsPlaying)
            {
                player.Pause();
                Stopped();
            }
            else
            {
                player.Start();
                mark.Visibility = ViewStates.Gone;
                stage.ContentDescription = Describe(item, playing: true);
                ticks.Post(Tick);
            }
        };
        var stageLayout = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 };
        stageLayout.SetMargins(0, gap, 0, 0);
        page.AddView(stage, stageLayout);

        line = new ClipLine(this, fraction =>
        {
            if (player.Duration > 0)
            {
                player.SeekTo((int)(fraction * player.Duration));
                Said(player.CurrentPosition, player.Duration);
            }
        });
        var lineLayout = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, PaperTheme.Dp(this, DesignTokens.Space.X6));
        lineLayout.SetMargins(0, gap, 0, 0);
        page.AddView(line, lineLayout);

        var times = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        where = PaperUi.Secondary(this, Quantities.Clip(TimeSpan.Zero));
        total = PaperUi.Secondary(this, Quantities.Clip(item.Length));
        total.Gravity = GravityFlags.End;
        times.AddView(where, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        times.AddView(total, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        page.AddView(times);

        var note = PaperUi.Secondary(this, "Tap the picture to play or pause. Send puts it in your camera roll.");
        note.SetPadding(0, gap, 0, gap);
        page.AddView(note);

        var (framed, _) = BinderFrame.WrapWithOverlay(
            this, "This one", PlateShellAreas.All[PlateShellAreas.Darkroom].Hue, page,
            PlateShellAreas.All, PlateShellAreas.Darkroom, SwitchArea);
        BinderFrame.SetBar(framed, PaperUi.BottomBar(this,
            PaperUi.PrimaryButton(this, "Send", () => Answer(EditorActivity.SentResult)),
            PaperUi.SecondaryButton(this, "Delete", () => Answer(EditorActivity.DeletedResult))));
        return framed;
    }

    private static string Describe(DarkroomItem item, bool playing) =>
        $"{DarkroomWords.Cell(item, chosen: false, DateTime.Now)}, {(playing ? "playing. Tap to pause." : "paused. Tap to play.")}";

    private void Tick()
    {
        if (player is null || !player.IsPlaying)
        {
            return;
        }
        Said(player.CurrentPosition, player.Duration);
        ticks.PostDelayed(Tick, 250);
    }

    private void Said(int positionMs, int durationMs)
    {
        if (durationMs <= 0 || line is null || where is null || total is null)
        {
            return;
        }
        line.Show((float)positionMs / durationMs);
        var second = positionMs / 1000;
        if (second == lastSaidSecond)
        {
            return;
        }
        lastSaidSecond = second;
        where.Text = Quantities.Clip(TimeSpan.FromSeconds(second));
        total.Text = Quantities.Clip(TimeSpan.FromMilliseconds(durationMs));
        line.ContentDescription = $"{where.Text} of {total.Text}";
    }

    private void Stopped()
    {
        ticks.RemoveCallbacks(Tick);
        if (mark is not null)
        {
            mark.Visibility = ViewStates.Visible;
        }
    }

    protected override void OnPause()
    {
        base.OnPause();
        player?.Pause();
        Stopped();
    }

    private void Answer(int result)
    {
        player?.StopPlayback();
        var data = new Intent();
        data.PutExtra(EditorActivity.ItemExtra, itemId);
        SetResult((Result)result, data);
        Finish();
    }

    // Nothing is written here, so leaving by another tab is backing out (as the picture editor does).
    private void SwitchArea(int index)
    {
        SetResult(Result.Canceled);
        PlateActivity.PendingArea = index;
        Finish();
    }

    public override void OnBackPressed()
    {
        SetResult(Result.Canceled);
        base.OnBackPressed();
    }

    /// <summary>The pencilled play mark in a paper roundel, shown while the video is still. Decorative.</summary>
    private sealed class PlayMarkView : View
    {
        private readonly Paint ground = new() { AntiAlias = true };
        private readonly Paint pencil = new() { AntiAlias = true };
        private readonly Android.Graphics.Path triangle = new();

        public PlayMarkView(Context context) : base(context)
        {
            var density = context.Resources!.DisplayMetrics!.Density;
            ground.Color = PaperTheme.Paper;
            MaterialPainters.Pencil(pencil, PaperTheme.Ink, density);
            ImportantForAccessibility = ImportantForAccessibility.No;
        }

        protected override void OnDraw(Canvas canvas)
        {
            base.OnDraw(canvas);
            var half = Math.Min(Width, Height) / 2f;
            var stroke = pencil.StrokeWidth;
            canvas.DrawCircle(Width / 2f, Height / 2f, half - stroke, ground);
            canvas.DrawCircle(Width / 2f, Height / 2f, half - stroke, pencil);
            triangle.Reset();
            triangle.MoveTo(Width * 0.40f, Height * 0.30f);
            triangle.LineTo(Width * 0.71f, Height * 0.50f);
            triangle.LineTo(Width * 0.40f, Height * 0.70f);
            triangle.Close();
            canvas.DrawPath(triangle, pencil);
        }
    }

    /// <summary>
    /// The pencil line under the video: a soft line for its whole length, the Darkroom's hue as far as it has played, and
    /// a knob where it is. A tap on the line jumps there; it says where it is aloud.
    /// </summary>
    private sealed class ClipLine : View, IDrawnControls
    {
        // The whole line is the control: a tap anywhere on it jumps there.
        public bool HasControlAt(float x, float y) => true;

        private readonly Paint track = new() { AntiAlias = true };
        private readonly Paint played = new() { AntiAlias = true };
        private readonly Paint knob = new() { AntiAlias = true };
        private readonly Action<float> seek;
        private float fraction;

        public ClipLine(Context context, Action<float> seek) : base(context)
        {
            this.seek = seek;
            var density = context.Resources!.DisplayMetrics!.Density;
            MaterialPainters.Pencil(track, PaperTheme.InkSoft, density);
            MaterialPainters.Marker(played, PaperTheme.ProgressMark, density);
            knob.Color = PaperTheme.Paper;
            Clickable = true;
            Focusable = true;
        }

        public void Show(float value)
        {
            fraction = Math.Clamp(value, 0f, 1f);
            Invalidate();
        }

        public override bool OnTouchEvent(MotionEvent? e)
        {
            if (e is not null && Width > 0 && e.Action is MotionEventActions.Down or MotionEventActions.Move)
            {
                Parent?.RequestDisallowInterceptTouchEvent(true);
                seek(Math.Clamp(e.GetX() / Width, 0f, 1f));
                return true;
            }
            return base.OnTouchEvent(e);
        }

        protected override void OnDraw(Canvas canvas)
        {
            base.OnDraw(canvas);
            var radius = Height / 4f;
            var y = Height / 2f;
            var left = radius;
            var right = Width - radius;
            var at = left + ((right - left) * fraction);
            canvas.DrawLine(left, y, right, y, track);
            canvas.DrawLine(left, y, at, y, played);
            canvas.DrawCircle(at, y, radius, knob);
            canvas.DrawCircle(at, y, radius, played);
        }
    }
}
