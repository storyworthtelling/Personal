using Android.App;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.App;
using Codex.Domain.Design;
using Codex.Domain.Diagnostics;
using Codex.Domain.Plate;
using Codex.Ui;

namespace Plate;

/// <summary>
/// One burst, open (the Plate card's approved boards 7 and 8). Plate reads every frame on the phone and rings the one
/// where everyone the Rolodex knows is at their best, faces ringed in grease pencil, or, when no one frame has everyone,
/// the best frame for each person, and says why; the frames it passed over are crossed out on a contact strip. A tap on
/// any frame rings it or takes its ring off. Keep this one (or these) keeps what is ringed, Keep all keeps every frame;
/// what isn't kept goes undo-first from the Darkroom's dog-ear. Whole frames only: no face is ever pasted from one frame
/// into another. Backing out keeps the burst as it was.
/// </summary>
[Activity(Label = "Plate", Theme = "@style/Theme.FocusPhone.Paper.AppCompat")]
public class BurstActivity : AppCompatActivity
{
    /// <summary>The frames to keep, by index.</summary>
    public const string KeepExtra = "keep";

    /// <summary>The frames Plate rang, by index, sent back however the screen is left.</summary>
    public const string PickedExtra = "picked";

    /// <summary>Whose best Plate found, as the Rolodex names them.</summary>
    public const string NamesExtra = "names";

    /// <summary>The owner kept some or all of the burst.</summary>
    public const int KeptResult = 41;

    private const int StripDp = 64;

    private DarkroomStore files = null!;
    private DarkroomItem burst = null!;
    private View framed = null!;
    private TextView line = null!;
    private TextView why = null!;
    private TextView detail = null!;
    private LinearLayout stage = null!;
    private readonly List<FrameLayout> strip = [];
    private readonly SortedSet<int> ringed = [];
    private BurstChoice? choice;
    private IReadOnlyList<BurstFrame> read = [];

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        TapWatch.Attach(this);
        PaperTransitions.Apply(this);

        files = new DarkroomStore(this);
        var id = Intent?.GetStringExtra(EditorActivity.ItemExtra) ?? string.Empty;
        var found = files.Load().Items.FirstOrDefault(entry => entry.Id == id && entry.Kind == DarkroomKind.Burst);
        if (found is null || found.Frames.Count == 0)
        {
            // Gone from under us: a screen with no frames in it is a dead end.
            Finish();
            return;
        }

        burst = found;
        SetContentView(BuildLayout());
        ShowStage();
        _ = ReadFrames();
    }

    private View BuildLayout()
    {
        var gap = PaperTheme.Dp(this, DesignTokens.Space.X2);
        var page = new LinearLayout(this) { Orientation = Orientation.Vertical };
        line = PaperUi.Secondary(this, BurstWords.Looking(burst.Frames.Count));
        page.AddView(line);

        stage = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        page.AddView(stage, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1, TopMargin = gap });

        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var side = PaperTheme.Dp(this, StripDp);
        for (var index = 0; index < burst.Frames.Count; index++)
        {
            var cell = StripFrame(index);
            strip.Add(cell);
            row.AddView(cell, new LinearLayout.LayoutParams(side, side) { RightMargin = PaperTheme.Dp(this, DesignTokens.Space.X1) });
        }
        var scroll = new HorizontalScrollView(this) { HorizontalScrollBarEnabled = false };
        scroll.AddView(row);
        page.AddView(scroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = gap });

        why = PaperUi.Body(this, string.Empty);
        detail = PaperUi.Secondary(this, string.Empty);
        page.AddView(why, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = gap });
        page.AddView(detail, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = gap });

        var (spread, _) = BinderFrame.WrapWithOverlay(
            this, BurstWords.Title(burst.Frames.Count), PlateShellAreas.All[PlateShellAreas.Darkroom].Hue, page,
            PlateShellAreas.All, PlateShellAreas.Darkroom, SwitchArea);
        framed = spread;
        Rebar();
        return framed;
    }

    // A frame on the contact strip: its picture, and over it the grease-pencil box while it is ringed or the cross while
    // Plate passed it over. A tap rings it or takes its ring off.
    private FrameLayout StripFrame(int index)
    {
        var cell = new FrameLayout(this)
        {
            Background = PaperUi.Outline(this, PaperTheme.PaperBright, PaperTheme.Hairline, 0),
            Clickable = true,
        };
        var image = new ImageView(this) { ImportantForAccessibility = ImportantForAccessibility.No };
        image.SetScaleType(ImageView.ScaleType.CenterCrop);
        cell.AddView(image, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        cell.AddView(new StripMarkView(this, (uint)index + 7), new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        cell.ContentDescription = BurstWords.Frame(index, burst.Frames.Count, false, false);
        cell.Click += (_, _) =>
        {
            if (!ringed.Remove(index))
            {
                ringed.Add(index);
            }
            Marks();
            ShowStage();
            Rebar();
        };

        var file = files.FileNamed(burst.Frames[index]);
        var side = PaperTheme.Dp(this, StripDp);
        Task.Run(() =>
        {
            var thumb = Decode(file.AbsolutePath!, side);
            if (thumb is not null)
            {
                RunOnUiThread(() => image.SetImageBitmap(thumb));
            }
        });
        return cell;
    }

    private void Marks()
    {
        for (var index = 0; index < strip.Count; index++)
        {
            var on = ringed.Contains(index);
            var crossed = !on && choice is not null && choice.CrossedOut.Contains(index);
            var mark = (StripMarkView)strip[index].GetChildAt(1)!;
            mark.Show(on, crossed);
            strip[index].ContentDescription = BurstWords.Frame(index, burst.Frames.Count, on, crossed);
        }
    }

    // The big picture: what is ringed, two side by side at most, each with its faces ringed; the first frame until
    // Plate has read them.
    private void ShowStage()
    {
        stage.RemoveAllViews();
        var shown = ringed.Count > 0 ? ringed.Take(2).ToList() : [0];
        var gap = PaperTheme.Dp(this, DesignTokens.Space.X1);
        foreach (var index in shown)
        {
            var view = new BurstFrameView(this, (uint)index + 3)
            {
                ContentDescription = BurstWords.Frame(index, burst.Frames.Count, ringed.Contains(index), false),
            };
            view.Background = PaperUi.Outline(this, PaperTheme.PaperShade, PaperTheme.Ink, 0);
            stage.AddView(view, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.MatchParent) { Weight = 1, RightMargin = gap });
            var faces = RingedFaces(index);
            var file = files.FileNamed(burst.Frames[index]);
            var longest = Resources!.DisplayMetrics!.WidthPixels;
            Task.Run(() =>
            {
                var picture = Decode(file.AbsolutePath!, longest);
                RunOnUiThread(() => view.Show(picture, faces));
            });
        }
    }

    // The faces to ring on a frame: of the people whose best it is, else every known face in it, else every face.
    private IReadOnlyList<FaceBox> RingedFaces(int index)
    {
        if (choice is null || read.FirstOrDefault(frame => frame.Index == index) is not { } frame)
        {
            return [];
        }

        var whose = choice.Best.Where(best => best.Frame == index).Select(best => best.Name).ToHashSet();
        var faces = frame.Faces.Where(face => whose.Contains(face.Name)).ToList();
        if (faces.Count == 0)
        {
            faces = [.. frame.Faces.Where(face => face.IsKnown)];
        }
        return [.. (faces.Count > 0 ? faces : frame.Faces).Select(face => face.Box)];
    }

    private void Rebar()
    {
        var all = PaperUi.QuietButton(this, BurstWords.KeepAll(burst.Frames.Count), () => Keep([.. Enumerable.Range(0, burst.Frames.Count)]));
        BinderFrame.SetBar(framed, ringed.Count == 0
            ? PaperUi.BottomBar(this, all)
            : PaperUi.BottomBar(this, all, PaperUi.PrimaryButton(this, BurstWords.Keep(ringed.Count), () => Keep([.. ringed]))));
    }

    // Every frame read on the phone, one after another off the UI thread: its faces, whose they are, how open the eyes
    // are, the smile, the turn and the sharpness, then BurstPick's suggestion.
    private async Task ReadFrames()
    {
        var embedder = new TfLiteFaceEmbedder(this);
        var recogniser = new FaceRecogniser(embedder.IsReady ? embedder : new NoFaceEmbedder());
        var book = new FaceBookStore(this).Load();
        var longest = Math.Min(1280, Resources!.DisplayMetrics!.WidthPixels * 2);
        var frames = new List<BurstFrame>();
        try
        {
            for (var index = 0; index < burst.Frames.Count; index++)
            {
                var path = files.FileNamed(burst.Frames[index]).AbsolutePath!;
                var picture = await Task.Run(() => Decode(path, longest));
                if (picture is null)
                {
                    frames.Add(new BurstFrame(index, [], 0));
                    continue;
                }

                var found = await recogniser.FindAsync(picture, classify: true);
                var faces = new List<BurstFace>();
                foreach (var face in found)
                {
                    var match = face.CanBeMatched ? book.Nearest(face.Descriptor) : FaceMatch.Unknown;
                    faces.Add(new BurstFace(match.ContactId, match.Name, face.EyesOpen, face.Smiling, face.TurnedDegrees, face.Sharpness, face.Box));
                    face.Crop.Recycle();
                }
                var sharpness = await Task.Run(() => FaceRecogniser.SharpnessOf(picture, Sharpness.Side * 2));
                picture.Recycle();
                frames.Add(new BurstFrame(index, faces, sharpness));
            }
        }
        catch (Exception e)
        {
            // Nothing ringed rather than a crash: the owner can still ring frames and keep them.
            HeadLog.Quiet("Plate", "A burst wasn’t read", e);
            RunOnUiThread(() => line.Text = Storyworthtelling.Time.TimeFormats.Clock12(burst.CapturedAt));
            return;
        }

        var picked = BurstPick.Choose(frames);
        var known = frames.SelectMany(frame => frame.Faces).Where(face => face.IsKnown).Select(face => face.ContactId).Distinct().Count();
        HeadLog.Info("Plate", PlateLogLines.BurstPicked(frames.Count, known, picked));
        RunOnUiThread(() =>
        {
            read = frames;
            choice = picked;
            ringed.Clear();
            ringed.UnionWith(picked.Picked);
            line.Text = BurstWords.Line(burst.CapturedAt, picked);
            why.Text = BurstWords.Why(picked, burst.Frames.Count);
            detail.Text = BurstWords.Detail(picked, burst.Frames.Count);
            Marks();
            ShowStage();
            Rebar();
        });
    }

    private void Keep(int[] frames)
    {
        var data = Answer();
        data.PutExtra(KeepExtra, frames);
        SetResult((Result)KeptResult, data);
        Finish();
    }

    // What Plate picked goes back however the screen is left, so the tray can say whose best it found.
    private Intent Answer()
    {
        var data = new Intent();
        data.PutExtra(EditorActivity.ItemExtra, burst.Id);
        if (choice is not null)
        {
            data.PutExtra(PickedExtra, choice.Picked.ToArray());
            data.PutExtra(NamesExtra, choice.Best.Select(best => best.Name).Distinct().ToArray());
        }
        return data;
    }

    // Nothing is kept by leaving: the burst stays as it was.
    private void SwitchArea(int index)
    {
        SetResult(Result.Canceled, Answer());
        PlateActivity.PendingArea = index;
        Finish();
    }

    public override void OnBackPressed()
    {
        SetResult(Result.Canceled, Answer());
        base.OnBackPressed();
    }

    private static Bitmap? Decode(string path, int longest)
    {
        var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        BitmapFactory.DecodeFile(path, bounds);
        if (bounds.OutWidth <= 0)
        {
            return null;
        }
        var sample = 1;
        while (Math.Max(bounds.OutWidth, bounds.OutHeight) / (sample * 2) >= longest)
        {
            sample *= 2;
        }
        return BitmapFactory.DecodeFile(path, new BitmapFactory.Options { InSampleSize = sample });
    }

    /// <summary>A frame drawn whole on the page, with each ringed face ringed in grease pencil. Not touchable itself.</summary>
    private sealed class BurstFrameView(Context context, uint seed) : View(context)
    {
        private readonly Paint crayon = new() { AntiAlias = true };
        private readonly Paint picturePaint = new() { FilterBitmap = true };
        private Bitmap? picture;
        private IReadOnlyList<FaceBox> faces = [];

        public void Show(Bitmap? shown, IReadOnlyList<FaceBox> rings)
        {
            picture = shown;
            faces = rings;
            Invalidate();
        }

        protected override void OnDraw(Canvas canvas)
        {
            base.OnDraw(canvas);
            if (picture is null || Width == 0 || Height == 0)
            {
                return;
            }

            // Fitted whole inside the window, never cropped, so a ring lands on the face it means.
            var scale = Math.Min(Width / (float)picture.Width, Height / (float)picture.Height);
            var (w, h) = (picture.Width * scale, picture.Height * scale);
            var (x, y) = ((Width - w) / 2f, (Height - h) / 2f);
            canvas.DrawBitmap(picture, null, new RectF(x, y, x + w, y + h), picturePaint);

            var density = Resources!.DisplayMetrics!.Density;
            canvas.Save();
            canvas.Translate(x, y);
            var strokes = faces.SelectMany((face, k) => BurstDrawing.Ring(face, w / density, h / density, seed + (uint)k)).ToList();
            CrayonInk.Strokes(canvas, strokes, PaperTheme.ProblemMark, density, crayon);
            canvas.Restore();
        }
    }

    /// <summary>The grease-pencil box or the cross over a frame on the strip. Decorative: the frame says what it is.</summary>
    private sealed class StripMarkView : View
    {
        private readonly Paint crayon = new() { AntiAlias = true };
        private readonly uint seed;
        private bool ringed;
        private bool crossed;

        public StripMarkView(Context context, uint seed) : base(context)
        {
            this.seed = seed;
            ImportantForAccessibility = ImportantForAccessibility.No;
        }

        public void Show(bool isRinged, bool isCrossed)
        {
            ringed = isRinged;
            crossed = isCrossed;
            Invalidate();
        }

        protected override void OnDraw(Canvas canvas)
        {
            base.OnDraw(canvas);
            var density = Resources!.DisplayMetrics!.Density;
            var side = Math.Min(Width, Height) / density;
            if (ringed)
            {
                CrayonInk.Strokes(canvas, BurstDrawing.Picked(side, seed), PaperTheme.ProblemMark, density, crayon);
            }
            else if (crossed)
            {
                CrayonInk.Strokes(canvas, BurstDrawing.Cross(side, seed), PaperTheme.PaperBright, density, crayon);
            }
        }
    }
}
