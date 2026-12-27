namespace Codex.Domain.Apps;

/// <summary>What the phone's usage record says happened at a moment.</summary>
public enum ScreenMomentKind
{
    /// <summary>A screen came to the front.</summary>
    Shown,

    /// <summary>The screen went off, or the phone locked or shut down.</summary>
    Dark,
}

/// <summary>One moment from the usage record. <paramref name="Screen"/> is the class of the screen shown.</summary>
public sealed record ScreenMoment(ScreenMomentKind Kind, DateTimeOffset At, string Package = "", string Screen = "");

/// <summary>What a screen that came to the front means to the count.</summary>
public enum ScreenPart
{
    /// <summary>A book: an app that can be opened and closed.</summary>
    Book,

    /// <summary>Flyleaf's shelf.</summary>
    Shelf,

    /// <summary>The recents screen, on the way to the shelf or to another app.</summary>
    Recents,

    /// <summary>A phone call taking the screen: whatever it covered wasn't closed by hand.</summary>
    Call,

    /// <summary>A permission question, a chooser, a sign-in page: part of the app that asked for it.</summary>
    Passing,
}

/// <summary>An app opened and closed again within <see cref="QuickClose.Within"/>.</summary>
public sealed record QuickClosed(string Package, DateTimeOffset At);

/// <summary>
/// Finds the apps opened and closed within ten seconds in the phone's own usage record (Phase 2, Lapses; owner's
/// rulings, Dec 2026: every way of opening counts, not only a tap on the shelf).
///
/// <para>An app is closed when the shelf, the recents screen or the app that opened it comes back. One that hands
/// on to another (Pulp opening a film) wasn't closed, and one a call covered or the screen going dark ended wasn't
/// closed by hand, so neither counts.</para>
/// </summary>
public static class QuickClose
{
    public static readonly TimeSpan Within = TimeSpan.FromSeconds(10);

    /// <summary>Score opens YouTube Music for a moment to start each run of songs, then takes the screen back.</summary>
    public static bool Borrowed(string opener, string opened) =>
        opener == Policy.PolicyContext.AudioPackage && opened == YouTubeMusicPackage;

    private const string YouTubeMusicPackage = "com.google.android.apps.youtube.music";

    /// <summary>The quick closes among <paramref name="moments"/>, which must begin with the shelf in front, oldest first.</summary>
    /// <param name="borrows">Whether the first app opens the second only to hand it work and comes back by itself
    /// (<see cref="Borrowed"/>), so the visit was never the person's to close.</param>
    public static IReadOnlyList<QuickClosed> Find(
        IEnumerable<ScreenMoment> moments, Func<ScreenMoment, ScreenPart> partOf, Func<string, string, bool>? borrows = null)
    {
        ArgumentNullException.ThrowIfNull(moments);
        ArgumentNullException.ThrowIfNull(partOf);

        var found = new List<QuickClosed>();
        // The apps in front of one another, the newest last: each was opened from the one before it.
        var open = new List<Visit>();
        DateTimeOffset? recentsAt = null;

        foreach (var moment in moments.OrderBy(moment => moment.At))
        {
            if (moment.Kind == ScreenMomentKind.Dark)
            {
                Interrupt(open);
                recentsAt = null;
                continue;
            }

            switch (partOf(moment))
            {
                case ScreenPart.Passing:
                    break;
                case ScreenPart.Call:
                    Interrupt(open);
                    recentsAt = null;
                    break;
                case ScreenPart.Recents:
                    recentsAt ??= moment.At;
                    break;
                case ScreenPart.Shelf:
                    Close(open, recentsAt ?? moment.At, found);
                    open.Clear();
                    recentsAt = null;
                    break;
                default:
                    ShowBook(open, moment, recentsAt, found, borrows);
                    recentsAt = null;
                    break;
            }
        }

        return found;
    }

    private static void ShowBook(List<Visit> open, ScreenMoment moment, DateTimeOffset? recentsAt, List<QuickClosed> found,
        Func<string, string, bool>? borrows)
    {
        if (open.Count > 0 && open[^1].Package == moment.Package)
        {
            return; // another of the same app's screens, or back to it from recents
        }

        if (recentsAt is { } left)
        {
            // Chosen from recents: the one before was left for it.
            Close(open, left, found);
            open.Clear();
        }
        else if (open.FindLastIndex(visit => visit.Package == moment.Package) is var opener and >= 0)
        {
            // Back to the app that opened this one.
            Close(open, moment.At, found);
            open.RemoveRange(opener + 1, open.Count - opener - 1);
            return;
        }

        var borrowed = open.Count > 0 && borrows?.Invoke(open[^1].Package, moment.Package) == true;
        open.Add(new Visit(moment.Package, moment.At, Interrupted: borrowed));
    }

    private static void Close(List<Visit> open, DateTimeOffset at, List<QuickClosed> found)
    {
        if (open.Count > 0 && open[^1] is { Interrupted: false } last && at - last.Since <= Within)
        {
            found.Add(new QuickClosed(last.Package, at));
        }
    }

    private static void Interrupt(List<Visit> open)
    {
        for (var i = 0; i < open.Count; i++)
        {
            open[i] = open[i] with { Interrupted = true };
        }
    }

    private sealed record Visit(string Package, DateTimeOffset Since, bool Interrupted = false);
}
