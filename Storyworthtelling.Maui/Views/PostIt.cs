using Microsoft.Maui.Controls.Shapes;

namespace Storyworthtelling.Maui.Views;

/// <summary>
/// The suite's post-it, as Index's accounts first drew it (D127/D128): flat, tilted a little, a
/// darker adhesive strip along the top, a hairline edge a shade deeper than its tint, and no shadow
/// (DESIGN.md §5: stuck on, not floating). Index's account notes and Foreword's Tasks board are both
/// this one; the tint is the caller's (<c>Storyworthtelling.Paper.PostItTints</c>).
/// </summary>
public static class PostIt
{
    /// <summary>The tilt Index's notes stick on at.</summary>
    public const double TiltDegrees = -1.2;

    private const double CornerRadiusDp = 2;
    private const double AdhesiveStripHeightDp = 13;

    // The adhesive strip's own wash, a fixed cosmetic alpha rather than a token: nothing is read through it.
    private const float AdhesiveStripAlpha = 0.045f;

    /// <summary>A post-it of <paramref name="tintHex"/> with <paramref name="content"/> written on it.</summary>
    public static Border Wrap(string tintHex, string edgeHex, View content, double tiltDegrees = TiltDegrees)
    {
        var body = new Grid { Padding = new Thickness(12, 16, 12, 4) };
        body.Children.Add(content);
        body.Children.Add(new BoxView
        {
            HeightRequest = AdhesiveStripHeightDp,
            VerticalOptions = LayoutOptions.Start,
            // The adhesive band is a shade of the ink, not black: paper does not go dark (§5).
            Color = PaperResources.Colour("Ink").WithAlpha(AdhesiveStripAlpha),
        });

        return new Border
        {
            BackgroundColor = Color.FromArgb(tintHex),
            Stroke = Color.FromArgb(edgeHex),
            StrokeThickness = DesignTokens.Shape.HairlineDp,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(CornerRadiusDp) },
            Rotation = tiltDegrees,
            Shadow = null,
            Content = body,
        };
    }
}
