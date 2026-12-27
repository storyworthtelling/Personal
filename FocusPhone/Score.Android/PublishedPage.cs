using Android.App;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using Codex.Domain.Charts;
using Codex.Domain.Design;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Ui;
using Codex.Ui.Http;

namespace Score;

/// <summary>
/// A classical piece's published score, looked for before anything is listened to (the owner's approved board 14, Dec 2026):
/// Mutopia's typeset one with how it opens, all its pages, or one up close. With none there, the page leads with IMSLP,
/// which only ever opens in the browser for the owner to pick an edition: Score downloads nothing from it.
/// </summary>
internal sealed class PublishedPage(Activity host, ChartShelf shelf, Action changed)
{
    private const float CloseUp = 2f;

    private enum Stage
    {
        Looking,
        Found,
        None,
        CouldNotAsk,
    }

    private readonly MutopiaClient mutopia = new(HeadHttp.Shared);

    private Track? track;
    private WorkName work = null!;
    private Stage stage;
    private SavedScore? saved;
    private ScorePages? pages;
    private Bitmap? opening;
    private bool drawing;
    private bool allPages;
    private int? closeUp;
    private ScorePageScroll? scroll;
    private string? problem;
    private CancellationTokenSource? looking;

    /// <summary>Sends the PDF at a path to the reMarkable.</summary>
    public required Action<string> Send { get; init; }

    /// <summary>Opens the chart, or makes one.</summary>
    public required Action ChartIt { get; init; }

    public bool IsOpen => track is not null;

    public bool HasScore => saved is not null;

    /// <summary>What back is named for inside the score, or null on its first page.</summary>
    public string? BackTo => closeUp is not null ? PublishedWords.AllPages : allPages ? PublishedWords.TheScore : null;

    public string? HeaderLine => closeUp is { } page ? PublishedWords.PageOf(page + 1, pages!.Count) : work.Line ?? track!.DisplayArtist;

    public void Open(Track song, WorkName named)
    {
        Close();
        (track, work, problem) = (song, named, null);
        saved = shelf.Scores.Load(song.Id);
        if (saved is null)
        {
            Look();
        }
        else
        {
            stage = Stage.Found;
            Draw();
        }
    }

    public void Close()
    {
        looking?.Cancel();
        looking = null;
        track = null;
        saved = null;
        (allPages, closeUp, scroll, drawing) = (false, null, null, false);
        opening = null;
        pages?.Dispose();
        pages = null;
    }

    /// <returns>Whether there was a level of the score to come up from.</returns>
    public bool GoBack()
    {
        if (closeUp is not null)
        {
            closeUp = null;
        }
        else if (allPages)
        {
            (allPages, scroll) = (false, null);
        }
        else
        {
            return false;
        }
        changed();
        return true;
    }

    // ---- Finding it ----

    private void Look()
    {
        stage = Stage.Looking;
        var (song, named) = (track!, work);
        var stop = looking = new CancellationTokenSource();
        _ = Task.Run(async () =>
        {
            SavedScore? kept = null;
            var asked = false;
            try
            {
                var look = await mutopia.FindAsync(named, stop.Token);
                asked = look.Asked;
                if (look is { Score: { } score, Pdf: { } pdf })
                {
                    kept = shelf.Scores.Save(song.Id, score, pdf);
                }
                AudioDiagnostics.LogInfo("Chart", PublishedWords.Log(look.Asked, kept is not null, look.Searches, look.Seen, look.Pdf?.Length ?? 0));
            }
            catch (System.OperationCanceledException)
            {
                return;
            }
            catch (Exception e)
            {
                AudioDiagnostics.LogWarning("Chart", "Looking for a published score failed", e);
            }

            host.RunOnUiThread(() =>
            {
                if (stop != looking || stop.IsCancellationRequested)
                {
                    return;
                }

                (saved, stage) = (kept, kept is not null ? Stage.Found : asked ? Stage.None : Stage.CouldNotAsk);
                Draw();
                changed();
            });
        });
    }

    // Opens the file and draws how it starts.
    private void Draw()
    {
        if (saved is not { } score || drawing)
        {
            return;
        }

        drawing = true;
        var song = track!;
        var width = host.Resources!.DisplayMetrics!.WidthPixels;
        _ = Task.Run(() =>
        {
            ScorePages? opened = null;
            Bitmap? first = null;
            try
            {
                opened = ScorePages.Open(score.Path);
                first = opened.Opening(width);
            }
            catch (Exception e)
            {
                AudioDiagnostics.LogWarning("Chart", "Opening a published score failed", e);
                shelf.Scores.Forget(song.Id);
            }

            host.RunOnUiThread(() =>
            {
                if (track?.Id != song.Id || !drawing || pages is not null)
                {
                    opened?.Dispose();
                    return;
                }

                (pages, opening, drawing) = (opened, first, false);
                problem = opened is null ? PublishedWords.WontOpen : null;
                changed();
            });
        });
    }

    // ---- The page ----

    public View BuildView(BinderArea tab)
    {
        if (closeUp is { } near && pages is { } score)
        {
            return CloseUpOf(score, near);
        }
        if (allPages && pages is { } all)
        {
            var at = scroll?.ScrollY ?? 0; // where the last drawing of it was
            var shown = scroll = new ScorePageScroll(host, all, page =>
            {
                closeUp = page;
                changed();
            });
            if (at > 0)
            {
                shown.ViewTreeObserver!.AddOnGlobalLayoutListener(new ScrollOnce(shown, at));
            }
            return shown;
        }

        var column = new LinearLayout(host) { Orientation = Orientation.Vertical };
        var gap = PaperTheme.Dp(host, DesignTokens.Space.X1);
        column.SetPadding(gap, 0, gap, PaperTheme.Dp(host, DesignTokens.Space.X6));
        if (stage == Stage.Looking)
        {
            var doing = new PastedSheet(host, 0);
            doing.AddView(PaperUi.StatusLine(host, PublishedWords.Looking));
            Paste(column, doing, 0.4f);
        }
        else
        {
            var said = new PastedSheet(host, 0);
            said.AddView(PaperUi.Heading(host, saved is not null ? PublishedWords.Found : stage == Stage.None ? PublishedWords.NotFound : PublishedWords.CouldNotAsk));
            said.AddView(PaperUi.Secondary(host, saved is { } found ? PublishedWords.From(found.Score, work) : PublishedWords.ImslpHint));
            if (problem is { } wrong && (saved is null || opening is not null))
            {
                said.AddView(PaperUi.ProblemLine(host, wrong));
            }
            Paste(column, said, -0.4f);
        }

        if (saved is not null)
        {
            var sheet = new PastedSheet(host, 0);
            if (opening is { } first)
            {
                var picture = new ImageView(host) { ImportantForAccessibility = ImportantForAccessibility.No };
                picture.SetAdjustViewBounds(true);
                picture.SetImageBitmap(first);
                sheet.AddView(picture, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
                sheet.AddView(PaperUi.Secondary(host, PublishedWords.Opens));
            }
            else
            {
                sheet.AddView(problem is { } why ? PaperUi.ProblemLine(host, why) : PaperUi.StatusLine(host, PublishedWords.Opening));
            }
            Paste(column, sheet, 0.4f);
        }

        var rows = new PastedSheet(host, 0);
        if (saved is not null)
        {
            AddRow(rows, PublishedWords.Imslp, LookOnImslp);
        }
        var charted = shelf.Has(track!.Id);
        if (charted || track.Duration <= ChartWords.Longest)
        {
            if (rows.ChildCount > 0)
            {
                var rule = new View(host);
                rule.SetBackgroundColor(PaperTheme.Hairline);
                rows.AddView(rule, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, PaperTheme.Dp(host, DesignTokens.Shape.HairlineDp)));
            }
            AddRow(rows, charted ? ChartWords.Open : track.Availability == TrackAvailability.Local ? PublishedWords.FromFile : PublishedWords.Listen, ChartIt);
        }
        if (rows.ChildCount > 0)
        {
            Paste(column, rows, -0.2f);
        }

        var whole = new ScrollView(host);
        whole.AddView(column);
        return whole;
    }

    /// <param name="sending">Whether this song is on its way to the tablet already.</param>
    public View? BuildBottomBar(bool sending)
    {
        if (saved is null)
        {
            var imslp = PaperUi.PrimaryButton(host, PublishedWords.Imslp, LookOnImslp);
            return stage == Stage.CouldNotAsk
                ? PaperUi.BottomBar(host, PaperUi.SecondaryButton(host, "Try again", () =>
                {
                    Look();
                    changed();
                }), imslp)
                : PaperUi.BottomBar(host, imslp);
        }

        if (allPages)
        {
            var alone = PaperUi.PrimaryButton(host, TabletPages.Send, () => Send(saved.Path));
            alone.Enabled = !sending;
            return PaperUi.BottomBar(host, alone);
        }

        var send = PaperUi.SecondaryButton(host, TabletPages.Send, () => Send(saved.Path));
        send.Enabled = !sending;
        var open = PaperUi.PrimaryButton(host, PublishedWords.OpenScore, () =>
        {
            allPages = true;
            changed();
        });
        open.Enabled = pages is not null;
        return PaperUi.BottomBar(host, send, open);
    }

    private void LookOnImslp()
    {
        if (!ScoreLinks.Open(host, work.ImslpSearch))
        {
            problem = PublishedWords.NoBrowser;
            changed();
        }
    }

    // One page as wide as the screen, sharp enough to zoom into.
    private View CloseUpOf(ScorePages score, int page)
    {
        var frame = new FrameLayout(host);
        frame.AddView(PaperUi.StatusLine(host, PublishedWords.Opening));
        var width = (int)(host.Resources!.DisplayMetrics!.WidthPixels * CloseUp);
        _ = Task.Run(() =>
        {
            Bitmap? drawn = null;
            try
            {
                drawn = score.Draw(page, width);
            }
            catch (Exception e)
            {
                AudioDiagnostics.LogWarning("Chart", "Drawing a page of a score failed", e);
            }

            host.RunOnUiThread(() =>
            {
                frame.RemoveAllViews();
                frame.AddView(drawn is null ? PaperUi.ProblemLine(host, PublishedWords.WontOpen)
                    : new ZoomPictureView(host, drawn, PublishedWords.PageOf(page + 1, score.Count)));
            });
        });
        return frame;
    }

    private void AddRow(LinearLayout rows, string label, Action act)
    {
        var row = PaperUi.Body(host, label);
        row.Gravity = GravityFlags.CenterVertical;
        row.SetMinimumHeight(PaperTheme.Dp(host, DesignTokens.Shape.TouchTargetDp));
        row.Clickable = true;
        row.Click += (_, _) => act();
        rows.AddView(row);
    }

    private void Paste(LinearLayout column, View sheet, float tilt)
    {
        sheet.Rotation = tilt;
        column.AddView(sheet, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            TopMargin = PaperTheme.Dp(host, DesignTokens.Space.X3),
        });
    }

    // The pages have no height until they are laid out, so the place is found again once they do.
    private sealed class ScrollOnce(ScorePageScroll scroll, int at) : Java.Lang.Object, ViewTreeObserver.IOnGlobalLayoutListener
    {
        public void OnGlobalLayout()
        {
            if (scroll.GetChildAt(0) is { } column && column.Height > at)
            {
                scroll.ViewTreeObserver!.RemoveOnGlobalLayoutListener(this);
                scroll.ScrollTo(0, at);
            }
        }
    }
}
