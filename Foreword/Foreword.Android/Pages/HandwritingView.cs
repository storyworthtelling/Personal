using Foreword.Domain.Reading;
using Storyworthtelling.Maui;

namespace Foreword.Android.Pages;

/// <summary>A note's own strokes, drawn as large as the page has room for. A touch goes through it to its row.</summary>
internal sealed class HandwritingView : GraphicsView
{
    // The tablet's points against the phone's, and the most room a row has.
    private const float Largest = 2f;
    private const float Room = 230;

    public HandwritingView(IReadOnlyList<PenStroke> strokes, string about = "Handwritten note")
    {
        var points = strokes.SelectMany(stroke => stroke.Points).ToList();
        var edge = strokes.Max(stroke => stroke.Width) / 2 + 1;
        var (left, top) = (points.Min(point => point.X) - edge, points.Min(point => point.Y) - edge);
        var (wide, tall) = (points.Max(point => point.X) + edge - left, points.Max(point => point.Y) + edge - top);
        var scale = Math.Min(Largest, Room / wide);
        (WidthRequest, HeightRequest) = (wide * scale, tall * scale);
        HorizontalOptions = LayoutOptions.Start;
        Margin = new Thickness(0, DesignTokens.Space.X1);
        InputTransparent = true;
        SemanticProperties.SetDescription(this, about);
        Drawable = new Pen(strokes, left, top, scale);
    }

    private sealed class Pen(IReadOnlyList<PenStroke> strokes, float left, float top, float scale) : IDrawable
    {
        private const float HighlighterStrength = 0.4f;

        public void Draw(ICanvas canvas, RectF area)
        {
            canvas.StrokeLineCap = LineCap.Round;
            canvas.StrokeLineJoin = LineJoin.Round;
            foreach (var stroke in strokes)
            {
                var way = new PathF();
                for (var i = 0; i < stroke.Points.Count; i++)
                {
                    var (x, y) = ((stroke.Points[i].X - left) * scale, (stroke.Points[i].Y - top) * scale);
                    if (i == 0)
                    {
                        way.MoveTo(x, y);
                    }

                    // A dot is a line of no length with round ends.
                    if (i > 0 || stroke.Points.Count == 1)
                    {
                        way.LineTo(x, y);
                    }
                }

                canvas.StrokeColor = Color.FromUint(0xFF000000 | stroke.Color).WithAlpha(stroke.IsHighlighter ? HighlighterStrength : 1);
                canvas.StrokeSize = Math.Max(1, stroke.Width * scale);
                canvas.DrawPath(way);
            }
        }
    }
}
