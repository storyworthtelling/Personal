using Android.Views;
using Android.Widget;
using Codex.Ui;

namespace Binding.Shell;

/// <summary>What sits behind one binder tab: an area owns what it shows, and the shell owns the frame and which area is showing.</summary>
public abstract class BindingArea(MainActivity host)
{
    protected MainActivity Host { get; } = host;

    /// <summary>The whole page, header included, which a dog-ear or a card lies over. Set once the shell has built its frame.</summary>
    public FrameLayout Overlay { get; set; } = null!;

    public abstract BinderArea Tab { get; }

    public virtual string Title => Tab.Label;

    /// <summary>Where back goes, over the title, on a page below the area's first.</summary>
    public virtual string? HeaderBack => null;

    /// <summary>A quiet line under the header's rule.</summary>
    public virtual string? HeaderLine => null;

    public abstract View BuildView();

    public virtual View? BuildBottomBar() => null;

    /// <summary>Back, offered to the area first. True when it was used to come up a level.</summary>
    public virtual bool GoBack() => false;

    /// <summary>The area became the one showing, or stopped being it; also as the screen comes and goes.</summary>
    public virtual void OnShown(bool showing)
    {
    }

    /// <summary>Raised when what the area shows is stale.</summary>
    public event Action? Changed;

    protected void Invalidate() => Changed?.Invoke();
}
