namespace Storyworthtelling.Diagnostics.Tests;

// The MAUI heads' tap watch saw every tap as one on the same nameless drawing: MAUI lays a full-window diagnostics
// overlay over the page, which draws nothing and lets touches through, and the hit test stopped at it. A dead button
// could never be recorded. The walk now steps through a view that takes no touches.
public class TapTargetTests
{
    private sealed record Box(string Name, int Left, int Right, bool PassesThrough = false, params Box[] Children);

    private static string? At(Box root, int x) => TapTarget.Deepest(
        root,
        box => box.Children,
        box => x >= box.Left && x < box.Right,
        box => box.PassesThrough)?.Name;

    [Fact]
    public void AnOverlayThatLetsTouchesThroughIsNotWhatWasTapped()
    {
        var window = new Box("window", 0, 100, false,
            new Box("page", 0, 100, false, new Box("button", 10, 40)),
            new Box("overlay", 0, 100, PassesThrough: true));

        Assert.Equal("button", At(window, 20));
        Assert.Equal("page", At(window, 80));
    }

    [Fact]
    public void AChildOfAViewThatLetsTouchesThroughCanStillBeTapped()
    {
        var window = new Box("window", 0, 100, false,
            new Box("page", 0, 100),
            new Box("layer", 0, 100, true, new Box("corner", 80, 100)));

        Assert.Equal("corner", At(window, 90));
        Assert.Equal("page", At(window, 20));
    }

    [Fact]
    public void TheTopmostOfTwoViewsIsTheOneTapped()
    {
        var window = new Box("window", 0, 100, false, new Box("under", 0, 100), new Box("over", 0, 50));

        Assert.Equal("over", At(window, 20));
        Assert.Equal("under", At(window, 70));
        Assert.Null(At(window, 200));
    }

    // With the overlay stepped over, a tap reaches the page's own views. A post-it, a book's spine or a drawn row shows
    // a task, a title or a name, so only a button is named by its words.
    [Fact]
    public void OnlyAButtonIsNamedByItsWords()
    {
        Assert.Equal("Add a piece", TapTarget.Label("Add a piece", isButton: true));
        Assert.Null(TapTarget.Label("An invented private line", isButton: false));
        Assert.Equal("Border", TapWatchCore.ControlName(TapTarget.Label("An invented private line", isButton: false), null, "Border", inList: false));
    }
}
