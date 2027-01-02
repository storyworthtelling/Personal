using Android.Views;
using Android.Widget;
using Codex.Domain.Design;
using Codex.Ui;

namespace Binding.Things;

/// <summary>A page below Settings, one level down: its own title and line, its view and its bar.</summary>
public abstract class ThingPage(MainActivity host, FrameLayout overlay, Action redraw)
{
    protected MainActivity Host { get; } = host;

    protected FrameLayout Overlay { get; } = overlay;

    protected Action Redraw { get; } = redraw;

    public abstract string Title { get; }

    public abstract string Line { get; }

    public abstract View BuildView();

    public abstract View? BuildBottomBar();

    /// <summary>The page is on the screen; what it starts, <see cref="Hide"/> stops.</summary>
    public virtual void Show()
    {
    }

    public virtual void Hide()
    {
    }

    protected static LinearLayout Column(MainActivity host, out ScrollView scroll)
    {
        scroll = new ScrollView(host);
        var column = new LinearLayout(host) { Orientation = Orientation.Vertical };
        column.SetPadding(0, 0, 0, PaperTheme.Dp(host, DesignTokens.Space.X6));
        column.SetClipChildren(false);
        scroll.AddView(column);
        return column;
    }
}
