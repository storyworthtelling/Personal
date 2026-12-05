using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Views.Accessibility;
using Android.Widget;
using Codex.Domain.Apps;
using Codex.Domain.Home;
using Codex.Domain.Design;
using Codex.Ui;

namespace Flyleaf;

/// <summary>
/// The realistic Flyleaf bookcase (a scoped DESIGN.md §1/§5 exception): a warm walnut back wall
/// with implied firelight, wooden ledges, and books that stand cover-out on the home shelves and
/// spine-out down the tray, with antique-bronze bookends on the category shelves. It hosts the
/// full continuous scene — clock shelf, home, siblings, categories, loose — inside a ScrollView,
/// so swiping up scrolls the same shelf down into the tray.
/// <para>
/// Geometry is the unit-tested <see cref="BookshelfLayout"/>; this view is the painter. The static
/// scene is baked once per size into screen-high tiles (only those near the screen are held) and blitted on scroll; only the live clock hands and
/// the notification bookmark tabs are redrawn on invalidate. The look is tuned on-device (this is
/// the first pass); the math underneath is verified in Codex.Tests.
/// </para>
/// </summary>
public class BookshelfView : View, IDrawnControls
{
    private readonly IShelfArt art;
    private readonly float density;
    private readonly ShelfMetrics metrics;

    private IReadOnlyList<ShelfSpec> shelves = [];
    private ShelfSceneLayout layout = new([], 0);
    // Baked in screen-high tiles, of which only those near the screen are held (efficiency audit §14).
    private readonly Dictionary<int, Bitmap> tiles = [];
    private bool bakeFailed;
    private TimeSpan time;
    private float viewportHeight;

    // The walnut wood texture, tiled as the single continuous back wall of the whole case. Loaded once,
    // recycled on detach. (The old freestanding painted home backdrop is retired — one native case now.)
    private Bitmap? woodTexture;

    private readonly GestureDetector gesture;

    // A node per book, the clock and each named bookend, decided from the layout the painter draws (ShelfAccess), so
    // TalkBack, Switch Access and a finger all reach the same things (audit W9.2).
    private IReadOnlyList<ShelfNode> nodes = [];
    private readonly ShelfNodes provider;
    private int focusedNode = AccessibilityNodeProvider.HostViewId;
    private int hoveredNode = AccessibilityNodeProvider.HostViewId;

    public Action<PlacedItem>? ItemTapped;
    public Action<PlacedItem>? ItemLongPressed;

    public BookshelfView(Context context, IShelfArt art) : base(context)
    {
        this.art = art;
        density = context.Resources!.DisplayMetrics!.Density;
        metrics = PxMetrics(density);
        gesture = new GestureDetector(context, new TapListener(this));
        provider = new ShelfNodes(this);
        ImportantForAccessibility = ImportantForAccessibility.Yes;
        ContentDescription = "Bookshelf";
    }

    /// <summary>Sets the shelves to render; re-lays out and re-bakes on the next measure/draw.</summary>
    public void SetScene(IReadOnlyList<ShelfSpec> newShelves)
    {
        shelves = newShelves;
        DropBaked();
        RequestLayout();
        Invalidate();
    }

    /// <summary>Updates the live clock time (redraws hands only).</summary>
    public void SetTime(TimeSpan value)
    {
        time = value;
        Invalidate();
    }

    /// <summary>Re-queries notification state and redraws the bookmark tabs (no re-bake).</summary>
    public void RefreshBookmarks() => Invalidate();

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
    {
        var width = MeasureSpec.GetSize(widthMeasureSpec);
        // We live inside a ScrollView, which measures us with an unbounded height — so the viewport
        // (the first screen the home fills) is the immersive display height, not the measure spec.
        var vh = Resources!.DisplayMetrics!.HeightPixels;
        if (width > 0 && (layout.Shelves.Count == 0 || Math.Abs(BakedWidth() - width) > 0.5f
            || Math.Abs(viewportHeight - vh) > 0.5f))
        {
            viewportHeight = vh;
            layout = BookshelfLayout.Build(width, metrics, shelves, viewportHeight);
            nodes = ShelfAccess.Nodes(layout, DesignTokens.Shape.TouchTargetDp * density, density);
            DropBaked();
        }
        var height = Math.Max((int)layout.TotalHeight, MeasureSpec.GetSize(heightMeasureSpec));
        SetMeasuredDimension(width, height);
    }

    private Bitmap? WoodTexture => woodTexture ??= TryDecode(Resource.Drawable.shelf_wood_texture);

    private Bitmap? TryDecode(int resId)
    {
        try { return BitmapFactory.DecodeResource(Resources, resId); }
        catch (Exception) { return null; }
    }

    protected override void OnAttachedToWindow()
    {
        base.OnAttachedToWindow();
        if (Parent is ScrollView scroll)
        {
            scroll.ScrollChange += OnScrolled;
        }
    }

    protected override void OnDetachedFromWindow()
    {
        base.OnDetachedFromWindow();
        if (Parent is ScrollView scroll)
        {
            scroll.ScrollChange -= OnScrolled;
        }
        woodTexture?.Recycle(); woodTexture = null;
        DropBaked();
    }

    // A hardware-drawn view records its picture once, not once per scroll, so the visible band is read from the
    // scroll position, and the view is redrawn only when the scroll reaches a tile it has not drawn.
    private (int First, int Last) drawnTiles = (0, -1);

    private void OnScrolled(object? sender, View.ScrollChangeEventArgs e)
    {
        if (VisibleTiles() != drawnTiles)
        {
            Invalidate();
        }
    }

    private (int First, int Last) VisibleTiles()
    {
        var top = Parent is ScrollView scroll ? scroll.ScrollY : 0;
        var height = Parent is ScrollView viewport ? viewport.Height : Height;
        return ShelfTiles.Visible((int)layout.TotalHeight, TileHeight, top, top + Math.Max(height, 1));
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is not null)
        {
            gesture.OnTouchEvent(e);
        }
        return true;
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        if (Width <= 0 || layout.Shelves.Count == 0)
        {
            return;
        }
        if (!DrawTiles(canvas))
        {
            DrawScene(canvas); // OOM fallback: paint straight to the screen canvas
        }
        DrawLiveLayer(canvas);
    }

    // ---- Baking ----

    private float bakedWidth = -1;
    private float BakedWidth() => bakedWidth;

    private void DropBaked()
    {
        foreach (var tile in tiles.Values)
        {
            tile.Recycle();
        }
        tiles.Clear();
        bakeFailed = false;
        bakedWidth = -1;
    }

    private int TileHeight => Math.Max(1, Resources?.DisplayMetrics?.HeightPixels ?? 2000);

    // Draws the tiles the visible band touches, baking any not yet held and letting go of those far from it.
    // False when a tile could not be made (out of memory), so the caller paints the scene directly.
    private bool DrawTiles(Canvas canvas)
    {
        if (bakeFailed || layout.TotalHeight <= 0)
        {
            return false;
        }

        var total = (int)layout.TotalHeight;
        var tileHeight = TileHeight;
        var (first, last) = VisibleTiles();
        drawnTiles = (first, last);

        foreach (var index in tiles.Keys.Where(index => !ShelfTiles.Keep(index, first, last)).ToList())
        {
            tiles[index].Recycle();
            tiles.Remove(index);
        }

        // The tile either side is drawn too, so a short scroll lands on a picture already recorded.
        for (var index = Math.Max(0, first - 1); index <= Math.Min(ShelfTiles.Count(total, tileHeight) - 1, last + 1); index++)
        {
            if (!tiles.TryGetValue(index, out var tile))
            {
                try
                {
                    tile = Bitmap.CreateBitmap(Width, ShelfTiles.HeightOf(index, total, tileHeight), Bitmap.Config.Argb8888!)!;
                    var tileCanvas = new Canvas(tile);
                    tileCanvas.Translate(0, -index * tileHeight);
                    DrawScene(tileCanvas);
                    tiles[index] = tile;
                }
                catch (Java.Lang.Throwable)
                {
                    DropBaked();
                    bakeFailed = true;
                    return false;
                }
            }
            canvas.DrawBitmap(tile, 0, index * tileHeight, null);
        }

        bakedWidth = Width;
        return true;
    }

    // ---- Static scene ----

    private void DrawScene(Canvas canvas)
    {
        DrawBackWall(canvas);
        foreach (var shelf in layout.Shelves)
        {
            // Every shelf draws its own native board now (home + tray), all in one coordinate system, so
            // books rest on the shelves by construction.
            DrawLedge(canvas, shelf.Ledge);
            if (shelf.Bookend is { } bookend)
            {
                DrawBookend(canvas, bookend, shelf.BookendGlyph);
            }
            foreach (var item in shelf.Items)
            {
                switch (item.Face)
                {
                    case ShelfFace.CoverOut: DrawCoverBook(canvas, item); break;
                    case ShelfFace.SpineOut: DrawSpineBook(canvas, item); break;
                    case ShelfFace.Clock: break; // drawn live
                }
            }
        }
    }

    private void DrawBackWall(Canvas canvas)
    {
        // ONE continuous walnut back wall for the whole case (home + tray) — the wood texture tiled down
        // the entire scroll — so the home shelves flow straight into the tray with no seam. The freestanding
        // painted backdrop (a self-contained cabinet with its own base) is retired: it couldn't continue
        // downward, which is what made scrolling into the tray feel unnatural.
        if (WoodTexture is { } tex)
        {
            using var paint = new Paint { AntiAlias = true };
            using var shader = new BitmapShader(tex, Shader.TileMode.Clamp!, Shader.TileMode.Repeat!);
            var scale = Width / (float)tex.Width;
            using var m = new Matrix();
            m.SetScale(scale, scale);
            shader.SetLocalMatrix(m);
            paint.SetShader(shader);
            canvas.DrawRect(0, 0, Width, Height, paint);
        }
        else
        {
            DrawGradientWall(canvas, 0, Height);
        }
        DrawCaseFrame(canvas);
    }

    // The case's own structure drawn over the back wall: two side posts running the full scroll height and
    // a lit crown board at the very top. Gives the continuous case real depth and frames every shelf, home
    // and tray alike, between the posts.
    private void DrawCaseFrame(Canvas canvas)
    {
        var side = metrics.SidePadding; // the side posts occupy the content inset; shelves span between them
        using (var post = new Paint { AntiAlias = true })
        {
            post.SetShader(Linear(0, 0, side, 0, PaperTheme.WalnutDeep, PaperTheme.Walnut));
            canvas.DrawRect(0, 0, side, Height, post);
            post.SetShader(Linear(Width - side, 0, Width, 0, PaperTheme.Walnut, PaperTheme.WalnutDeep));
            canvas.DrawRect(Width - side, 0, Width, Height, post);
        }
        using (var bevel = new Paint { AntiAlias = true, Color = WithAlpha(PaperTheme.WalnutLight, 130), StrokeWidth = 1.5f * density })
        {
            bevel.SetStyle(Paint.Style.Stroke);
            canvas.DrawLine(side, 0, side, Height, bevel);
            canvas.DrawLine(Width - side, 0, Width - side, Height, bevel);
        }
        var crownH = 12 * density;
        using (var crown = new Paint { AntiAlias = true })
        {
            crown.SetShader(Linear(0, 0, 0, crownH, PaperTheme.WalnutLight, PaperTheme.Walnut));
            canvas.DrawRect(0, 0, Width, crownH, crown);
        }
        using (var sh = new Paint { AntiAlias = true })
        {
            sh.SetShader(Linear(0, crownH, 0, crownH + 8 * density,
                WithAlpha(PaperTheme.WalnutDeep, 110), WithAlpha(PaperTheme.WalnutDeep, 0)));
            canvas.DrawRect(0, crownH, Width, crownH + 8 * density, sh);
        }
    }

    private void DrawGradientWall(Canvas canvas, float top, float bottom)
    {
        using var paint = new Paint { AntiAlias = true };
        paint.SetShader(Linear(0, top, 0, bottom, PaperTheme.WalnutDeep, PaperTheme.Walnut));
        canvas.DrawRect(0, top, Width, bottom, paint);
    }

    private void DrawLedge(Canvas canvas, LayoutRect ledge)
    {
        using var fill = new Paint { AntiAlias = true, Color = PaperTheme.Walnut };
        var r = 3 * density;
        canvas.DrawRoundRect(ledge.Left, ledge.Top, ledge.Right, ledge.Bottom, r, r, fill);
        using var top = new Paint { AntiAlias = true, Color = PaperTheme.WalnutLight, StrokeWidth = density };
        canvas.DrawLine(ledge.Left, ledge.Top + density, ledge.Right, ledge.Top + density, top);
        // Soft shadow the shelf casts below.
        using var shadow = new Paint { AntiAlias = true };
        shadow.SetShader(Linear(0, ledge.Bottom, 0, ledge.Bottom + 8 * density,
            WithAlpha(PaperTheme.WalnutDeep, 90), WithAlpha(PaperTheme.WalnutDeep, 0)));
        canvas.DrawRect(ledge.Left, ledge.Bottom, ledge.Right, ledge.Bottom + 8 * density, shadow);
    }

    private void DrawContactShadow(Canvas canvas, LayoutRect rect)
    {
        var r = ToRectF(rect);
        // A soft, blurred cast shadow pooled under the item and offset slightly right (light from the
        // upper-left), so it reads as a solid object standing ON the wood rather than a card pasted on.
        using var shadow = new Paint { AntiAlias = true, Color = WithAlpha(PaperTheme.WalnutDeep, 150) };
        shadow.SetMaskFilter(new BlurMaskFilter(5 * density, BlurMaskFilter.Blur.Normal));
        canvas.DrawOval(r.Left + 1 * density, r.Bottom - 4 * density, r.Right + 7 * density, r.Bottom + 7 * density, shadow);
    }

    private void DrawCoverBook(Canvas canvas, PlacedItem item)
    {
        DrawContactShadow(canvas, item.Rect);
        var rect = ToRectF(item.Rect);

        // The book's top page-block (fore-edge pages seen slightly from above), just above the cover, so a
        // flat cover reads as a bound book with real thickness. Deep enough, and lined enough, to read as
        // a stack of individual pages rather than a second flat cover behind the first.
        var pageDepth = 9 * density;
        var pageLeft = rect.Left + 2 * density;
        var pageRight = rect.Right - 1 * density;
        using (var pages = new Paint { AntiAlias = true })
        {
            pages.SetShader(Linear(0, rect.Top - pageDepth, 0, rect.Top,
                PaperTheme.PaperBright, WithAlpha(PaperTheme.PaperDeep, 235)));
            canvas.DrawRect(pageLeft, rect.Top - pageDepth, pageRight, rect.Top, pages);
        }
        using (var pageLine = new Paint { AntiAlias = true, Color = WithAlpha(PaperTheme.WalnutDeep, 60), StrokeWidth = 1f * density })
        {
            const int lineCount = 3;
            for (var i = 1; i <= lineCount; i++)
            {
                var y = rect.Top - pageDepth * i / (lineCount + 1);
                canvas.DrawLine(pageLeft, y, pageRight, y, pageLine);
            }
        }

        // Every home book is the ex-libris bookplate (the approved Post mockup): the app's identity cloth
        // fills the plate, its illustration fills the window, the title sits on the cloth.
        DrawBookplateCover(canvas, item, rect);

        // A gentle form gradient (lit upper-left, shaded lower-right) for roundness, a darker seam down the
        // left edge (the spine hinge), then a thin keyline — the cues that make a bound book read as 3-D.
        using (var form = new Paint { AntiAlias = true })
        {
            form.SetShader(Linear(rect.Left, rect.Top, rect.Right, rect.Bottom,
                WithAlpha(PaperTheme.PaperBright, 26), WithAlpha(PaperTheme.WalnutDeep, 42)));
            canvas.DrawRect(rect, form);
        }
        using (var spine = new Paint { AntiAlias = true })
        {
            // Widened and darkened from a thin seam to a visible spine face — a cover this narrow
            // read as two flat rects with a gap rather than a bound book with any real thickness.
            spine.SetShader(Linear(rect.Left, 0, rect.Left + 9 * density, 0,
                WithAlpha(PaperTheme.WalnutDeep, 120), WithAlpha(PaperTheme.WalnutDeep, 0)));
            canvas.DrawRect(rect.Left, rect.Top, rect.Left + 9 * density, rect.Bottom, spine);
        }
        using (var edge = new Paint { AntiAlias = true, Color = WithAlpha(PaperTheme.PaperDeep, 200), StrokeWidth = 1.5f * density })
        {
            edge.SetStyle(Paint.Style.Stroke);
            canvas.DrawRect(rect, edge);
        }
    }

    private static readonly Paint ImageFill = new(PaintFlags.AntiAlias | PaintFlags.FilterBitmap);

    // The ex-libris bookplate cover, matching the approved Post mockup (artifact 759ca17e): the app's
    // IDENTITY CLOTH fills the whole plate; a fine light rule + mitred-bracket corners frame it; the
    // ILLUSTRATION fills a near-square window (its bespoke painting, or the launcher icon as a fallback);
    // and the title sits on the cloth below. Proportions are the mockup's (window at ~13.75% / 14.5%,
    // 72.5% wide, square). Every home book uses this, so the six read as one set.
    private void DrawBookplateCover(Canvas canvas, PlacedItem item, RectF rect)
    {
        var cloth = new Color(art.Cloth(item.Key));

        // Rule, flourishes, keyline and title share one ink. Paper reads on every dark
        // binding and vanishes on a light one, so the cloth decides (DESIGN.md §12 —
        // Score's cream linen inverts its marks to ink for exactly this reason).
        var inverted = art.MarksInvertToInk(item.Key);
        var marks = inverted ? PaperTheme.Ink : PaperTheme.Paper;

        // 1. Binding cloth fills the whole plate (a hair of vertical grade for depth).
        using (var fill = new Paint { AntiAlias = true })
        {
            fill.SetShader(Linear(0, rect.Top, 0, rect.Bottom, cloth, Darken(cloth, 0.86f)));
            canvas.DrawRect(rect, fill);
        }

        // 2. Fine light rule inset ~4.7%, then mitred-bracket corners.
        using (var rule = new Paint { AntiAlias = true, Color = WithAlpha(marks, 180), StrokeWidth = 1.3f * density })
        {
            rule.SetStyle(Paint.Style.Stroke);
            canvas.DrawRect(Inset(rect, rect.Width() * 0.047f), rule);
        }
        DrawMitredBrackets(canvas, Inset(rect, rect.Width() * 0.072f), marks);

        // 3. Illustration window (near-square), the painting or the icon filling it, keyline-framed.
        var winLeft = rect.Left + rect.Width() * 0.1375f;
        var winTop = rect.Top + rect.Width() * 0.145f;
        var winSide = rect.Width() * 0.725f;
        var window = new RectF(winLeft, winTop, winLeft + winSide, winTop + winSide);
        canvas.Save();
        canvas.ClipRect(window);
        var illustration = art.Cover(item.Key);
        if (illustration is not null)
        {
            canvas.DrawBitmap(illustration, SourceCropFor(illustration, window), window, ImageFill);
        }
        else
        {
            // No bespoke painting yet (the heads await their Gemini illustration): fill the window with the
            // identity cloth so it reads as one object, not a white box, and lay the launcher icon large
            // on top as the interim art.
            using (var bg = new Paint { AntiAlias = true })
            {
                bg.SetShader(Linear(window.Left, window.Top, window.Right, window.Bottom, cloth, Darken(cloth, 0.88f)));
                canvas.DrawRect(window, bg);
            }
            var icon = art.Icon(item.Key);
            if (icon is not null)
            {
                var s = winSide * 0.92f;
                var ix = window.CenterX() - s / 2;
                var iy = window.CenterY() - s / 2;
                icon.SetBounds((int)ix, (int)iy, (int)(ix + s), (int)(iy + s));
                icon.Draw(canvas);
            }
        }
        canvas.Restore();
        using (var keyline = new Paint { AntiAlias = true, Color = WithAlpha(marks, 235), StrokeWidth = 1.2f * density })
        {
            keyline.SetStyle(Paint.Style.Stroke);
            canvas.DrawRect(window, keyline);
        }

        // 4. Title on the cloth below the window — light ink with a soft dark halo so it reads on any cloth.
        DrawTitleOnCloth(canvas, art.Label(item.Key), marks, inverted,
            rect.Left + 6 * density, window.Bottom, rect.Right - 6 * density, rect.Bottom - 6 * density);
    }

    // Two nested right-angle brackets at each corner, drawn once and mirrored into all four (the mockup's
    // "mitred-bracket" motif), in the light cloth-rule ink.
    private void DrawMitredBrackets(Canvas canvas, RectF r, Color marks)
    {
        var leg = r.Width() * 0.13f;
        var step = 4 * density;
        void Bracket(float cx, float cy, float sx, float sy)
        {
            using var outer = new Paint { AntiAlias = true, Color = WithAlpha(marks, 235), StrokeWidth = 2.2f * density };
            outer.SetStyle(Paint.Style.Stroke); outer.StrokeCap = Paint.Cap.Square;
            canvas.DrawLine(cx, cy + sy * leg, cx, cy, outer);
            canvas.DrawLine(cx, cy, cx + sx * leg, cy, outer);
            using var inner = new Paint { AntiAlias = true, Color = WithAlpha(marks, 140), StrokeWidth = 1.2f * density };
            inner.SetStyle(Paint.Style.Stroke); inner.StrokeCap = Paint.Cap.Square;
            canvas.DrawLine(cx + sx * step, cy + sy * (leg * 0.6f + step), cx + sx * step, cy + sy * step, inner);
            canvas.DrawLine(cx + sx * step, cy + sy * step, cx + sx * (leg * 0.6f + step), cy + sy * step, inner);
        }
        Bracket(r.Left, r.Top, 1, 1);
        Bracket(r.Right, r.Top, -1, 1);
        Bracket(r.Left, r.Bottom, 1, -1);
        Bracket(r.Right, r.Bottom, -1, -1);
    }

    private void DrawTitleOnCloth(
        Canvas canvas, string label, Color marks, bool inverted,
        float left, float top, float right, float bottom)
    {
        using var text = new Paint(PaintFlags.AntiAlias) { Color = WithAlpha(marks, 245), TextAlign = Paint.Align.Center };
        text.SetTypeface(PaperTheme.SerifSemibold(Context!));
        text.TextSize = Math.Min((bottom - top) * 0.40f, DesignTokens.TypeSp.Label * density);
        // The halo is the opposite of the lettering, so it lifts the title off the cloth
        // either way round rather than smudging ink into ink.
        text.SetShadowLayer(2f * density, 0, 0.5f * density,
            WithAlpha(inverted ? PaperTheme.Paper : PaperTheme.Ink, 160));
        var trimmed = Ellipsize(label, text, left, right);
        canvas.DrawText(trimmed, (left + right) / 2, (top + bottom) / 2 + text.TextSize / 3f, text);
    }

    // Center-crop the source sub-rect whose aspect matches the window, so the art fills it without distortion.
    private static Rect SourceCropFor(Bitmap art, RectF window)
    {
        float bw = art.Width, bh = art.Height;
        var aspect = window.Width() / window.Height();
        var cropW = bw;
        var cropH = bw / aspect;
        if (cropH > bh) { cropH = bh; cropW = bh * aspect; }
        var left = (bw - cropW) / 2f;
        var top = (bh - cropH) / 2f;
        return new Rect((int)left, (int)top, (int)(left + cropW), (int)(top + cropH));
    }

    private static RectF Inset(RectF r, float d) => new(r.Left + d, r.Top + d, r.Right - d, r.Bottom - d);

    private static Color Darken(Color c, float factor) =>
        new((byte)(c.R * factor), (byte)(c.G * factor), (byte)(c.B * factor), c.A);

    private void DrawSpineBook(Canvas canvas, PlacedItem item)
    {
        DrawContactShadow(canvas, item.Rect);
        var rect = ToRectF(item.Rect);
        using var cloth = new Paint { AntiAlias = true, Color = new Color(art.Cloth(item.Key)) };
        canvas.DrawRect(rect, cloth);
        // A soft highlight up the left edge (rounded book back).
        using var sheen = new Paint { AntiAlias = true };
        sheen.SetShader(Linear(rect.Left, 0, rect.Right, 0,
            WithAlpha(PaperTheme.PaperBright, 40), WithAlpha(PaperTheme.WalnutDeep, 60)));
        canvas.DrawRect(rect, sheen);

        // The square real-color app icon near the base.
        var icon = art.Icon(item.Key);
        var s = Math.Min(rect.Width() * 0.82f, 26 * density);
        var ix = rect.CenterX() - s / 2;
        var iy = rect.Bottom - s - 6 * density;
        if (icon is not null)
        {
            icon.SetBounds((int)ix, (int)iy, (int)(ix + s), (int)(iy + s));
            icon.Draw(canvas);
        }

        // Vertical serif title above the icon, reading top-to-bottom.
        DrawVerticalTitle(canvas, art.Label(item.Key), rect, iy - 6 * density, art.SpineTakesInk(item.Key));
    }

    // The title is written in whichever of ink or paper-white reads better on the cloth (owner's approval, W9 mock-up
    // item 6; report 10 §14): paper-white on the warm cloth was 3.17:1.
    private void DrawVerticalTitle(Canvas canvas, string label, RectF spine, float bottomLimit, bool inInk)
    {
        using var text = new Paint(PaintFlags.AntiAlias)
        {
            Color = inInk ? PaperTheme.Ink : PaperTheme.PaperBright,
            TextSize = Math.Min(spine.Width() * 0.64f, DesignTokens.TypeSp.Label * density),
            TextAlign = Paint.Align.Left,
        };
        text.SetTypeface(PaperTheme.SerifSemibold(Context!));
        // A dark halo so the serif title stays legible over ANY cloth colour (the old cream-on-light
        // spines read as blank — "no text visible").
        // Pass the Color struct directly — never Color.ToArgb(). The int overload-resolves to
        // SetShadowLayer(float,float,float,long), where the value is read as a wide-gamut ColorLong
        // and Android rejects the non-RGB colorspace ("colorSpace must be an RGB color space").
        text.SetShadowLayer(2.4f * density, 0, 0, inInk ? PaperTheme.PaperBright : PaperTheme.WalnutDeep);

        var top = spine.Top + 8 * density;
        var trimmed = Ellipsize(label, text, 0, bottomLimit - top);

        canvas.Save();
        // Translate to the spine's top-centre, rotate 90° CW: a left-aligned string then runs DOWN the
        // spine, its baseline offset centring it across the spine's width.
        canvas.Translate(spine.CenterX(), top);
        canvas.Rotate(90);
        canvas.DrawText(trimmed, 0, text.TextSize / 3f, text);
        canvas.Restore();
    }

    private void DrawBookend(Canvas canvas, LayoutRect rect, string? glyph)
    {
        var r = ToRectF(rect);
        // A real bookend, not a book: a thin upright wall flush against the first book, nearly the
        // books' own height because it actually has to hold them up, and — standing separately on
        // the shelf beside it, nothing drawn behind it — the shelf's glyph as a solid bronze statue.
        // A soft contact shadow under the whole footprint grounds both pieces on the shelf.
        DrawContactShadow(canvas, rect);

        var wallHeight = r.Height() * metrics.BookendWallHeightRatio;
        var wall = new RectF(r.Right - metrics.BookendWallWidth, r.Bottom - wallHeight, r.Right, r.Bottom);
        BookendGlyphPainter.DrawWall(canvas, wall);

        var statueHeight = r.Height() * metrics.BookendStatueHeightRatio;
        var statue = new RectF(r.Left, r.Bottom - statueHeight, wall.Left, r.Bottom);
        BookendGlyphPainter.DrawStatue(canvas, Context!, statue, glyph);
    }

    // ---- Live layer (clock hands + bookmark tabs) ----

    private void DrawLiveLayer(Canvas canvas)
    {
        foreach (var shelf in layout.Shelves)
        {
            foreach (var item in shelf.Items)
            {
                if (item.Face == ShelfFace.Clock)
                {
                    DrawMantelClock(canvas, item.Rect);
                }
                else if (art.HasNotification(item.Key))
                {
                    DrawBookmark(canvas, item.Rect, item.Key);
                }
            }
        }
    }

    private void DrawMantelClock(Canvas canvas, LayoutRect rect)
    {
        var r = ToRectF(rect);
        // A cast shadow under the mantel body so the clock stands ON the shelf.
        DrawContactShadow(canvas, rect);
        var faceR = r.Width() * 0.36f;
        var cx = r.CenterX();
        var cy = r.Top + faceR + 10 * density;

        // Watercolor bloom behind the face.
        using var bloom = new Paint { AntiAlias = true };
        bloom.SetShader(Radial(cx, cy, faceR * 1.5f,
            WithAlpha(PaperTheme.FlyleafWarm, 90), WithAlpha(PaperTheme.FlyleafWarm, 0)));
        canvas.DrawCircle(cx, cy, faceR * 1.5f, bloom);

        // Mantel body + little legs.
        using var body = new Paint { AntiAlias = true, Color = PaperTheme.Walnut };
        var bodyTop = r.Top + 4 * density;
        var bodyBottom = r.Bottom - 8 * density;
        canvas.DrawRoundRect(r.Left + r.Width() * 0.16f, bodyTop, r.Right - r.Width() * 0.16f, bodyBottom, 6 * density, 6 * density, body);
        using var legs = new Paint { AntiAlias = true, Color = PaperTheme.WalnutDeep };
        var legW = 6 * density;
        canvas.DrawRect(r.Left + r.Width() * 0.22f, bodyBottom, r.Left + r.Width() * 0.22f + legW, r.Bottom, legs);
        canvas.DrawRect(r.Right - r.Width() * 0.22f - legW, bodyBottom, r.Right - r.Width() * 0.22f, r.Bottom, legs);

        // Face.
        using var faceFill = new Paint { AntiAlias = true, Color = PaperTheme.Paper };
        canvas.DrawCircle(cx, cy, faceR, faceFill);
        using var ring = new Paint { AntiAlias = true, Color = PaperTheme.Ink, StrokeWidth = 2 * density };
        ring.SetStyle(Paint.Style.Stroke);
        canvas.DrawCircle(cx, cy, faceR, ring);
        // Dot markers.
        using var dot = new Paint { AntiAlias = true, Color = PaperTheme.Ink };
        for (var i = 0; i < 12; i++)
        {
            var a = i * 30 * Math.PI / 180.0;
            canvas.DrawCircle(cx + (float)Math.Sin(a) * faceR * 0.82f, cy - (float)Math.Cos(a) * faceR * 0.82f, 1.6f * density, dot);
        }
        // Hands (live).
        var (hourDeg, minuteDeg) = ClockAngles.FromTime(time);
        using var hour = new Paint { AntiAlias = true, Color = PaperTheme.FlyleafMark, StrokeWidth = 3 * density, StrokeCap = Paint.Cap.Round };
        using var minute = new Paint { AntiAlias = true, Color = PaperTheme.Ink, StrokeWidth = 2 * density, StrokeCap = Paint.Cap.Round };
        DrawHand(canvas, cx, cy, hourDeg, faceR * 0.52f, hour);
        DrawHand(canvas, cx, cy, minuteDeg, faceR * 0.78f, minute);
        canvas.DrawCircle(cx, cy, 2.4f * density, dot);
    }

    private static void DrawHand(Canvas canvas, float cx, float cy, float degrees, float length, Paint paint)
    {
        var rad = (degrees - 90f) * Math.PI / 180.0;
        canvas.DrawLine(cx, cy, cx + (float)Math.Cos(rad) * length, cy + (float)Math.Sin(rad) * length, paint);
    }

    private void DrawBookmark(Canvas canvas, LayoutRect rect, string key)
    {
        var r = ToRectF(rect);
        var w = 10 * density;
        // Anchored to the spine edge (the book's left edge, per DrawCoverBook's spine hinge and
        // DrawSpineBook's rounded-back highlight — both treat left as the spine) rather than the
        // right/fore-edge, so the tab reads as a bookmark sticking out of the book's binding.
        var x = r.Left + 6 * density;
        var top = r.Top - 12 * density;
        // Color-coded by notification priority/type (a Paper & Ink role hue, DESIGN.md §9) rather
        // than the book's own cloth: a cloth-colored tab can nearly vanish against a same-toned
        // spine, where a priority hue reads at a glance and says something about the notification
        // itself, not just which app it came from.
        using var ribbon = new Paint { AntiAlias = true, Color = new Color(art.NotificationHue(key)) };
        using var path = new Android.Graphics.Path();
        path.MoveTo(x, top);
        path.LineTo(x + w, top);
        path.LineTo(x + w, r.Top + 8 * density);
        path.LineTo(x + w / 2, r.Top + 3 * density); // notched tail
        path.LineTo(x, r.Top + 8 * density);
        path.Close();
        canvas.DrawPath(path, ribbon);
    }

    // ---- Text helpers ----

    private void DrawFittedLabel(Canvas canvas, string label, float left, float top, float right, float bottom)
    {
        using var text = new Paint(PaintFlags.AntiAlias) { Color = PaperTheme.Ink, TextAlign = Paint.Align.Center };
        text.SetTypeface(PaperTheme.SerifRegular(Context!));
        text.TextSize = Math.Min((bottom - top) * 0.5f, DesignTokens.TypeSp.Label * density);
        var trimmed = Ellipsize(label, text, left, right);
        canvas.DrawText(trimmed, (left + right) / 2, (top + bottom) / 2 + text.TextSize / 3f, text);
    }

    private static string Ellipsize(string label, Paint paint, float start, float end)
    {
        var max = end - start;
        if (paint.MeasureText(label) <= max)
        {
            return label;
        }
        var trimmed = label;
        while (trimmed.Length > 1 && paint.MeasureText(trimmed + "…") > max)
        {
            trimmed = trimmed[..^1];
        }
        return trimmed + "…";
    }

    // ---- Hit testing ----

    /// <summary>A book is a control the tap watch cannot see by its flags (it is painted, not a view).</summary>
    public bool HasControlAt(float x, float y) => HasControlAt(x, y, longPress: false);

    public bool HasControlAt(float x, float y, bool longPress) =>
        HitNode(x, y) is { } node && ShelfAccess.Answers(node.Kind, longPress);

    // A touch goes to the book whose widened box it lands in; between two slim spines, the nearer (ShelfAccess).
    private PlacedItem? HitTest(float x, float y) =>
        HitNode(x, y) is { } node ? ItemFor(node) : null;

    private ShelfNode? HitNode(float x, float y) => ShelfAccess.At(nodes, x, y);

    private PlacedItem? ItemFor(ShelfNode node)
    {
        foreach (var shelf in layout.Shelves)
        {
            foreach (var item in shelf.Items)
            {
                if (item.Key == node.Key && item.Rect == node.Drawn)
                {
                    return item;
                }
            }
        }
        return null;
    }

    // ---- Metrics / small helpers ----

    private static ShelfMetrics PxMetrics(float d)
    {
        var m = ShelfMetrics.Default;
        return m with
        {
            SidePadding = m.SidePadding * d,
            ShelfGap = m.ShelfGap * d,
            ItemGap = m.ItemGap * d,
            HomeCoverGap = m.HomeCoverGap * d,
            LedgeThickness = m.LedgeThickness * d,
            CoverWidth = m.CoverWidth * d,
            SpineHeight = m.SpineHeight * d,
            ClockSize = m.ClockSize * d,
            BookendWallWidth = m.BookendWallWidth * d,
            BookendStatueWidth = m.BookendStatueWidth * d,
            SpineWidths = m.SpineWidths.ToDictionary(kv => kv.Key, kv => kv.Value * d),
        };
    }

    private static RectF ToRectF(LayoutRect r) => new(r.Left, r.Top, r.Right, r.Bottom);

    private static Color WithAlpha(Color color, int alpha) => new(color.R, color.G, color.B, (byte)alpha);

    // Pass Color structs directly so overload resolution binds the (Color, Color, TileMode) ctor.
    // Color has no implicit int conversion, only the reverse (Color -> int), so an int/int call
    // site here resolves to the (long, long, TileMode) wide-gamut ctor instead: a plain ARGB int
    // widened to long isn't a valid Color.pack() long, and the native side throws trying to read
    // a bogus embedded ColorSpace id out of it (IllegalArgumentException: Invalid ID: <n>).
    private static LinearGradient Linear(float x0, float y0, float x1, float y1, Color c0, Color c1) =>
        new(x0, y0, x1, y1, c0, c1, Shader.TileMode.Clamp!);

    private static RadialGradient Radial(float cx, float cy, float radius, Color c0, Color c1) =>
        new(cx, cy, radius, c0, c1, Shader.TileMode.Clamp!);

    // ---- Accessibility (audit W9.2) ----

    /// <summary>The words TalkBack reads for a node: a book's title and its bookmark, the time, a shelf's name.</summary>
    private string Words(ShelfNode node) => node.Kind switch
    {
        ShelfNodeKind.Clock => ShelfAccess.ClockText(time),
        ShelfNodeKind.Heading => $"{node.Key} shelf",
        _ => ShelfAccess.BookText(art.Label(node.Key), art.HasNotification(node.Key) ? art.NotificationRole(node.Key) : null),
    };

    public override AccessibilityNodeProvider? AccessibilityNodeProvider => provider;

    // Touch exploration sends hover events: the node under the finger is the one read.
    protected override bool DispatchHoverEvent(MotionEvent? e)
    {
        if (e is null || Context!.GetSystemService(Context.AccessibilityService) is not AccessibilityManager { IsTouchExplorationEnabled: true })
        {
            return base.DispatchHoverEvent(e);
        }

        switch (e.Action)
        {
            case MotionEventActions.HoverEnter:
            case MotionEventActions.HoverMove:
                var node = nodes.FirstOrDefault(candidate => Contains(candidate.Touch, e.GetX(), e.GetY()));
                HoverOver(node?.Id ?? AccessibilityNodeProvider.HostViewId);
                return node is not null;
            case MotionEventActions.HoverExit:
                HoverOver(AccessibilityNodeProvider.HostViewId);
                return true;
            default:
                return base.DispatchHoverEvent(e);
        }
    }

    private void HoverOver(int id)
    {
        if (id == hoveredNode)
        {
            return;
        }

        var previous = hoveredNode;
        hoveredNode = id;
        Send(id, EventTypes.ViewHoverEnter);
        Send(previous, EventTypes.ViewHoverExit);
    }

    private void Send(int id, EventTypes type)
    {
        if (id < 0 || id >= nodes.Count || Parent is null)
        {
            return;
        }

        var report = new AccessibilityEvent { EventType = type };
        report.PackageName = Context!.PackageName;
        report.ClassName = ClassFor(nodes[id]);
        report.SetSource(this, id);
        report.Text!.Add(new Java.Lang.String(Words(nodes[id])));
        Parent.RequestSendAccessibilityEvent(this, report);
    }

    private static string ClassFor(ShelfNode node) =>
        node.Kind == ShelfNodeKind.Heading ? "android.widget.TextView" : "android.widget.Button";

    private static bool Contains(LayoutRect rect, float x, float y) =>
        x >= rect.Left && x < rect.Right && y >= rect.Top && y <= rect.Bottom;

    private bool Act(int id, global::Android.Views.Accessibility.Action action)
    {
        if (id < 0 || id >= nodes.Count)
        {
            return false;
        }

        var node = nodes[id];
        switch (action)
        {
            case global::Android.Views.Accessibility.Action.AccessibilityFocus:
                if (focusedNode == id)
                {
                    return false;
                }
                Send(focusedNode, EventTypes.ViewAccessibilityFocusCleared);
                focusedNode = id;
                // Moving through the shelf scrolls the book into view.
                RequestRectangleOnScreen(new Rect((int)node.Touch.Left, (int)node.Touch.Top, (int)node.Touch.Right, (int)node.Touch.Bottom));
                Send(id, EventTypes.ViewAccessibilityFocused);
                return true;
            case global::Android.Views.Accessibility.Action.ClearAccessibilityFocus:
                if (focusedNode != id)
                {
                    return false;
                }
                focusedNode = AccessibilityNodeProvider.HostViewId;
                Send(id, EventTypes.ViewAccessibilityFocusCleared);
                return true;
            case global::Android.Views.Accessibility.Action.Click when node.Kind == ShelfNodeKind.Book:
                if (ItemFor(node) is { } opened)
                {
                    ItemTapped?.Invoke(opened);
                }
                Send(id, EventTypes.ViewClicked);
                return true;
            case global::Android.Views.Accessibility.Action.LongClick when node.Kind != ShelfNodeKind.Heading:
                if (ItemFor(node) is { } held)
                {
                    ItemLongPressed?.Invoke(held);
                }
                Send(id, EventTypes.ViewLongClicked);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// The shelf's virtual children for TalkBack and Switch Access: a node per book (open; a named long-press for its
    /// actions), the clock (its time; a long press opens Settings), and each named bookend as a heading. Written
    /// against the platform's provider rather than AndroidX's ExploreByTouchHelper, which would add a package.
    /// </summary>
    private sealed class ShelfNodes(BookshelfView view) : AccessibilityNodeProvider
    {
        public override AccessibilityNodeInfo? CreateAccessibilityNodeInfo(int virtualViewId)
        {
            if (virtualViewId == HostViewId)
            {
                var host = new AccessibilityNodeInfo(view);
                view.OnInitializeAccessibilityNodeInfo(host);
                foreach (var child in view.nodes)
                {
                    host.AddChild(view, child.Id);
                }
                return host;
            }

            if (virtualViewId < 0 || virtualViewId >= view.nodes.Count)
            {
                return null;
            }

            var node = view.nodes[virtualViewId];
            var info = new AccessibilityNodeInfo(view, node.Id);
            info.SetParent(view);
            info.PackageName = view.Context!.PackageName;
            info.ClassName = ClassFor(node);
            info.ContentDescription = view.Words(node);
            info.Enabled = true;
            info.Focusable = true;

            var local = new Rect((int)node.Touch.Left, (int)node.Touch.Top, (int)node.Touch.Right, (int)node.Touch.Bottom);
            var visible = new Rect();
            view.GetLocalVisibleRect(visible);
            info.VisibleToUser = Rect.Intersects(local, visible);
#pragma warning disable CA1422 // the parent bounds are still read by older services
            info.SetBoundsInParent(local);
#pragma warning restore CA1422
            var origin = new int[2];
            view.GetLocationOnScreen(origin);
            info.SetBoundsInScreen(new Rect(local.Left + origin[0], local.Top + origin[1], local.Right + origin[0], local.Bottom + origin[1]));

            if (node.Kind == ShelfNodeKind.Heading)
            {
                info.Heading = true;
            }
            else
            {
                info.LongClickable = true;
                var held = node.Kind == ShelfNodeKind.Clock ? "Open settings" : $"Actions for {view.art.Label(node.Key)}";
                info.AddAction(new AccessibilityNodeInfo.AccessibilityAction((int)global::Android.Views.Accessibility.Action.LongClick, held));
            }

            if (node.Kind == ShelfNodeKind.Book)
            {
                info.Clickable = true;
                info.AddAction(new AccessibilityNodeInfo.AccessibilityAction((int)global::Android.Views.Accessibility.Action.Click, "Open"));
            }

            var focused = view.focusedNode == node.Id;
            info.AccessibilityFocused = focused;
            info.AddAction(focused
                ? AccessibilityNodeInfo.AccessibilityAction.ActionClearAccessibilityFocus
                : AccessibilityNodeInfo.AccessibilityAction.ActionAccessibilityFocus);
            return info;
        }

        public override bool PerformAction(int virtualViewId, global::Android.Views.Accessibility.Action action, global::Android.OS.Bundle? arguments) =>
            virtualViewId == HostViewId
                ? view.PerformAccessibilityAction(action, arguments)
                : view.Act(virtualViewId, action);
    }

    private sealed class TapListener(BookshelfView view) : GestureDetector.SimpleOnGestureListener
    {
        public override bool OnSingleTapUp(MotionEvent e)
        {
            if (view.HitTest(e.GetX(), e.GetY()) is { } item)
            {
                view.ItemTapped?.Invoke(item);
                return true;
            }
            return false;
        }

        public override void OnLongPress(MotionEvent e)
        {
            if (view.HitTest(e.GetX(), e.GetY()) is { } item)
            {
                view.ItemLongPressed?.Invoke(item);
            }
        }
    }
}
