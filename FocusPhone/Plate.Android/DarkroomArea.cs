using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using Codex.Domain.Design;
using Codex.Domain.Plate;
using Storyworthtelling.Time;
using Codex.Ui;
using Storyworthtelling.Materials;

namespace Plate;

/// <summary>
/// The Darkroom: everything that has not left, in one room.
///
/// <para>Pictures to choose between and the scan whose handoff has not been confirmed wait
/// together, because both are "not yet gone" and splitting them would mean remembering which
/// room to check.</para>
///
/// <para>The tab takes the <b>in-progress</b> teal rather than an identity hue: the Darkroom
/// is a workspace, not a warning, and the ochre that suited "Unsent" would read as a problem
/// on a room the owner is meant to enjoy being in. §9 lets a middle area draw on a semantic
/// role, which Post already does.</para>
///
/// <para><b>Nothing leaves on its own.</b> No expiry, no auto-send, no nag — all three were
/// offered and none was chosen. "My darkroom, my job."</para>
/// </summary>
public sealed class DarkroomArea(PlateActivity host) : PlateArea(host)
{
    private readonly PlateActivity shell = host;

    public override BinderArea Tab =>
        new("Darkroom", TabGlyphs.HangingPrint,
            PaperTheme.ProgressMark, PaperTheme.ProgressFill);

    private bool choosing;

    // The print laid in the tray by a tap on the line; none means the newest (DarkroomTray.Lay).
    private string? focus;

    // The last print that came up out of blank paper, so it comes up once and not on every visit.
    private string? lastCameUp;

    /// <summary>The safelight hangs by the heading (owner's approval of the developing tray, Dec 2026).</summary>
    public override View? BuildHeaderMark()
    {
        var side = PaperTheme.Dp(Host, (int)DarkroomDrawing.SafelightDp);
        return new SafelightView(Host) { LayoutParameters = new FrameLayout.LayoutParams(side, side, GravityFlags.Top | GravityFlags.End) };
    }

    public override View BuildView()
    {
        var room = shell.Room;
        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        var gap = PaperTheme.Dp(Host, DesignTokens.Space.X3);

        if (!room.HasAnything)
        {
            // The voice gets this seat, exactly as Post's gets the empty Mailbox: the drawn
            // line, said the owner's way once the voice answers (audit W10.2). Nothing else
            // is on the page, because there is nothing to act on.
            var empty = new LinearLayout(Host) { Orientation = Orientation.Vertical };
            empty.SetGravity(GravityFlags.Center);
            empty.AddView(PaperUi.Voice(Host, shell.EmptyLine()));
            column.AddView(empty, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });
            return column;
        }

        var lay = DarkroomTray.Lay(room, focus);
        column.AddView(PaperUi.Secondary(Host, DarkroomWords.Status(lay.Line.Count, room.ChosenCount, choosing, shell.LastSent)));

        var caption = room.Items.FirstOrDefault(item =>
            item.Kind == DarkroomKind.Photo && item.Caption.Length > 0);
        if (caption is not null && !choosing)
        {
            column.AddView(PaperUi.Voice(Host, caption.Caption));
        }

        // Pictures and videos: one in the tray, the rest on the line (owner's approval, Dec 2026).
        if (lay.InTray is { } inTray)
        {
            column.AddView(Line(lay), new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, PaperTheme.Dp(Host, DarkroomTray.LineHeightDp)));
            column.AddView(Tray(lay, inTray), new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, PaperTheme.Dp(Host, DarkroomTray.TrayHeightDp)) { TopMargin = gap });
            var note = PaperUi.Secondary(Host, DarkroomWords.Tray(inTray, lay.EmptyPeg == lay.Line.Count - 1, choosing));
            note.SetPadding(0, PaperTheme.Dp(Host, DesignTokens.Space.X1), 0, gap);
            column.AddView(note);
        }

        foreach (var scan in room.Items.Where(item => item.Kind == DarkroomKind.Scan))
        {
            column.AddView(ScanRow(scan));
        }

        var scroll = new ScrollView(Host) { FillViewport = true };
        scroll.AddView(column);
        return scroll;
    }

    // The line across the page, every print hanging from its peg in the order it came, oldest at the left; it scrolls
    // sideways when there are more than fit and opens at its newest end. The tray's own peg hangs empty.
    private View Line(TrayLay lay)
    {
        var holder = new FrameLayout(Host);
        holder.AddView(new CordView(Host), new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        var row = new LinearLayout(Host) { Orientation = Orientation.Horizontal };
        var side = PaperTheme.Dp(Host, DesignTokens.Space.X4);
        row.SetPadding(side, 0, side, 0);
        for (var index = 0; index < lay.Line.Count; index++)
        {
            var hanger = Hanger(lay.Line[index], index, empty: index == lay.EmptyPeg);
            row.AddView(hanger, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
            {
                RightMargin = PaperTheme.Dp(Host, DesignTokens.Space.X3),
            });
        }
        holder.AddView(row, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.MatchParent));

        var scroll = new HorizontalScrollView(Host) { HorizontalScrollBarEnabled = false, FillViewport = true };
        scroll.AddView(holder, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.MatchParent));
        scroll.Post(() => scroll.FullScroll(FocusSearchDirection.Right));
        return scroll;
    }

    private View Hanger(DarkroomItem item, int index, bool empty)
    {
        var place = DarkroomTray.Hang(index);
        var hanger = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        hanger.SetGravity(GravityFlags.CenterHorizontal);
        hanger.SetPadding(0, PaperTheme.Dp(Host, (int)place.DropDp), 0, 0);

        var width = PaperTheme.Dp(Host, DarkroomTray.LinePrintWidthDp);
        var height = PaperTheme.Dp(Host, DarkroomTray.LinePrintHeightDp);
        var peg = new LinearLayout.LayoutParams(PaperTheme.Dp(Host, DarkroomTray.PegWidthDp), PaperTheme.Dp(Host, DarkroomTray.PegHeightDp))
        {
            BottomMargin = -PaperTheme.Dp(Host, DesignTokens.Space.X2),
        };

        if (empty)
        {
            // Where the print in the tray hung: an empty place, so it is plain where it goes back to.
            hanger.AddView(new PegView(Host), peg);
            var gone = new View(Host) { ImportantForAccessibility = ImportantForAccessibility.No };
            gone.Background = PaperUi.Outline(Host, PaperTheme.Paper, PaperTheme.Hairline, 0, dashed: true);
            hanger.AddView(gone, new LinearLayout.LayoutParams(width, height));
            return hanger;
        }

        var print = Print(item, DesignTokens.Space.X1, DesignTokens.Space.X1, DesignTokens.Space.X2, width);
        hanger.AddView(new PegView(Host), peg);
        hanger.AddView(print, new LinearLayout.LayoutParams(width, height));
        hanger.PivotY = 0;
        hanger.Rotation = place.TiltDegrees;

        print.Clickable = true;
        print.ContentDescription = DarkroomWords.Cell(item, shell.Room.IsChosen(item.Id), DateTime.Now);
        print.Click += (_, _) =>
        {
            if (choosing)
            {
                shell.Room = shell.Room.Choose(item.Id);
            }
            else
            {
                // Laid in the tray: the one there goes back on the line.
                focus = item.Id;
            }
            Invalidate();
        };
        Actions(print, item);
        return hanger;
    }

    private View Tray(TrayLay lay, DarkroomItem item)
    {
        var tray = new TrayView(Host);
        var side = PaperTheme.Dp(Host, DesignTokens.Space.X6);
        var print = Print(item, DesignTokens.Space.X2, DesignTokens.Space.X2, DesignTokens.Space.X2,
            Host.Resources!.DisplayMetrics!.WidthPixels);
        print.Rotation = DarkroomTray.TrayTiltDegrees;
        tray.AddView(print, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent)
        {
            LeftMargin = side,
            RightMargin = side,
            TopMargin = side,
            BottomMargin = side,
        });

        print.Clickable = true;
        print.ContentDescription = DarkroomWords.Cell(item, shell.Room.IsChosen(item.Id), DateTime.Now);
        print.Click += (_, _) =>
        {
            if (choosing)
            {
                shell.Room = shell.Room.Choose(item.Id);
                Invalidate();
            }
            else
            {
                Open(item);
            }
        };
        Actions(print, item);

        if (DarkroomTray.ComesUp(lay, lastCameUp))
        {
            lastCameUp = item.Id;
            ComeUp(print);
        }
        return tray;
    }

    // A print: the picture on a border of bright paper, a video's film-strip edges and length, and when chosen the wash
    // and the ticked box (owner's approval, W9 mock-up item 5): a cull ends in a send or a delete of the only copy, and a
    // wash alone is colour alone.
    private FrameLayout Print(DarkroomItem item, int sideDp, int topDp, int bottomDp, int sidePx)
    {
        var print = new FrameLayout(Host)
        {
            Background = PaperUi.Outline(Host, PaperTheme.PaperBright, PaperTheme.Hairline, 0),
            Elevation = PaperTheme.Dp(Host, DesignTokens.Shape.HairlineDp),
        };
        var (side, top, bottom) = (PaperTheme.Dp(Host, sideDp), PaperTheme.Dp(Host, topDp), PaperTheme.Dp(Host, bottomDp));
        print.SetPadding(side, top, side, bottom);

        var picture = new FrameLayout(Host);
        var image = new ImageView(Host) { ImportantForAccessibility = ImportantForAccessibility.No };
        image.SetScaleType(ImageView.ScaleType.CenterCrop);
        picture.AddView(image, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        if (item.Kind == DarkroomKind.Video)
        {
            ShowVideo(picture, image, item, sidePx);
        }
        else if (item.Kind == DarkroomKind.Burst)
        {
            ShowBurst(picture, image, item);
        }
        else
        {
            image.SetImageURI(Android.Net.Uri.FromFile(shell.DarkroomFiles.FileFor(item)));
        }

        if (shell.Room.IsChosen(item.Id))
        {
            var wash = new View(Host) { ImportantForAccessibility = ImportantForAccessibility.No };
            wash.Background = PaperUi.Highlight(Host, PaperTheme.ProgressMark);
            picture.AddView(wash, new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
            var tick = new Checkbox(Host) { ImportantForAccessibility = ImportantForAccessibility.No };
            tick.SetPicked(true);
            var box = PaperTheme.Dp(Host, DesignTokens.Shape.CheckboxDp);
            var inset = PaperTheme.Dp(Host, DesignTokens.Space.X1);
            picture.AddView(tick, new FrameLayout.LayoutParams(box, box, GravityFlags.Top | GravityFlags.End)
            {
                TopMargin = inset,
                RightMargin = inset,
            });
        }

        print.AddView(picture, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        return print;
    }

    // A long-press starts the cull with that picture already picked, which is how it actually begins: you see the bad
    // one first. Already culling, it is just another pick.
    private void Actions(View print, DarkroomItem item)
    {
        print.LongClickable = true;
        PaperUi.NameLongPress(print, item.Kind switch
        {
            DarkroomKind.Video => "Actions for this video",
            DarkroomKind.Burst => "Actions for this burst",
            _ => "Actions for this picture",
        });
        print.LongClick += (_, _) =>
        {
            if (choosing)
            {
                shell.Room = shell.Room.Choose(item.Id);
                Invalidate();
                return;
            }
            ShowPhotoActions(item);
        };
    }

    // A picture that has just come comes up in the tray out of blank paper, over the Ink beat (§6); with animations off
    // it is simply there.
    private void ComeUp(View print)
    {
        if (PaperMotion.Reduced)
        {
            return;
        }

        var blank = new View(Host) { ImportantForAccessibility = ImportantForAccessibility.No };
        blank.SetBackgroundColor(PaperTheme.PaperBright);
        ((FrameLayout)print).AddView(blank, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        blank.Animate()!.Alpha(0f).SetDuration(DesignTokens.Motion.InkMs)
            .WithEndAction(new Java.Lang.Runnable(() => ((FrameLayout)print).RemoveView(blank)))!
            .Start();
    }

    // A video's print (owner's choice B, Dec 2026): a frame from it, pencilled film-strip edges, and its length on a
    // slip. The frame is drawn off the UI thread, since reading a video is slow; the print is paper until it lands.
    private void ShowVideo(FrameLayout frame, ImageView image, DarkroomItem item, int side)
    {
        frame.AddView(new FilmStripView(Host), new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        if (item.Length > TimeSpan.Zero)
        {
            var inset = PaperTheme.Dp(Host, DesignTokens.Space.X1) + PaperTheme.Dp(Host, (int)FilmStrip.WidthDp);
            frame.AddView(LengthSlip.For(Host, item.Length), new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Bottom | GravityFlags.Start)
            {
                LeftMargin = inset,
                BottomMargin = PaperTheme.Dp(Host, DesignTokens.Space.X1),
            });
        }

        var file = shell.DarkroomFiles.FileFor(item);
        Task.Run(() =>
        {
            var frameOf = ClipLength.Thumbnail(file, side);
            if (frameOf is not null)
            {
                Host.RunOnUiThread(() => image.SetImageBitmap(frameOf));
            }
        });
    }

    // A burst's print (the approved board 6): a small fanned stack of its first frames, the newest on top, with its count
    // on a slip. It counts as one thing waiting.
    private void ShowBurst(FrameLayout frame, ImageView image, DarkroomItem item)
    {
        frame.RemoveView(image);
        int[] turns = [6, -5, -2];
        var inset = PaperTheme.Dp(Host, DesignTokens.Space.X2);
        var shown = item.Frames.Take(turns.Length).ToList();
        for (var k = shown.Count - 1; k >= 0; k--)
        {
            var sheet = new FrameLayout(Host)
            {
                Background = PaperUi.Outline(Host, PaperTheme.PaperBright, PaperTheme.Hairline, 0),
                Rotation = turns[k],
                TranslationX = (k - 1) * PaperTheme.Dp(Host, DesignTokens.Space.X1),
                ImportantForAccessibility = ImportantForAccessibility.No,
            };
            var border = PaperTheme.Dp(Host, DesignTokens.Space.X1);
            sheet.SetPadding(border, border, border, border);
            var each = new ImageView(Host) { ImportantForAccessibility = ImportantForAccessibility.No };
            each.SetScaleType(ImageView.ScaleType.CenterCrop);
            each.SetImageURI(Android.Net.Uri.FromFile(shell.DarkroomFiles.FileNamed(shown[k])));
            sheet.AddView(each, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
            frame.AddView(sheet, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent)
            {
                LeftMargin = inset,
                RightMargin = inset,
                TopMargin = inset,
                BottomMargin = inset,
            });
        }

        frame.AddView(LengthSlip.Words(Host, BurstWords.Slip(item)), new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Bottom | GravityFlags.End));
    }

    private void ShowPhotoActions(DarkroomItem item)
    {
        if (item.Kind == DarkroomKind.Burst)
        {
            ActionCard.Show(Host, Overlay, "This burst",
                BurstWords.Cell(item, DateTime.Now),
                new CardAction("Open it", () => Open(item), Lead: true),
                new CardAction("Start choosing", () =>
                {
                    choosing = true;
                    shell.Room = shell.Room.Choose(item.Id);
                    Invalidate();
                }));
            return;
        }

        if (item.Kind == DarkroomKind.Video)
        {
            // A video has no caption to write: the voice reads pictures only.
            ActionCard.Show(Host, Overlay, "This one",
                TimeFormats.Clock12(item.CapturedAt),
                new CardAction("Open it", () => Open(item), Lead: true),
                new CardAction("Start choosing", () =>
                {
                    choosing = true;
                    shell.Room = shell.Room.Choose(item.Id);
                    Invalidate();
                }));
            return;
        }

        ActionCard.Show(Host, Overlay, "This one",
            TimeFormats.Clock12(item.CapturedAt),
            new CardAction("Open it", () => Open(item), Lead: true),
            new CardAction("Start choosing", () =>
            {
                // How a cull actually begins: you see the bad one first.
                choosing = true;
                shell.Room = shell.Room.Choose(item.Id);
                Invalidate();
            }),
            new CardAction("Write the caption", () => WriteCaption(item),
                Detail: "The model won’t name anyone in a picture."));
    }

    // The owner's own words. Where a name belongs, this is how it gets there — and it is the
    // answer whenever the machine's line is simply wrong.
    private void WriteCaption(DarkroomItem item)
    {
        var field = PaperUi.Field(Host, "in your own words");
        field.Text = item.Caption;

        var card = PaperUi.HairlineCard(Host);
        card.AddView(PaperUi.Label(Host, "Caption"));
        card.AddView(field);
        card.AddView(PaperUi.PrimaryButton(Host, "Keep it", () =>
        {
            ActionCard.Dismiss(Overlay);
            shell.CaptionByHand(item, field.Text ?? string.Empty);
        }));

        ActionCard.Dismiss(Overlay);
        var holder = new FrameLayout(Host);
        holder.AddView(card);
        Overlay.AddView(holder);
    }

    private View ScanRow(DarkroomItem scan)
    {
        var row = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        row.SetMinimumHeight(PaperTheme.Dp(Host, DesignTokens.Shape.ListRowMinHeightDp));
        row.AddView(PaperUi.Body(Host, $"{scan.Title} · {Pages(scan.Pages)}"));

        // A share intent cannot tell you it arrived, so a Drive or Post scan says exactly
        // that rather than claiming a success nobody confirmed. Only the reMarkable route
        // goes through our own library and can clear itself.
        var detail = scan.Destination == ScanDestination.Remarkable
            ? $"To the reMarkable · {Attempts(scan.Attempts)}"
            : $"Handed to {Where(scan.Destination)} — not confirmed";
        row.AddView(PaperUi.Secondary(Host, detail));

        row.Clickable = true;
        row.Click += (_, _) => ShowScanActions(scan);
        return row;
    }

    private static string Pages(int pages) => pages == 1 ? "1 page" : $"{pages} pages";

    private static string Attempts(int attempts) => attempts switch
    {
        0 => "not sent yet",
        1 => "1 attempt",
        _ => $"{attempts} attempts",
    };

    private static string Where(ScanDestination destination) =>
        destination == ScanDestination.Post ? "Post" : "Drive";

    private void ShowScanActions(DarkroomItem scan)
    {
        var actions = new List<CardAction>();
        if (scan.Destination == ScanDestination.Remarkable)
        {
            actions.Add(new CardAction("Try again", () => shell.RetryScan(scan)));
        }
        else
        {
            // The owner ticks it off, because only they can see whether it landed.
            actions.Add(new CardAction("It arrived", () => Clear(scan)));
            actions.Add(new CardAction("Hand it over again", () => shell.RetryScan(scan)));
        }
        actions.Add(new CardAction("Throw it away", () => Clear(scan)));

        ActionCard.Show(Host, Overlay, scan.Title,
            $"scanned {TimeFormats.Clock12(scan.CapturedAt)}", [.. actions]);
    }

    private void Clear(DarkroomItem scan)
    {
        shell.Room = shell.Room.Choose(scan.Id);
        var (remaining, taken) = shell.Room.TakeChosen();
        shell.Room = remaining;
        shell.Forget(taken);
        Invalidate();
    }

    private void Open(DarkroomItem item) => shell.OpenEditor(item);

    public override View? BuildBottomBar()
    {
        if (!shell.Room.HasAnything)
        {
            return null;
        }

        if (!choosing)
        {
            return PaperUi.BottomBar(Host,
                PaperUi.PrimaryButton(Host, "Send all", Send),
                PaperUi.SecondaryButton(Host, "Choose", () => { choosing = true; Invalidate(); }));
        }

        var chosen = shell.Room.ChosenCount;
        return PaperUi.BottomBar(Host,
            PaperUi.PrimaryButton(Host, chosen == 0 ? "Send all" : $"Send {chosen}", Send),
            PaperUi.SecondaryButton(Host,
                chosen == 0 ? "Delete" : $"Delete {chosen}", Delete),
            PaperUi.QuietButton(Host, "Done", () =>
            {
                choosing = false;
                shell.Room = ClearChoices(shell.Room);
                Invalidate();
            }));
    }

    /// <summary>Back leaves the cull rather than the app, which is a level to come up from.</summary>
    public override bool GoBack()
    {
        if (!choosing)
        {
            return false;
        }
        choosing = false;
        shell.Room = ClearChoices(shell.Room);
        return true;
    }

    private static Darkroom ClearChoices(Darkroom room)
    {
        var (cleared, taken) = room.TakeChosen();
        return room.ChosenCount == 0 ? room : cleared.Restore(taken);
    }

    private void Send()
    {
        var (remaining, taken) = shell.Room.TakeChosen();
        if (taken.Count == 0)
        {
            return;
        }

        shell.Room = remaining;
        choosing = false;
        Invalidate();
        shell.Send(taken);
    }

    private void Delete()
    {
        var (remaining, taken) = shell.Room.TakeChosen();
        if (taken.Count == 0)
        {
            return;
        }

        // §7: the act happens and an undo fold carries it, never a confirm dialog. This is a
        // decision made twenty times a day, and a dialog between the owner and each one is
        // the reason nobody culls. The bytes are not removed until the fold closes.
        shell.Room = remaining;
        choosing = false;
        Invalidate();

        DogEar.Show(Host, Overlay, taken.Count == 1 ? "1 deleted." : $"{taken.Count} deleted.",
            () =>
            {
                shell.Room = shell.Room.Restore(taken);
                Invalidate();
            });
        shell.ForgetWhenTheFoldCloses(taken);
    }
}
