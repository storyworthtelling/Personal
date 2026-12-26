using Index.Android.Pages;
using Index.Domain.Model;
using Index.Domain.Spending;
using Microsoft.Maui.Graphics.Platform;
using Microsoft.Maui.Platform;
using Storyworthtelling.Maui;
using Storyworthtelling.Materials.Android;
using AndroidCanvas = Android.Graphics.Canvas;
using AndroidPaint = Android.Graphics.Paint;

namespace Index.Android.Views;

/// <summary>
/// A bar a month in Budget's ochre pencil (boards 1 to 3 and 6): the picked month in the full colour with its total over
/// it, a month nobody measured a dashed empty outline, never a zero. A line across last month's bar says where it stood
/// by today; a dashed line across them all is a usual month. A tap picks a month that has something to show.
/// </summary>
public sealed class SpendingBarsChart : GraphicsView
{
    private readonly Painter painter;

    /// <param name="previousByNow">Where the bar before the picked one stood by this day.</param>
    /// <param name="shortLabels">One letter a month, for a year of them.</param>
    public SpendingBarsChart(
        IReadOnlyList<SpendingBar> bars, string pickedYearMonth, decimal? previousByNow = null, decimal? usual = null,
        bool shortLabels = false)
    {
        painter = new Painter(bars, pickedYearMonth, previousByNow, usual, shortLabels);
        Drawable = painter;
        HeightRequest = shortLabels ? 144 : 168;
        SemanticProperties.SetDescription(this, SpendingWords.ChartSummary(bars));

        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, e) =>
        {
            if (e.GetPosition(this) is { } point && ChartHit.AtBar((float)point.X, (float)Width, bars.Count) is { } index
                && bars[index].Total is not null)
            {
                MonthPicked?.Invoke(bars[index].YearMonth);
            }
        };
        GestureRecognizers.Add(tap);
    }

    public event Action<string>? MonthPicked;

    private sealed class Painter(
        IReadOnlyList<SpendingBar> bars, string picked, decimal? previousByNow, decimal? usual, bool shortLabels) : IDrawable
    {
        private const float LabelBand = 24f;
        private const float EmptyHeight = 0.62f;
        private readonly AndroidPaint pale = new();
        private readonly AndroidPaint full = new();

        public void Draw(ICanvas canvas, RectF box)
        {
            var area = LedgerAreas.All[(int)LedgerArea.Budget];
            var fontSize = (float)PaperResources.Token<double>("LabelSize");
            var floor = box.Height - LabelBand;
            var room = floor - LabelBand; // the picked month's total is written over its bar
            var peak = (float)Math.Max(1m, Math.Max(bars.Max(b => b.Total ?? 0m), Math.Max(usual ?? 0m, previousByNow ?? 0m)));
            var cell = box.Width / bars.Count;
            var gap = shortLabels ? 5f : 8f;
            var pickedIndex = bars.ToList().FindIndex(b => b.YearMonth == picked);
            var ink = PaperResources.Colour("Ink");
            var soft = PaperResources.Colour("InkSoft");

            canvas.Antialias = true;
            canvas.FontSize = fontSize;
            for (var i = 0; i < bars.Count; i++)
            {
                var left = i * cell + gap / 2;
                var width = cell - gap;
                var isPicked = i == pickedIndex;

                if (bars[i].Total is { } total)
                {
                    var height = Math.Max(0f, (float)total) / peak * room; // a month of refunds has no bar, not one upside down
                    var hue = isPicked ? area.Hue : area.Cloth;
                    if (canvas is PlatformCanvas { Canvas: AndroidCanvas native })
                    {
                        var pencil = MaterialPainters.Pencil(isPicked ? full : pale, hue.ToPlatform(), 1f);
                        pencil.SetStyle(AndroidPaint.Style.Fill);
                        native.DrawRect(left, floor - height, left + width, floor, pencil);
                    }
                    canvas.StrokeColor = area.Hue.WithAlpha(isPicked ? 1f : 0.5f);
                    canvas.StrokeSize = 1.2f;
                    canvas.DrawRectangle(left, floor - height, width, height);

                    if (isPicked)
                    {
                        // Wider than its bar, and kept on the page at either edge.
                        const float Reach = 88f;
                        var words = Math.Clamp(left + width / 2 - Reach / 2, 0f, Math.Max(0f, box.Width - Reach));
                        var align = words <= 0f ? HorizontalAlignment.Left : words >= box.Width - Reach ? HorizontalAlignment.Right : HorizontalAlignment.Center;
                        canvas.FontColor = ink;
                        canvas.DrawString(PlanMoney.Whole(total), words, floor - height - LabelBand, Reach, LabelBand - 2, align, VerticalAlignment.Bottom);
                    }
                }
                else
                {
                    canvas.StrokeColor = PaperResources.Colour("InkMuted");
                    canvas.StrokeSize = 1.2f;
                    canvas.StrokeDashPattern = [3f, 3f];
                    canvas.DrawRectangle(left, floor - room * EmptyHeight, width, room * EmptyHeight);
                    canvas.StrokeDashPattern = null;
                }

                if (i == pickedIndex - 1 && previousByNow is { } byNow)
                {
                    var y = floor - Math.Max(0f, (float)byNow) / peak * room;
                    canvas.StrokeColor = ink;
                    canvas.StrokeSize = 2f;
                    canvas.DrawLine(left - 3, y, left + width + 3, y);
                }

                var month = BudgetPeriod.DisplayMonthName(bars[i].YearMonth);
                canvas.FontColor = isPicked ? ink : soft;
                canvas.DrawString(month[..(shortLabels ? 1 : 3)], i * cell, floor + 2, cell, LabelBand - 2, HorizontalAlignment.Center, VerticalAlignment.Center);
            }

            canvas.StrokeColor = ink;
            canvas.StrokeSize = 1.2f;
            canvas.DrawLine(0, floor, box.Width, floor);

            if (usual is { } line)
            {
                var y = floor - (float)line / peak * room;
                canvas.StrokeSize = 1.5f;
                canvas.StrokeDashPattern = [4f, 3f];
                canvas.DrawLine(0, y, box.Width, y);
                canvas.StrokeDashPattern = null;
            }
        }
    }
}

/// <summary>Two thin pencil bars, one over the other: a category this month and the month it is set against.</summary>
public sealed class SpendingPairBar : GraphicsView
{
    public SpendingPairBar(double now, double? before)
    {
        Drawable = new Painter((float)now, (float?)before);
        HeightRequest = 16;
        VerticalOptions = LayoutOptions.Center;
        InputTransparent = true; // a tap belongs to the row it is in
        AutomationProperties.SetIsInAccessibleTree(this, false); // the words beside it say the same
    }

    private sealed class Painter(float now, float? before) : IDrawable
    {
        private readonly AndroidPaint nowPaint = new();
        private readonly AndroidPaint beforePaint = new();

        public void Draw(ICanvas canvas, RectF box)
        {
            if (canvas is not PlatformCanvas { Canvas: AndroidCanvas native })
            {
                return;
            }
            var area = LedgerAreas.All[(int)LedgerArea.Budget];
            Bar(native, nowPaint, area.Hue, now, 1f, box);
            if (before is { } earlier)
            {
                Bar(native, beforePaint, area.Cloth, earlier, 9f, box);
            }
        }

        private static void Bar(AndroidCanvas canvas, AndroidPaint paint, Color hue, float share, float top, RectF box)
        {
            MaterialPainters.Pencil(paint, hue.ToPlatform(), 1f).SetStyle(AndroidPaint.Style.Fill);
            canvas.DrawRect(0, top, Math.Clamp(share, 0f, 1f) * box.Width, top + 6f, paint);
        }
    }
}
