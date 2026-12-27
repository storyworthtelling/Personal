using Android.Graphics;
using Android.Graphics.Pdf;
using Android.OS;
using Android.Views;
using Android.Widget;
using Codex.Domain.Charts;
using Codex.Domain.Design;
using Codex.Ui;

namespace Score;

/// <summary>A published score's PDF, drawn a page at a time off the main thread. Android draws one page of a file at once, so the calls take turns.</summary>
internal sealed class ScorePages : IDisposable
{
    private readonly object drawing = new();
    private readonly ParcelFileDescriptor file;
    private readonly PdfRenderer pages;
    private bool closed;

    private ScorePages(ParcelFileDescriptor file, PdfRenderer pages)
    {
        (this.file, this.pages) = (file, pages);
        Count = pages.PageCount;
        using var first = pages.OpenPage(0)!;
        Shape = first.Height / (float)first.Width;
    }

    public int Count { get; }

    /// <summary>A page's height over its width.</summary>
    public float Shape { get; }

    public static ScorePages Open(string path)
    {
        var file = ParcelFileDescriptor.Open(new Java.IO.File(path), ParcelFileMode.ReadOnly)!;
        try
        {
            return new ScorePages(file, new PdfRenderer(file));
        }
        catch
        {
            file.Close();
            throw;
        }
    }

    /// <returns>The page on white, or null once the score has been put away.</returns>
    public Bitmap? Draw(int page, int width)
    {
        lock (drawing)
        {
            if (closed)
            {
                return null;
            }

            using var opened = pages.OpenPage(page)!;
            var drawn = Bitmap.CreateBitmap(width, Math.Max(1, (int)((long)width * opened.Height / opened.Width)), Bitmap.Config.Argb8888!)!;
            drawn.EraseColor(PaperTheme.PaperBright);
            opened.Render(drawn, null, null, PdfRenderMode.ForDisplay);
            return drawn;
        }
    }

    /// <summary>How it opens: the first lines of music on the first page, without the white round them.</summary>
    public Bitmap? Opening(int width)
    {
        if (Draw(0, width) is not { } page)
        {
            return null;
        }

        var row = new int[page.Width];
        var ink = new bool[page.Height];
        var paper = PaperTheme.PaperBright.ToArgb();
        for (var y = 0; y < page.Height; y++)
        {
            page.GetPixels(row, 0, page.Width, 0, y, page.Width, 1);
            ink[y] = row.Any(pixel => pixel != paper);
        }
        var (top, bottom) = OpeningCrop.Of(ink);
        var cut = Bitmap.CreateBitmap(page, 0, top, page.Width, bottom - top)!;
        if (!ReferenceEquals(cut, page))
        {
            page.Recycle();
        }
        return cut;
    }

    public void Dispose()
    {
        lock (drawing)
        {
            if (!closed)
            {
                closed = true;
                pages.Close();
                file.Close();
            }
        }
    }
}

/// <summary>Every page of a score down one scroll, each drawn as it comes near and let go once it is well past, so a long score holds only a few.</summary>
internal sealed class ScorePageScroll : ScrollView
{
    private readonly ScorePages score;
    private readonly Action<int> open;
    private readonly List<ImageView> sheets = [];
    private readonly HashSet<int> held = [];
    private int width;

    /// <param name="open">A page was tapped.</param>
    public ScorePageScroll(Android.Content.Context context, ScorePages score, Action<int> open) : base(context)
    {
        (this.score, this.open) = (score, open);
        var column = new LinearLayout(context) { Orientation = Orientation.Vertical };
        var gap = PaperTheme.Dp(context, DesignTokens.Space.X1);
        column.SetPadding(gap, 0, gap, PaperTheme.Dp(context, DesignTokens.Space.X6));
        column.AddView(PaperUi.Secondary(context, PublishedWords.TapAPage));
        for (var page = 0; page < score.Count; page++)
        {
            var at = page;
            var sheet = new ImageView(context) { ContentDescription = PublishedWords.PageOf(page + 1, score.Count), Clickable = true };
            sheet.SetBackgroundColor(PaperTheme.PaperBright);
            sheet.SetScaleType(ImageView.ScaleType.FitXy);
            sheet.Elevation = gap / 2f;
            sheet.Click += (_, _) => this.open(at);
            sheets.Add(sheet);
            column.AddView(sheet, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0) { TopMargin = PaperTheme.Dp(context, DesignTokens.Space.X3) });
        }
        AddView(column);
    }

    protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
    {
        base.OnSizeChanged(w, h, oldw, oldh);
        var across = w - (2 * PaperTheme.Dp(Context!, DesignTokens.Space.X1));
        if (across <= 0 || across == width)
        {
            return;
        }

        width = across;
        Post(() =>
        {
            foreach (var sheet in sheets)
            {
                var place = sheet.LayoutParameters!;
                place.Height = (int)(width * score.Shape);
                sheet.LayoutParameters = place;
            }
            Post(Look);
        });
    }

    protected override void OnScrollChanged(int l, int t, int oldl, int oldt)
    {
        base.OnScrollChanged(l, t, oldl, oldt);
        Look();
    }

    protected override void OnDetachedFromWindow()
    {
        base.OnDetachedFromWindow();
        foreach (var page in held.ToList())
        {
            LetGo(page);
        }
    }

    // A screen's height of pages either side is kept.
    private void Look()
    {
        for (var page = 0; page < sheets.Count; page++)
        {
            var sheet = sheets[page];
            var near = sheet.Height > 0 && sheet.Bottom > ScrollY - Height && sheet.Top < ScrollY + (2 * Height);
            if (near && held.Add(page))
            {
                Fetch(page);
            }
            else if (!near && held.Contains(page))
            {
                LetGo(page);
            }
        }
    }

    private void Fetch(int page) => _ = Task.Run(() =>
    {
        try
        {
            if (score.Draw(page, width) is { } drawn)
            {
                Post(() =>
                {
                    if (held.Contains(page) && IsAttachedToWindow)
                    {
                        sheets[page].SetImageBitmap(drawn);
                    }
                    else
                    {
                        drawn.Recycle();
                    }
                });
            }
        }
        catch (Exception e)
        {
            AudioDiagnostics.LogWarning("Chart", "Drawing a page of a score failed", e);
        }
    });

    private void LetGo(int page)
    {
        held.Remove(page);
        sheets[page].SetImageBitmap(null);
    }
}
