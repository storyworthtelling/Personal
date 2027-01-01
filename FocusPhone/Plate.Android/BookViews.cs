using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using Codex.Domain.Books;
using Codex.Domain.Design;
using Codex.Domain.Plate;
using Codex.Ui;

namespace Plate;

/// <summary>Places on a page, drawn round in red grease pencil over its picture.</summary>
internal sealed class PageOutlineView : View
{
    private const float LineDp = 3.2f;

    private readonly Paint paint = new();
    private IReadOnlyList<IReadOnlyList<Spot>> pages = [];

    public PageOutlineView(Context context) : base(context) => ImportantForAccessibility = ImportantForAccessibility.No;

    /// <param name="found">Each place's edge, as shares of the picture's width and height.</param>
    public void Show(IReadOnlyList<IReadOnlyList<Spot>> found)
    {
        pages = found;
        Invalidate();
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        var density = Context!.Resources!.DisplayMetrics!.Density;
        var strokes = pages.Where(page => page.Count > 2).Select(page => new CrayonStroke(
            [.. page.Append(page[0]).Select(spot => new DrawPoint((float)(spot.X * Width / density), (float)(spot.Y * Height / density)))], LineDp, 1f)).ToList();
        CrayonInk.Strokes(canvas, strokes, PaperTheme.ProblemMark, density, paint);
    }
}

/// <summary>How far through a book the pages have come: a pencil line, gone over as far as it has got.</summary>
internal sealed class BookProgressView : View
{
    private readonly Paint paint = new();
    private readonly float share;
    private readonly Color hue;

    public BookProgressView(Context context, double share, Color hue) : base(context)
    {
        (this.share, this.hue) = ((float)Math.Clamp(share, 0, 1), hue);
        ImportantForAccessibility = ImportantForAccessibility.No;
        SetMinimumHeight(PaperTheme.Dp(context, DesignTokens.Space.X3));
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        var density = Context!.Resources!.DisplayMetrics!.Density;
        var (wide, middle) = (Width / density, Height / density / 2);
        CrayonInk.Strokes(canvas, [DarkroomDrawing.Rule(wide - 2, middle, 1.4f)], PaperTheme.InkMuted, density, paint);
        if (share > 0)
        {
            CrayonInk.Strokes(canvas, [DarkroomDrawing.Rule((wide - 2) * share, middle, 4f)], hue, density, paint);
        }
    }

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec) =>
        SetMeasuredDimension(MeasureSpec.GetSize(widthMeasureSpec), PaperTheme.Dp(Context!, DesignTokens.Space.X3));
}

/// <summary>
/// Every page of a book in its order, four to a row, with a dashed place for each one missing. Only the rows on the screen
/// are drawn, since a study Bible has two thousand pages.
/// </summary>
internal sealed class PageGridAdapter(Context context, string book, IReadOnlyList<PageCell> first, Action<PageCell> held) : BaseAdapter
{
    private IReadOnlyList<PageCell> cells = first;

    private const double PageShape = 1.45;

    private readonly Dictionary<string, Bitmap> pictures = [];

    /// <summary>More pages have come, or some have gone. The grid stays where it was scrolled to.</summary>
    public void Show(IReadOnlyList<PageCell> now)
    {
        cells = now;
        NotifyDataSetChanged();
    }

    public override int Count => cells.Count;

    public override Java.Lang.Object? GetItem(int position) => null;

    public override long GetItemId(int position) => position;

    public override View GetView(int position, View? convertView, ViewGroup? parent)
    {
        var cell = cells[position];
        var width = ((GridView)parent!).ColumnWidth;
        var frame = new FrameLayout(context) { ContentDescription = BookWords.Cell(cell) };
        frame.LayoutParameters = new AbsListView.LayoutParams(ViewGroup.LayoutParams.MatchParent, (int)(width * PageShape));
        frame.Background = PaperUi.Outline(context, cell.Page is null ? PaperTheme.Paper : PaperTheme.PaperBright,
            cell.Kind == PageCellKind.Taken ? PaperTheme.Hairline : PaperTheme.CautionMark, DesignTokens.Shape.RadiusInput, dashed: cell.Page is null);

        if (cell.Page is { } page)
        {
            var picture = new ImageView(context);
            picture.SetScaleType(ImageView.ScaleType.CenterCrop);
            if (Picture(page.Id) is { } small)
            {
                picture.SetImageBitmap(small);
            }
            var inset = PaperTheme.Dp(context, 2);
            frame.AddView(picture, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent)
            {
                LeftMargin = inset, TopMargin = inset, RightMargin = inset, BottomMargin = inset,
            });
            frame.LongClickable = true;
            frame.LongClick += (_, _) => held(cell);
            PaperUi.NameLongPress(frame, "Actions for this page");
        }

        if (cell.Number is { } number)
        {
            var slip = PaperUi.Label(context, number.ToString(System.Globalization.CultureInfo.InvariantCulture));
            slip.Background = PaperUi.Fill(context, PaperTheme.Paper, DesignTokens.Shape.RadiusInput);
            var pad = PaperTheme.Dp(context, DesignTokens.Space.X1);
            slip.SetPadding(pad, 0, pad, 0);
            frame.AddView(slip, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
            {
                Gravity = GravityFlags.Bottom | GravityFlags.Start, LeftMargin = pad, BottomMargin = pad,
            });
        }
        return frame;
    }

    // They are a few kilobytes each, so the ones already seen are kept, up to a few screens' worth.
    private Bitmap? Picture(string page)
    {
        const int Most = 80;
        if (!pictures.TryGetValue(page, out var picture))
        {
            picture = BitmapFactory.DecodeFile(BookStore.Small(book, page));
            if (picture is not null)
            {
                if (pictures.Count >= Most)
                {
                    pictures.Remove(pictures.Keys.First());
                }
                pictures[page] = picture;
            }
        }
        return picture;
    }
}
