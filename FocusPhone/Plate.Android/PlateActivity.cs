using Codex.Tablet;
using Codex.Domain.Diagnostics;
using Android.App;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.App;
using Codex.Domain.Design;
using Codex.Domain.Plate;
using Codex.Infrastructure.Plate;
using Codex.Ui;
using Codex.Ui.Voice;
using Codex.Ui.Http;

namespace Plate;

/// <summary>
/// Plate's app shell, and only the shell: the frame, the binder gutter, and which area is
/// showing. It holds no capture, page or setting state of its own — each
/// <see cref="PlateArea"/> owns what it shows.
///
/// <para>The one thing no area can own is the camera, because two of them want it and a
/// sensor cannot be bound twice. So the shell holds it (<see cref="PlateCamera"/>) and
/// hands it to whichever area is on screen.</para>
///
/// <para>There is deliberately no voiced greeting here. Plate's voice belongs to the
/// Darkroom's captions and its empty state, which is Release C; a greeting over a live
/// viewfinder would be the voice standing next to content, which §14 rules out.</para>
/// </summary>
[Activity(
    Label = "Plate",
    MainLauncher = true,
    Exported = true,
    Theme = "@style/Theme.FocusPhone.Paper.AppCompat")]
[IntentFilter([Intent.ActionMain], Categories = [Intent.CategoryLauncher])]
public partial class PlateActivity : AppCompatActivity
{
    // Set by a secondary screen's binder tab (via BinderFrame) just before it finishes, naming
    // the area this shell should land on once it resumes. A same-instance hand-off rather than
    // an Intent extra — see Score.ScoreActivity.PendingArea for why: EditorActivity is an
    // ordinary child on THIS Activity's own back stack (StartActivityForResult), so the
    // instance is never recreated and OnNewIntent never runs for it, only OnResume does.
    internal static int? PendingArea;

    /// <summary>The one holder of the camera. Areas ask it for a preview; nobody else binds.</summary>
    public PlateCamera Camera { get; private set; } = null!;

    // One Google sign-in for the whole head, and it exists for one reason: the encrypted
    // secrets vault, which is where the reMarkable's device token comes back from after a
    // reset. Plate has no account of its own and wants none.
    public VoiceGoogleAccount Account { get; } = new();

    /// <summary>The tablet. Scan's third door, and the only one that is not another app.</summary>
    public TabletPairing Remarkable { get; private set; } = null!;

    /// <summary>
    /// Where the Darkroom lives on disk. Areas ask it for files; the shell owns it. Named
    /// apart from the <c>Darkroom</c> type it stores, or the field below could not be
    /// declared: C# only lets a member share a type's name when it IS that type.
    /// </summary>
    public DarkroomStore DarkroomFiles { get; private set; } = null!;

    /// <summary>
    /// What is waiting. Held by the shell rather than the Darkroom area because the camera
    /// puts things in it and the Scan area does too, and it is written down on every change
    /// — Plate holds the only copy of everything in here.
    /// </summary>
    public Darkroom Room
    {
        get => room;
        set
        {
            room = value;
            DarkroomFiles.Save(room);
        }
    }

    private Darkroom room = Codex.Domain.Plate.Darkroom.Empty;

    private PlateArea[] areas = [];
    private int activeIndex;

    private FrameLayout content = null!;
    private FrameLayout bottomBarSlot = null!;
    private FrameLayout pageOverlay = null!;
    private BinderTabs binder = null!;
    private LinearLayout headerSlot = null!;

    private PlateArea Active => areas[activeIndex];

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        TapWatch.Attach(this);
        PaperTransitions.Apply(this);

        Camera = new PlateCamera(this);
        Remarkable = new TabletPairing(Account.GetAccessToken, () => VoiceGoogleAccount.IsSignedIn, "Plate");
        DarkroomFiles = new DarkroomStore(this);
        room = DarkroomFiles.LoadSwept();
        areas =
        [
            new CameraArea(this),
            new ScanArea(this),
            new DarkroomArea(this),
            new SettingsArea(this),
        ];
        foreach (var area in areas)
        {
            var which = area;
            area.Changed += () => { if (Active == which) RenderContent(); };
        }

        SetContentView(BuildLayout());

        var wanted = new[]
        {
            Android.Manifest.Permission.Camera,
            // Sound on a video. Refused, recording still works — silently.
            Android.Manifest.Permission.RecordAudio,
        };
        var toRequest = wanted
            .Where(permission => CheckSelfPermission(permission)
                != Android.Content.PM.Permission.Granted)
            .ToArray();
        if (toRequest.Length > 0)
        {
            RequestPermissions(toRequest, 0);
        }

        // After a reinstall or the cutover's factory reset, refill the reMarkable pairing
        // from the shared vault. Best-effort and off the UI thread; Settings pairs by hand
        // when it cannot happen.
        _ = Remarkable.RestoreFromVault();

        CrashReporter.ShowPendingCrash(this);
        RenderContent();
        Active.OnShown(true);
    }

    /// <summary>
    /// Something was captured. It goes into the room and nowhere else — the camera roll
    /// comes later, at send time, and only for what the owner chose.
    /// </summary>
    public void Kept(DarkroomItem item)
    {
        Room = Room.Add(item);
        emptyLine = null;
        _ = CaptionSoon();
    }

    private string? emptyLine;
    private Codex.Ui.Voice.VoiceGreeting? voice;

    /// <summary>
    /// The line for an empty room: drawn once each time the room empties, so it is not always the same one, and
    /// then said the owner's way (audit W10.2). The drawn line stays when there is no profile, key or sign-in.
    /// </summary>
    public string EmptyLine()
    {
        if (emptyLine is null)
        {
            emptyLine = DarkroomVoice.Empty(Random.Shared.Next());
            _ = VoiceEmptyLine(emptyLine);
        }
        return emptyLine;
    }

    private async Task VoiceEmptyLine(string drawn)
    {
        if (DarkroomVoice.Ask(drawn) is not { } ask || !VoiceGoogleAccount.IsSignedIn)
        {
            return;
        }

        try
        {
            voice ??= new Codex.Ui.Voice.VoiceGreeting(
                Account.GetAccessToken, "Plate", System.IO.Path.Combine(FilesDir!.AbsolutePath, "voice-seats.json"));
            var line = await voice.ComposeAsync(ask, CancellationToken.None);
            if (line.Length == 0)
            {
                return;
            }

            RunOnUiThread(() =>
            {
                if (emptyLine != drawn || Room.HasAnything)
                {
                    return;
                }
                emptyLine = line;
                RenderContent();
            });
        }
        catch (Exception e)
        {
            HeadLog.Quiet("Voice", "Empty Darkroom line not voiced", e);
        }
    }

    /// <summary>
    /// Sending is where the phase's live bug is finally fixed: the picture is inserted into
    /// MediaStore with RELATIVE_PATH = DCIM/Camera, which is the one folder Google Photos
    /// backs up without being asked. Until this moment it existed only inside Plate.
    /// </summary>
    public void Send(IReadOnlyList<DarkroomItem> items) =>
        KeyActs.Run(TapWatch.Action(PlateKeyActions.Send, KeyActs.Local), () => AskWhere(items));

    private void SendNow(IReadOnlyList<DarkroomItem> items)
    {
        var sent = 0;
        var putBack = 0;
        // A burst sent whole sends every frame as a picture of its own; a frame that won't go comes back as a picture.
        foreach (var item in items.SelectMany(each => each.Kind == DarkroomKind.Burst ? each.FramesAsPhotos() : [each]))
        {
            if (item.Kind == DarkroomKind.Scan)
            {
                RetryScan(item);
                continue;
            }

            try
            {
                // A video goes to the same roll under its own kind, into the phone's video collection.
                var isVideo = item.Kind == DarkroomKind.Video;
                var entry = isVideo
                    ? CaptureFiling.Video(item.CapturedAt, sent, item.Id)
                    : CaptureFiling.Photo(item.CapturedAt, sent);
                var values = new ContentValues();
                values.Put(Android.Provider.MediaStore.IMediaColumns.DisplayName, entry.DisplayName);
                values.Put(Android.Provider.MediaStore.IMediaColumns.MimeType, entry.MimeType);
                values.Put(Android.Provider.MediaStore.IMediaColumns.RelativePath, entry.RelativePath);
                var target = ContentResolver!.Insert(
                    isVideo
                        ? Android.Provider.MediaStore.Video.Media.ExternalContentUri!
                        : Android.Provider.MediaStore.Images.Media.ExternalContentUri!,
                    values);
                if (target is null)
                {
                    // Put it back rather than lose it: the room is the only copy.
                    Room = Room.Restore([item]);
                    putBack++;
                    continue;
                }

                using (var input = System.IO.File.OpenRead(DarkroomFiles.FileFor(item).AbsolutePath!))
                using (var output = ContentResolver.OpenOutputStream(target)!)
                {
                    input.CopyTo(output);
                }

                DarkroomFiles.Forget(item);
                sent++;
            }
            catch (Exception e)
            {
                // Anything that goes wrong puts the picture back in the room. Losing it
                // would be the exact failure the reversed spine was warned about.
                HeadLog.Warn("Plate", $"Could not send {item.Id}", e);
                Room = Room.Restore([item]);
                putBack++;
            }
        }
        HeadLog.Info("Plate", PlateLogLines.Sent(sent, putBack));
    }

    /// <summary>Throws the bytes away. Only ever called once an undo can no longer reach them.</summary>
    public void Forget(IReadOnlyList<DarkroomItem> items)
    {
        foreach (var item in items)
        {
            DarkroomFiles.Forget(item);
        }
    }

    /// <summary>
    /// A delete is undo-first, so the bytes outlive the row by the length of the fold. Six
    /// seconds is the fold's own window; taking the picture away sooner would make the undo
    /// a lie.
    /// </summary>
    public void ForgetWhenTheFoldCloses(IReadOnlyList<DarkroomItem> items) => Task.Run(async () =>
    {
        await Task.Delay(TimeSpan.FromSeconds(7));
        var listed = Room.Items.SelectMany(kept => kept.Files.Append(kept.Id)).ToHashSet(StringComparer.Ordinal);
        var stillGone = items.Where(item => !listed.Contains(item.Id)).ToList();
        Forget(stillGone);
    });

    /// <summary>The same for a burst's frames the owner didn't keep: deleted once the fold has closed, unless put back.</summary>
    public void ForgetFramesWhenTheFoldCloses(IReadOnlyList<string> frames) => Task.Run(async () =>
    {
        await Task.Delay(TimeSpan.FromSeconds(7));
        var listed = Room.Items.SelectMany(kept => kept.Files).ToHashSet(StringComparer.Ordinal);
        foreach (var frame in frames.Where(frame => !listed.Contains(frame)))
        {
            DarkroomFiles.Forget(frame);
        }
    });

    /// <summary>Tries a scan's handoff again. Wired in the next increment.</summary>
    public void RetryScan(DarkroomItem scan) => Room = Room.WithAttempt(scan.Id);

    /// <summary>
    /// Opens one picture in the editor. It comes back sent, deleted, or untouched — the
    /// editor writes nothing on the way out, so backing out really does leave it as taken.
    /// </summary>
    public void OpenEditor(DarkroomItem item)
    {
        if (item.Kind == DarkroomKind.Burst)
        {
            var burst = new Intent(this, typeof(BurstActivity));
            burst.PutExtra(EditorActivity.ItemExtra, item.Id);
            StartActivityForResult(burst, BurstRequest);
            return;
        }

        // A video opens in its player, a picture in the editor; both answer with the editor's results.
        var intent = new Intent(this, item.Kind == DarkroomKind.Video ? typeof(ClipActivity) : typeof(EditorActivity));
        intent.PutExtra(EditorActivity.ItemExtra, item.Id);
        intent.PutExtra(EditorActivity.CaptionExtra, item.Caption);
        StartActivityForResult(intent, EditorRequest);
    }

    private const int EditorRequest = 31;

    private const int BurstRequest = 32;

    // A burst came back kept (boards 7 and 8): the frames kept become pictures of their own, and the rest go undo-first
    // from the dog-ear, their bytes outliving the burst by the fold's length.
    private void BurstReturned(Result resultCode, Intent? data)
    {
        var id = data?.GetStringExtra(EditorActivity.ItemExtra);
        var keep = data?.GetIntArrayExtra(BurstActivity.KeepExtra);
        var burst = Room.Items.FirstOrDefault(entry => entry.Id == id && entry.Kind == DarkroomKind.Burst);
        // What Plate picked comes back however the screen was left, so the tray can say whose best it found.
        if (burst is not null && data?.GetIntArrayExtra(BurstActivity.PickedExtra) is { Length: > 0 } picked)
        {
            Room = Room.WithBurstPick(burst.Id, picked, data.GetStringArrayExtra(BurstActivity.NamesExtra) ?? []);
            burst = Room.Items.First(entry => entry.Id == burst.Id);
        }

        if ((int)resultCode != BurstActivity.KeptResult || burst is null || keep is null || keep.Length == 0)
        {
            return;
        }

        var kept = Room.KeepFrames(burst.Id, keep);
        Room = kept.Room;
        HeadLog.Info("Plate", PlateLogLines.BurstKept(kept.Kept.Count, kept.Dropped.Count));
        if (kept.Dropped.Count == 0)
        {
            return;
        }

        // Posted for the reason the editor's delete is: the render OnResume does would clear the fold straight away.
        content.Post(() => DogEar.Show(this, content, $"{kept.Dropped.Count} deleted.", () =>
        {
            Room = Room.PutBackBurst(burst, kept.Kept);
            RenderContent();
        }));
        ForgetFramesWhenTheFoldCloses(kept.Dropped);
    }

    private void EditorReturned(Result resultCode, Intent? data)
    {
        var id = data?.GetStringExtra(EditorActivity.ItemExtra);
        var item = Room.Items.FirstOrDefault(entry => entry.Id == id);
        if (item is null)
        {
            return;
        }

        // Take it out by picking it and using the same path the grid does, so there is one
        // way a thing leaves the room rather than two that can disagree.
        Room = Room.Choose(item.Id);
        var (remaining, taken) = Room.TakeChosen();
        Room = remaining;

        if ((int)resultCode == EditorActivity.SentResult)
        {
            Send(taken);
        }
        else if ((int)resultCode == EditorActivity.DeletedResult)
        {
            // The same undo the grid's delete gets: the act happens, the fold carries it,
            // and the bytes outlive the row.
            //
            // Posted rather than shown immediately: returning from a finished child Activity
            // calls OnActivityResult (here) BEFORE OnResume, and OnResume unconditionally
            // calls RenderContent(), which clears content's children — silently wiping this
            // fold out again in the same beat it was added, before it could ever be seen.
            // Posting to content's own message queue defers it until after that render has
            // settled, which is why the grid's own delete (never routed through another
            // Activity, so never raced against this) never needed to.
            content.Post(() =>
            {
                DogEar.Show(this, content, "1 deleted.", () =>
                {
                    Room = Room.Restore(taken);
                    RenderContent();
                });
            });
            ForgetWhenTheFoldCloses(taken);
        }
        else
        {
            Room = Room.Restore(taken);
        }
    }

    /// <summary>
    /// Asks Claude for the line over the waiting pictures.
    ///
    /// <para>Debounced by a plain guard rather than a timer: a burst is the ordinary way to
    /// fill this room, and one call per shutter press would be several calls for one
    /// decision. Anything that goes wrong is simply no line — a caption is a pleasant extra
    /// on a screen full of the owner's own pictures, never a reason the room fails.</para>
    ///
    /// <para>It cannot name anyone: Claude refuses to identify people in images. Where a name
    /// belongs, it comes from the Rolodex or from the owner writing it themselves.</para>
    /// </summary>
    private async Task CaptionSoon()
    {
        if (captioning)
        {
            return;
        }

        captioning = true;
        try
        {
            // Let a burst finish before asking about it.
            await Task.Delay(TimeSpan.FromSeconds(3));

            var waiting = Room.Items
                .Where(item => item.Kind == DarkroomKind.Photo)
                .Take(DarkroomCaptionClient.MostPictures)
                .ToList();
            if (waiting.Count == 0)
            {
                return;
            }

            var jpegs = new List<byte[]>(waiting.Count);
            foreach (var item in waiting)
            {
                var file = DarkroomFiles.FileFor(item);
                if (file.Exists())
                {
                    jpegs.Add(await System.IO.File.ReadAllBytesAsync(file.AbsolutePath!));
                }
            }

            // The shared Claude key, read live out of the encrypted vault — there are no
            // per-app key screens in this suite, and Plate is not about to be the first.
            var voiceOptions = VoiceOptionsAccess.ForHead(Account.GetAccessToken, "Plate");
            await voiceOptions.RefreshAsync(CancellationToken.None);

            var http = HeadHttp.Shared;
            var client = new DarkroomCaptionClient(
                http, voiceOptions, VoiceProfileAccess.ForHead(Account.GetAccessToken, "Plate"),
                HeadCredentialHealth.Store(), line => HeadLog.Warn("Caption", line));
            var line = await client.CaptionAsync(jpegs, CancellationToken.None);
            if (string.IsNullOrWhiteSpace(line))
            {
                return;
            }

            RunOnUiThread(() =>
            {
                Room = Room.WithCaption(waiting[0].Id, line);
                RenderContent();
            });
        }
        catch (Exception e)
        {
            // No line. Never a crash on the room the owner just opened.
            // Kept by its shape, never its message (audit 08 §6, §28).
            HeadLog.Quiet("Caption", "Darkroom caption didn’t complete", e);
        }
        finally
        {
            captioning = false;
        }
    }

    private bool captioning;

    /// <summary>
    /// The owner writes the line themselves. The model will not name a person in a picture,
    /// so where a name belongs this is how it gets there — and it is the answer whenever the
    /// machine's line is simply wrong.
    /// </summary>
    public void CaptionByHand(DarkroomItem item, string caption)
    {
        Room = Room.WithCaption(item.Id, caption);
        RenderContent();
    }

    private View BuildLayout()
    {
        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var edge = PaperTheme.Dp(this, DesignTokens.Shape.ScreenEdgeDp);

        // The page, and the binder gutter down its right edge. Everything above the bottom
        // bar lives inside the page; the tabs sit outside it, which is what stops them ever
        // overlapping content (§9's reserved gutter). The bottom bar is added to the root
        // after the spread, so it spans the full width, under the gutter too.
        var spread = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var page = new LinearLayout(this) { Orientation = Orientation.Vertical };

        headerSlot = new LinearLayout(this) { Orientation = Orientation.Vertical };
        headerSlot.SetPadding(edge, PaperTheme.Dp(this, DesignTokens.Space.X8), edge, 0);
        page.AddView(headerSlot);

        content = new FrameLayout(this);
        content.SetPadding(edge, 0, edge, 0);
        page.AddView(content, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });

        // The overlay host wraps the WHOLE page — header included — not just the content
        // frame, and pads itself down by the status-bar/display-cutout inset under enforced
        // edge-to-edge (API 35+). A dog-ear posted against `content` alone sat below the
        // header, which read as "inside the binder tabs" and partly behind the status bar
        // rather than at the very top of the page the way a folded corner should.
        var pageOverlayHost = PaperUi.WrapForTopInset(this, page);
        pageOverlay = pageOverlayHost;
        foreach (var area in areas)
        {
            area.Overlay = pageOverlayHost; // dog-ears and action cards overlay the whole page
        }

        spread.AddView(pageOverlayHost, new LinearLayout.LayoutParams(
            0, ViewGroup.LayoutParams.MatchParent) { Weight = 1 });

        binder = new BinderTabs(this);
        binder.SetAreas(areas.Select(area => area.Tab), activeIndex);
        binder.AreaSelected += index =>
        {
            // Tapping the tab you are already on returns that area to its root, which is why
            // this is not guarded on the index having changed.
            if (index == activeIndex)
            {
                while (Active.GoBack())
                {
                }
                RenderContent();
                return;
            }

            Active.OnShown(false);
            activeIndex = index;
            binder.SetActive(index);
            RenderContent();
            Active.OnShown(true);
        };
        spread.AddView(binder, new LinearLayout.LayoutParams(
            PaperTheme.Dp(this, BinderTabs.WidthDp), ViewGroup.LayoutParams.MatchParent));

        root.AddView(spread, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });

        // A slot rather than a bar: each area supplies its own actions, and an area with
        // none simply leaves it empty.
        bottomBarSlot = new FrameLayout(this);
        // Under the page, not the spread: the strip beside it runs to the foot (owner's ruling, audit W8.3b).
        page.AddView(bottomBarSlot);
        return root;
    }

    private void RenderContent()
    {
        headerSlot.RemoveAllViews();
        var header = PaperUi.ScreenHeader(this, Active.Title, Active.Tab.Hue);
        if (Active.BuildHeaderMark() is { } mark)
        {
            var holder = new FrameLayout(this);
            holder.AddView(header);
            holder.AddView(mark);
            headerSlot.AddView(holder);
        }
        else
        {
            headerSlot.AddView(header);
        }

        content.RemoveAllViews();
        content.AddView(Active.BuildView(), new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        StateSendNotice();

        bottomBarSlot.RemoveAllViews();
        if (Active.BuildBottomBar() is { } bar)
        {
            bottomBarSlot.AddView(bar);
        }
    }

    protected override void OnResume()
    {
        base.OnResume();
        // Google turned the background sign-in away: say so behind the fold (audit 11 §4).
        GoogleSignInHealth.ShowNotice(this, pageOverlay);
        // A picture Post sent while Plate was open is in the folder; this brings it into the room in memory.
        room = DarkroomFiles.Sweep(room);
        foreach (var area in areas)
        {
            area.Resume();
        }
        ApplyPendingArea();
        RenderContent();
        Active.OnShown(true);
    }

    // Consumes a switch requested by a secondary screen's binder tap. Cleared unconditionally
    // so a stale request never fires on some later, unrelated resume. RenderContent() above
    // always runs regardless, so this only needs to move activeIndex/binder before it does.
    private void ApplyPendingArea()
    {
        var pending = PendingArea;
        PendingArea = null;
        if (pending is not { } index || index < 0 || index >= areas.Length || index == activeIndex)
        {
            return;
        }

        activeIndex = index;
        binder.SetActive(index);
    }

    protected override void OnPause()
    {
        base.OnPause();
        foreach (var area in areas)
        {
            area.Pause();
        }
    }

    public override void OnBackPressed()
    {
        // The area gets first refusal — only it knows whether it is drilled into something.
        if (Active.GoBack())
        {
            RenderContent();
            return;
        }
        base.OnBackPressed();
    }

    /// <summary>Whether the last camera request came back refused without a dialog (audit 11 §23).</summary>
    public static bool CameraRefusedForGood { get; private set; }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions,
        Android.Content.PM.Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        // Denied with no reason to show means Android no longer asks: only the phone's settings can turn it on.
        var camera = Array.IndexOf(permissions, Android.Manifest.Permission.Camera);
        if (camera >= 0 && camera < grantResults.Length)
        {
            CameraRefusedForGood = grantResults[camera] != Android.Content.PM.Permission.Granted
                && !ShouldShowRequestPermissionRationale(Android.Manifest.Permission.Camera);
        }
        foreach (var area in areas)
        {
            area.OnPermissionsResult();
        }
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode == VoiceGoogleAccount.RequestCode)
        {
            VoiceGoogleAccount.HandleChooserResult(resultCode, data);
        }

        if (requestCode == EditorRequest)
        {
            EditorReturned(resultCode, data);
            return;
        }

        if (requestCode == BurstRequest)
        {
            BurstReturned(resultCode, data);
            return;
        }

        if (requestCode == PostSendRequest)
        {
            PostSendReturned(resultCode, data);
            return;
        }

        foreach (var area in areas)
        {
            area.OnActivityResult(requestCode, resultCode, data);
        }
    }
}
