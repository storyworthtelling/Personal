using Microsoft.Maui.Graphics;
using Storyworthtelling.Maui;
using Storyworthtelling.Paper;

namespace Folio.Android.Pages;

/// <summary>An outline on the desk: a manila folder with a tab, turned a little, its title on a paper label.</summary>
public static class OutlineFolder
{
    private const double Width = 118;
    private const double Height = 148;

    public static View Build(string title)
    {
        var label = DeskPaper.Card(new Label
        {
            Text = title,
            FontFamily = "SerifSemibold",
            FontSize = PaperResources.Token<double>("SecondarySize"),
            HorizontalTextAlignment = TextAlignment.Center,
            LineBreakMode = LineBreakMode.TailTruncation,
            MaxLines = 4,
        });
        label.Margin = new Thickness(DesignTokens.Space.X3, DesignTokens.Space.X6, DesignTokens.Space.X3, DesignTokens.Space.X3);
        label.Padding = new Thickness(DesignTokens.Space.X2);
        label.VerticalOptions = LayoutOptions.Center;

        return new Grid
        {
            WidthRequest = Width,
            HeightRequest = Height,
            Rotation = -2,
            Children =
            {
                new GraphicsView { Drawable = new FolderDrawable(), InputTransparent = true },
                label,
            },
        };
    }

    private sealed class FolderDrawable : IDrawable
    {
        // The tab's height and width, and the slope of its cut side.
        private const float TabHeight = 12f;
        private const float TabWidth = 46f;
        private const float Cut = 7f;

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            const float inset = 1f;
            var right = dirtyRect.Width - inset;
            var bottom = dirtyRect.Height - inset;

            var folder = new PathF();
            folder.MoveTo(inset, bottom);
            folder.LineTo(inset, inset + 3);
            folder.QuadTo(inset, inset, inset + 3, inset);
            folder.LineTo(TabWidth, inset);
            folder.LineTo(TabWidth + Cut, inset + TabHeight);
            folder.LineTo(right - 3, inset + TabHeight);
            folder.QuadTo(right, inset + TabHeight, right, inset + TabHeight + 3);
            folder.LineTo(right, bottom);
            folder.Close();

            canvas.FillColor = Color.FromArgb(MaterialTokens.ManilaHex);
            canvas.FillPath(folder);
            canvas.StrokeColor = Color.FromArgb(MaterialTokens.ManilaEdgeHex);
            canvas.StrokeSize = 1.2f;
            canvas.StrokeLineJoin = LineJoin.Round;
            canvas.DrawPath(folder);

            // The front leaf's fold, a line under the tab.
            canvas.StrokeSize = 0.8f;
            canvas.StrokeColor = Color.FromArgb(MaterialTokens.ManilaEdgeHex).WithAlpha(0.55f);
            canvas.DrawLine(inset, inset + TabHeight + 5, right, inset + TabHeight + 5);
        }
    }
}
