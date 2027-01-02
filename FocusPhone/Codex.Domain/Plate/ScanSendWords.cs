using Codex.Domain.Books;
using Storyworthtelling.Time;

namespace Codex.Domain.Plate;

/// <summary>Why a scan did not reach a place, as the head classified it.</summary>
public enum ScanSendProblem
{
    /// <summary>The phone had no network: nothing is wrong with the scan or the place.</summary>
    NoNetwork,

    /// <summary>Over the tablet's size limit, refused before a byte was sent; trying again changes nothing.</summary>
    TooLarge,

    /// <summary>The tablet's cloud gave a reason of its own (running out of memory sending it, for one).</summary>
    TabletRefused,

    /// <summary>Anything else: worth another try.</summary>
    Failed,

    /// <summary>The reMarkable isn't paired on this phone.</summary>
    NotPaired,

    /// <summary>Plate isn't signed in to Google, so Drive can't be reached.</summary>
    NotSignedIn,

    /// <summary>The scan's file is no longer under Documents.</summary>
    Gone,

    /// <summary>The owner's Drive has no room left. Tried again, since room can be made.</summary>
    DriveFull,
}

/// <summary>What a Try again on the scan dog-ear does.</summary>
public enum ScanNoticeAction
{
    /// <summary>Try every waiting place now.</summary>
    TryAgain,

    /// <summary>Dismiss what Plate stopped trying.</summary>
    Dismiss,
}

/// <summary>The dog-ear on the Scan tab while a scan hasn't arrived somewhere it's owed.</summary>
public sealed record ScanNotice(string Headline, string Detail, ScanNoticeAction Action);

/// <summary>
/// What Plate says about a scan that hasn't arrived (audit 11 §21; Phase 2, release 1). It used to say "the
/// reMarkable refused it" with the raw message whatever happened, in a status line that went at the next screen. The
/// scan is filed under Documents before it is sent, so the notice says so, says what went wrong, and either keeps
/// trying or says it stopped.
/// </summary>
public static class ScanSendWords
{
    /// <summary>Problems trying again can't mend, so the place is let go at once.</summary>
    public static bool IsFinal(ScanSendProblem problem) =>
        problem is ScanSendProblem.TooLarge or ScanSendProblem.TabletRefused or ScanSendProblem.Gone;

    /// <summary>The line while a scan is going to Drive.</summary>
    public static string Sending(long done, long total, bool waiting) => BookWords.OnItsWay("Sending to Drive", done, total, waiting);

    /// <summary>The line when a place took it.</summary>
    public static string Landed(ScanLeg leg) => leg == ScanLeg.Remarkable ? "On the reMarkable" : "In Drive";

    /// <summary>The dog-ear, or null while nothing has failed. What was let go is said before what is still trying.</summary>
    public static ScanNotice? Notice(ScanErrands errands)
    {
        if (errands.LetGoes is { Count: > 0 } letGo)
        {
            var first = letGo[0];
            var saved = letGo.All(o => o.Problem == ScanSendProblem.Gone) ? "" : $"{Saved(first)}. ";
            return new ScanNotice(
                Headline(letGo, "{0} didn’t reach {1}", "{0} didn’t reach {1}", "{0} didn’t arrive"),
                $"{saved}Plate stopped trying: {Why(first)}.",
                ScanNoticeAction.Dismiss);
        }

        var failing = errands.Waiting.Where(o => o.Failures > 0).ToList();
        if (failing.Count == 0)
        {
            return null;
        }

        return new ScanNotice(
            Headline(failing, "{0} hasn’t reached {1} yet", "{0} haven’t reached {1} yet", "{0} haven’t arrived yet"),
            $"{Saved(failing[0])}, and Plate tries again each time it opens: {Why(failing[0])}.",
            ScanNoticeAction.TryAgain);
    }

    private static string Headline(IReadOnlyList<OwedScan> owed, string one, string manyOnePlace, string manyPlaces)
    {
        var scans = owed.Select(o => o.Id).Distinct().Count();
        var places = owed.Select(o => o.Leg).Distinct().ToList();
        if (scans == 1 && places.Count == 1)
        {
            return string.Format(one, owed[0].IsBook ? "A book" : "A scan", Place(places[0]));
        }
        var count = Quantities.Count(scans, owed.All(o => o.IsBook) ? "book" : "scan");
        return places.Count == 1 ? string.Format(manyOnePlace, count, Place(places[0])) : string.Format(manyPlaces, count);
    }

    // A book is owed to the tablet only once the Library has it.
    private static string Saved(OwedScan owed) => owed.IsBook ? "It’s in your Library" : "It’s saved in Documents";

    private static string Place(ScanLeg leg) => leg == ScanLeg.Remarkable ? "the reMarkable" : "Drive";

    private static string Why(OwedScan owed) => owed.Problem switch
    {
        ScanSendProblem.NoNetwork => "there’s no network",
        ScanSendProblem.TooLarge => $"it’s too large for the reMarkable ({owed.Reason ?? "over its limit"})",
        ScanSendProblem.TabletRefused => $"the reMarkable didn’t take it ({owed.Reason ?? "no reason given"})",
        ScanSendProblem.NotPaired => "the reMarkable isn’t paired — pair it in Settings",
        ScanSendProblem.NotSignedIn => "Plate isn’t signed in to Google — sign in from Settings",
        ScanSendProblem.DriveFull => "your Drive is out of space",
        ScanSendProblem.Gone when owed.IsBook => "its tablet copy is no longer on this phone",
        ScanSendProblem.Gone => "it’s no longer in Documents",
        _ when owed.LetGo => "it didn’t go through in a week of trying",
        _ => "it didn’t go through",
    };
}
