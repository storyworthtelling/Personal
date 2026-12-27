namespace Storyworthtelling.Diagnostics;

/// <summary>Which view a tap landed on and what it may be called, for a tap watch that walks a tree of views.</summary>
public static class TapTarget
{
    /// <summary>
    /// The topmost view under the finger. <paramref name="under"/> says whether a view is showing there, and
    /// <paramref name="passesThrough"/> whether it takes no touches of its own: such a view is stepped over, though a
    /// child of it can still be tapped.
    /// </summary>
    public static T? Deepest<T>(T view, Func<T, IReadOnlyList<T>> children, Func<T, bool> under, Func<T, bool> passesThrough)
        where T : class
    {
        if (!under(view))
        {
            return null;
        }
        var below = children(view);
        for (var i = below.Count - 1; i >= 0; i--)
        {
            if (Deepest(below[i], children, under, passesThrough) is { } found)
            {
                return found;
            }
        }
        return passesThrough(view) ? null : view;
    }

    /// <summary>
    /// The words a tapped view on a page may be named by. Only a button's: anything else a person can tap (a post-it, a
    /// book's spine, a drawn row) shows a task, a title or a name, and the tap log is uploaded.
    /// </summary>
    public static string? Label(string? text, bool isButton) => isButton ? text : null;
}
