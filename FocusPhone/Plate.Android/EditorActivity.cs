using Codex.Domain.Diagnostics;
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

namespace Plate;

/// <summary>
/// One picture, open.
///
/// <para>Crop, Light and Color (the Plate card's approved boards 1 to 4, which drew it "Colour"; American spelling
/// is the house style) are a segmented
/// control under the window with the page for whichever is showing beneath it: the crop's
/// shapes and the straighten ruler, exposure and contrast on pencil tracks, warmth and the
/// filters. That keeps §7's one primary action per screen: the primary is Send. Holding the
/// picture shows it as taken.</para>
///
/// <para>Nothing is written until the owner sends. Backing out leaves the picture exactly as
/// it was captured, because an editor that saves as it goes has quietly decided for them.</para>
/// </summary>
[Activity(Label = "Plate", Theme = "@style/Theme.FocusPhone.Paper.AppCompat")]
public class EditorActivity : AppCompatActivity
{
    public const string ItemExtra = "item";
    public const string CaptionExtra = "caption";

    /// <summary>The owner sent it; the Darkroom should file it and let it go.</summary>
    public const int SentResult = 21;

    /// <summary>The owner threw it away; the Darkroom should offer the undo.</summary>
    public const int DeletedResult = 22;

    private enum Tool
    {
        Crop,
        Light,
        Color,
    }

    private DarkroomStore files = null!;
    private string itemId = string.Empty;
    private Bitmap? original;
    private PhotoEdit edit = PhotoEdit.None;
    private Tool tool = Tool.Crop;

    // The shape last chosen, drawn highlighted; a drag on the frame makes it Free again.
    private CropShape shape = CropShape.Free;

    private ImageView? window;
    private Bitmap? shown;
    private bool holding;
    private CropOverlayView? cropOverlay;
    private LinearLayout? toolRow;
    private TextView? status;
    private TextView? straightenWords;
    private StraightenRulerView? ruler;
    private readonly Dictionary<string, TextView> trackWords = [];
    private FrameLayout? overlay;
    private FaceRecogniser recogniser = null!;
    private FaceBookStore faces = null!;
    private Rolodex rolodex = null!;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        TapWatch.Attach(this);
        PaperTransitions.Apply(this);

        files = new DarkroomStore(this);
        itemId = Intent?.GetStringExtra(ItemExtra) ?? string.Empty;
        // The window shows a copy sampled to the screen (efficiency audit §11): a full capture is about 50 MB as a
        // bitmap and used to be decoded here on the UI thread. The edit is fractions of the picture, so it applies to
        // the full-size file unchanged when it is sent.
        original = DecodeForScreen(new Java.IO.File(files.Directory(), itemId).AbsolutePath!);
        if (original is null)
        {
            // The file is gone — deleted from under us, or never written. Going back is the
            // only honest answer; an editor with no picture in it is a dead end.
            Finish();
            return;
        }

        // Recognition is local and optional: ML Kit finds the faces, and naming one needs an
        // embedding model this phone may not have. Without it the faces are still found and
        // the owner can still write the name themselves.
        // The real embedder when a model has been shipped in assets, and an honest nothing
        // when it has not: faces are still found, the fold simply does not appear, and the
        // caption can still be written by hand.
        var embedder = new TfLiteFaceEmbedder(this);
        recogniser = new FaceRecogniser(embedder.IsReady ? embedder : new NoFaceEmbedder());
        faces = new FaceBookStore(this);
        rolodex = new Rolodex(this);

        SetContentView(BuildLayout());
        Repaint();
        _ = LookForFaces();
    }

    private View BuildLayout()
    {
        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var gap = PaperTheme.Dp(this, DesignTokens.Space.X3);

        var page = new LinearLayout(this) { Orientation = Orientation.Vertical };

        status = PaperUi.Secondary(this, EditWords.Status(edit));
        page.AddView(status);

        window = new ImageView(this);
        window.SetScaleType(ImageView.ScaleType.FitCenter);
        window.SetBackgroundColor(PaperTheme.PaperShade);
        // Holding the picture shows it as taken (approved board 3).
        window.ContentDescription = "The picture. Touch and hold to see it as taken.";
        window.Touch += (_, e) =>
        {
            switch (e.Event?.Action)
            {
                case MotionEventActions.Down:
                    holding = true;
                    window.SetImageBitmap(original);
                    e.Handled = true;
                    break;
                case MotionEventActions.Up:
                case MotionEventActions.Cancel:
                    holding = false;
                    Repaint();
                    e.Handled = true;
                    break;
                default:
                    e.Handled = true;
                    break;
            }
        };

        // The overlay sits ON the window, at the same bounds, rather than beside it — it has
        // to agree pixel-for-pixel with where FitCenter drew the picture, and a sibling view
        // measured independently could not promise that.
        var windowFrame = new FrameLayout(this);
        windowFrame.AddView(window, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        cropOverlay = new CropOverlayView(this, original.Width, original.Height, released =>
        {
            edit = released;
            shape = CropShape.Free;
            Repaint();
            BuildToolRow();
        });
        windowFrame.AddView(cropOverlay, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        page.AddView(windowFrame, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });

        var tools = PaperUi.Segmented(this, ["Crop", "Light", "Color"], index =>
        {
            tool = (Tool)index;
            BuildToolRow();
            Repaint();
        }, 0, PaperTheme.ProgressMark);
        var toolsLayout = new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        toolsLayout.SetMargins(0, gap, 0, 0);
        page.AddView(tools, toolsLayout);

        toolRow = new LinearLayout(this) { Orientation = Orientation.Vertical };
        page.AddView(toolRow);
        BuildToolRow();

        var caption = Intent?.GetStringExtra(CaptionExtra);
        if (!string.IsNullOrWhiteSpace(caption))
        {
            page.AddView(PaperUi.Voice(this, caption));
        }

        // The frame a dog-ear folds into, over the page rather than beside it — WrapWithOverlay
        // hands it back rather than building it separately, since it's also the host
        // BinderFrame pads down by the status-bar/display-cutout inset under enforced
        // edge-to-edge (API 35+), so a fold here isn't drawn partly behind the battery/clock icons.
        var (framed, host) = BinderFrame.WrapWithOverlay(
            this, "Edit photo", PlateShellAreas.All[PlateShellAreas.Darkroom].Hue, page,
            PlateShellAreas.All, PlateShellAreas.Darkroom, SwitchArea);
        overlay = host;
        root.AddView(framed, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });
        BinderFrame.SetBar(framed, PaperUi.BottomBar(this,
            PaperUi.PrimaryButton(this, "Send", Send),
            PaperUi.SecondaryButton(this, "Delete", Delete)));
        return root;
    }

    // Nothing is written until Send, so leaving via a different tab is exactly the "back
    // out" case OnBackPressed already handles: cancel first, then name the tab PlateActivity
    // should land on once this screen finishes (see PlateActivity.PendingArea). EditorActivity
    // is reached only via StartActivityForResult from PlateActivity itself, so — unlike the
    // Score/Post secondary screens — there's no need to also relaunch it; finishing always
    // returns to that same waiting instance.
    private void SwitchArea(int index)
    {
        SetResult(Result.Canceled);
        PlateActivity.PendingArea = index;
        Finish();
    }

    /// <summary>
    /// Offers a name for a face, once, as a question. It never files anything by itself: a
    /// wrong suggestion costs a tap, and a suggestion accepted silently costs a picture
    /// filed under the wrong person.
    /// </summary>
    private async Task LookForFaces()
    {
        if (original is null)
        {
            return;
        }

        var recognising = TapWatch.Action(PlateKeyActions.Recognise, TimeSpan.FromSeconds(30));
        IReadOnlyList<FoundFace> found;
        try
        {
            found = await recogniser.FindAsync(original);
        }
        catch (Exception e)
        {
            recognising.Failed($"{e.GetType().Name}: {e.Message}");
            throw;
        }
        var face = found.FirstOrDefault(entry => entry.CanBeMatched);
        if (face is null)
        {
            foreach (var entry in found)
            {
                entry.Crop.Recycle();
            }
            HeadLog.Info("Plate", PlateLogLines.Recognised(0, FaceMatch.Unknown));
            recognising.Succeeded();
            return;
        }

        var book = faces.Load();
        var match = book.Nearest(face.Descriptor);
        HeadLog.Info("Plate", PlateLogLines.Recognised(found.Count(entry => entry.CanBeMatched), match));
        recognising.Succeeded();
        if (!match.IsSomeone || overlay is null)
        {
            return;
        }

        // §13: something waiting, not something to interrupt with. The fold carries it.
        DogEar.SetNotice(this, overlay, "face", new DogEar.Notice(
            $"Is this {match.Name}?",
            // The closeness is on screen because the threshold behind it is assumed rather
            // than measured, and the owner is the only one who can calibrate it — which
            // they cannot do against a number nobody shows them.
            $"Saying yes teaches it. Saying nothing changes nothing. (closeness "
                + $"{match.Closeness:0.00} of {FaceBook.SameFace:0.00})",
            PaperTheme.ProgressMark,
            "Answer",
            () => AnswerFace(book, match, face.Descriptor)));
    }

    // Yes teaches the suggested person; someone else takes the face off them and puts it on whoever the
    // owner chooses (FaceBook.Correct, orphan audit §26). Both are permanent, and both clear the fold.
    private void AnswerFace(FaceBook book, FaceMatch match, IReadOnlyList<float> descriptor)
    {
        if (overlay is null)
        {
            return;
        }

        ActionCard.Show(this, overlay, $"Is this {match.Name}?", null,
            new CardAction($"Yes, that is {match.Name}", () =>
            {
                faces.Save(book.Learn(match.ContactId, match.Name, descriptor));
                DogEar.SetNotice(this, overlay, "face", null);
            }, Lead: true, Personal: true),
            new CardAction("No, it is someone else", () => ChooseSomeoneElse(book, match, descriptor)));
    }

    private void ChooseSomeoneElse(FaceBook book, FaceMatch match, IReadOnlyList<float> descriptor)
    {
        if (overlay is null)
        {
            return;
        }

        var people = rolodex.People().Select(person => new PickablePerson(person.Id, person.Name)).ToList();
        FaceNameChooser.Show(this, overlay, people, match.ContactId, chosen =>
        {
            faces.Save(book.Correct(chosen.ContactId, chosen.Name, descriptor));
            HeadLog.Info("Plate", "A suggested face was corrected to someone else.");
            DogEar.SetNotice(this, overlay, "face", null);
        });
    }

    private void BuildToolRow()
    {
        if (toolRow is null || original is null)
        {
            return;
        }

        if (cropOverlay is not null)
        {
            cropOverlay.Visibility = tool == Tool.Crop ? ViewStates.Visible : ViewStates.Gone;
            cropOverlay.Sync(edit);
        }

        toolRow.RemoveAllViews();
        trackWords.Clear();
        straightenWords = null;
        ruler = null;
        switch (tool)
        {
            case Tool.Crop:
                var shapes = new LinearLayout(this) { Orientation = Orientation.Horizontal };
                foreach (var each in Enum.GetValues<CropShape>().OrderBy(ShapeOrder))
                {
                    var chosen = each;
                    shapes.AddView(Chosen(PaperUi.QuietButton(this, Label(chosen), () =>
                    {
                        shape = chosen;
                        // Free keeps whatever has been framed so far; a shape is its centred box.
                        if (chosen != CropShape.Free)
                        {
                            edit = edit.CropTo(PhotoEdit.Shaped(chosen, original.Width, original.Height));
                        }
                        Changed();
                    }), shape == chosen));
                }
                shapes.AddView(PaperUi.QuietButton(this, "Turn", () =>
                {
                    edit = edit.Turn();
                    Changed();
                }));
                shapes.AddView(PaperUi.QuietButton(this, "As taken", () =>
                {
                    shape = CropShape.Free;
                    edit = edit.AsTaken();
                    Changed();
                }));
                var scroll = new HorizontalScrollView(this) { HorizontalScrollBarEnabled = false };
                scroll.AddView(shapes);
                toolRow.AddView(scroll);

                straightenWords = Words(EditWords.Straighten(edit.Straighten));
                toolRow.AddView(Named("Straighten", straightenWords, () =>
                {
                    edit = edit.StraightenTo(0);
                    Changed();
                }));
                ruler = new StraightenRulerView(this, (degrees, final) =>
                {
                    edit = edit.StraightenTo(degrees);
                    Repaint();
                });
                ruler.Show(edit.Straighten);
                toolRow.AddView(ruler);
                break;

            case Tool.Light:
                AddTrack("Exposure", PhotoEdit.LightSteps, edit.Exposure, EditWords.Exposure,
                    steps => edit = edit.ExposeTo(steps));
                AddTrack("Contrast", PhotoEdit.LightSteps, edit.Contrast, EditWords.Contrast,
                    steps => edit = edit.ContrastTo(steps));
                toolRow.AddView(PaperUi.Secondary(this, "Hold the picture to see it as taken."));
                break;

            default:
                AddTrack("Warmth", PhotoEdit.TintSteps, edit.Tint, EditWords.Warmth,
                    steps => edit = edit.TintTo(steps));
                var filters = new LinearLayout(this) { Orientation = Orientation.Horizontal };
                foreach (var filter in Enum.GetValues<PhotoFilter>())
                {
                    var chosen = filter;
                    filters.AddView(Chosen(PaperUi.QuietButton(this, PhotoEdit.NameOf(chosen), () =>
                    {
                        edit = edit.With(chosen);
                        Changed();
                    }), edit.Filter == chosen));
                }
                toolRow.AddView(filters);
                break;
        }
    }

    // A discrete change: the page is drawn again so the highlight and words follow, then the picture.
    private void Changed()
    {
        BuildToolRow();
        Repaint();
    }

    private void AddTrack(string name, int steps, int at, Func<int, string> words, Action<int> set)
    {
        var said = Words(words(at));
        trackWords[name] = said;
        EditTrack? track = null;
        toolRow!.AddView(Named(name, said, () =>
        {
            // A tap on a track's name puts it back (approved board 3).
            set(0);
            track?.Show(0);
            said.Text = words(0);
            Repaint();
        }));
        track = new EditTrack(this, name, steps, words, (value, _) =>
        {
            set(value);
            said.Text = words(value);
            Repaint();
        });
        track.Show(at);
        toolRow.AddView(track, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
    }

    // A tool's name, a tap putting it back, with its reading at the right in the soft ink.
    private View Named(string name, TextView words, Action putBack)
    {
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        var label = PaperUi.QuietButton(this, name, putBack);
        label.ContentDescription = $"{name}. Tap to put it back.";
        row.AddView(label, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        row.AddView(words);
        return row;
    }

    private TextView Words(string text) => PaperUi.Secondary(this, text);

    private View Chosen(Button button, bool on)
    {
        if (on)
        {
            button.Background = PaperUi.Highlight(this, PlateShellAreas.All[PlateShellAreas.Darkroom].Hue);
        }
        button.Selected = on;
        return button;
    }

    // Free first, then the shapes smallest to tallest, as the board lays them.
    private static int ShapeOrder(CropShape shape) => shape switch
    {
        CropShape.Free => 0,
        CropShape.Square => 1,
        CropShape.FourFive => 2,
        _ => 3,
    };

    private static string Label(CropShape shape) => shape switch
    {
        CropShape.Square => "1:1",
        CropShape.FourFive => "4:5",
        CropShape.Portrait => "9:16",
        _ => "Free",
    };

    // The window always shows the edit as it stands, which is the only way to judge one. While cropping it shows the
    // whole straightened picture, so the frame drawn over it is the crop itself.
    private void Repaint()
    {
        if (window is null || original is null)
        {
            return;
        }

        status!.Text = EditWords.Status(edit);
        straightenWords?.SetText(EditWords.Straighten(edit.Straighten), TextView.BufferType.Normal);
        cropOverlay?.Sync(edit);
        if (holding)
        {
            return;
        }

        var showing = tool == Tool.Crop ? edit.ForCropping() : edit;
        var next = PhotoRender.Apply(original, showing);
        window.SetImageBitmap(next ?? original);
        if (shown is not null && !ReferenceEquals(shown, next))
        {
            shown.Recycle();
        }
        shown = next;
    }

    private void Send()
    {
        // The full-size picture is decoded and written off the UI thread; the editor leaves once it has landed.
        var unchanged = edit.IsUnchanged;
        var chosen = edit;
        Task.Run(() =>
        {
            try
            {
                if (!unchanged)
                {
                    Flatten(chosen);
                }
            }
            catch (Exception e)
            {
                // The original is untouched, so nothing is lost — which is what makes it safe to
                // say so and stay put rather than leave with a half-written file.
                HeadLog.Warn("Plate", $"Could not write the edit: {e}");
                return;
            }

            RunOnUiThread(() =>
            {
                SetResult((Result)SentResult, WithId());
                Finish();
            });
        });
    }

    private Bitmap? DecodeForScreen(string path)
    {
        var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        BitmapFactory.DecodeFile(path, bounds);
        // The picture's shorter side is kept at least as long as the screen's shorter side, which is as much as the
        // window can ever show of it.
        var screen = Resources!.DisplayMetrics!;
        var options = new BitmapFactory.Options
        {
            InSampleSize = SampleSize.For(bounds.OutWidth, bounds.OutHeight, Math.Min(screen.WidthPixels, screen.HeightPixels)),
        };
        return BitmapFactory.DecodeFile(path, options);
    }

    // Only a picture the owner actually changed is written back. Re-encoding a JPEG they
    // did not touch loses quality for nothing, every single time.
    private void Flatten(PhotoEdit chosen)
    {
        var file = new Java.IO.File(files.Directory(), itemId);
        using var full = BitmapFactory.DecodeFile(file.AbsolutePath);
        if (full is null)
        {
            return;
        }

        using var edited = PhotoRender.Apply(full, chosen);
        if (edited is null)
        {
            return;
        }

        using var output = System.IO.File.Create(file.AbsolutePath!);
        edited.Compress(Bitmap.CompressFormat.Jpeg!, 92, output);
    }

    private void Delete()
    {
        SetResult((Result)DeletedResult, WithId());
        Finish();
    }

    private Intent WithId()
    {
        var result = new Intent();
        result.PutExtra(ItemExtra, itemId);
        return result;
    }

    public override void OnBackPressed()
    {
        // Nothing is written on the way out: an editor that saved as it went would have
        // decided for the owner.
        SetResult(Result.Canceled);
        base.OnBackPressed();
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        shown?.Recycle();
        shown = null;
        original?.Recycle();
        original = null;
    }
}
