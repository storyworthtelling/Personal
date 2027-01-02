using Codex.Domain.Books;
using System.Globalization;
using Codex.Domain.Plate;

namespace Codex.Domain.Diagnostics;

/// <summary>
/// Plate's lines for the log loop (LOG-LOOP-PLAN.md §4.5): the DCIM insert at send time, each scan's delivery,
/// the recognition's closeness and decision — a number only, never the picture or the name — and the errands
/// other apps send. Fixed wording, because the reader's digest groups on it.
/// </summary>
public static class PlateLogLines
{
    public static string Sent(int sent, int putBack) =>
        putBack == 0
            ? string.Create(CultureInfo.InvariantCulture, $"SEND {sent} to DCIM/Camera")
            : string.Create(CultureInfo.InvariantCulture, $"SEND {sent} to DCIM/Camera · {putBack} put back in the Darkroom");

    /// <summary>A send through Post (the Plate card's boards 9 to 11): where to, as a kind, and counts only, never who.</summary>
    public static string ToPost(SendPlace place, int sent, int total, bool keptCopy) =>
        string.Create(CultureInfo.InvariantCulture,
            $"SEND {sent} of {total} through Post to a {(place == SendPlace.Group ? "group" : "person")}{(keptCopy ? " · copies to DCIM/Camera" : string.Empty)}");

    public static string Delivered(ScanDestination destination, bool delivered, string? reason) =>
        delivered ? $"SCAN {destination}: handed over" : $"SCAN {destination}: not delivered — {reason ?? "no reason given"}";

    /// <summary>How one try at a place a scan is owed ended (Phase 2, release 1): the place and the problem's name only.</summary>
    public static string Leg(ScanLeg leg, ScanSendProblem? problem, bool letGo) =>
        problem is not { } failed ? $"SCAN {leg}: landed"
        : letGo ? $"SCAN {leg}: let go ({failed})"
        : $"SCAN {leg}: not yet ({failed})";

    /// <summary>One run over what scans are owed, counts only.</summary>
    public static string Errands(int landed, int notYet, int letGo, int waiting) =>
        string.Create(CultureInfo.InvariantCulture, $"SCAN ERRANDS {landed} landed, {notYet} not yet, {letGo} let go, {waiting} waiting");

    public static string Recognised(int faces, FaceMatch nearest)
    {
        if (faces == 0)
        {
            return "RECOGNISE no faces";
        }
        var count = faces == 1 ? "1 face" : string.Create(CultureInfo.InvariantCulture, $"{faces} faces");
        return nearest.IsSomeone
            ? string.Create(CultureInfo.InvariantCulture, $"RECOGNISE {count} · nearest {nearest.Closeness:0.00} of {FaceBook.SameFace:0.00} · suggested someone")
            : string.Create(CultureInfo.InvariantCulture, $"RECOGNISE {count} · nobody within {FaceBook.SameFace:0.00}");
    }

    /// <summary>A burst that went into the Darkroom (the Plate card's board 5): how many were taken.</summary>
    public static string Burst(int taken) => string.Create(CultureInfo.InvariantCulture, $"BURST {taken} taken");

    /// <summary>What Plate picked in a burst, counts only (boards 7 and 8), never a name or a picture.</summary>
    public static string BurstPicked(int frames, int known, BurstChoice choice) =>
        string.Create(CultureInfo.InvariantCulture,
            $"BURST PICK {frames} frames, {known} known · {(choice.OneFrame ? "one frame" : "a frame each")} · {choice.Picked.Count} ringed, {choice.CrossedOut.Count} crossed out");

    /// <summary>What the owner kept of a burst.</summary>
    public static string BurstKept(int kept, int dropped) =>
        string.Create(CultureInfo.InvariantCulture, $"BURST KEPT {kept}, {dropped} to go");

    /// <summary>A page of a book read: counts only, never its words.</summary>
    /// <param name="from">Where it came from, a word of Plate's own.</param>
    public static string BookPage(string from, int words, double letters, double crisp, bool numbered, bool flattened, TimeSpan took) =>
        string.Create(CultureInfo.InvariantCulture,
            $"BOOK page from {from}: {words} words, letters {letters:0} dots, crisp {crisp:0.00}, {(numbered ? "numbered" : "no number")}, {(flattened ? "flattened" : "flat")}, {took.TotalSeconds:0.0} s");

    /// <summary>A large file starting on its way, or going on with what an earlier run left.</summary>
    /// <param name="way">"to Drive" or "from Drive".</param>
    public static string TransferBegins(string way, long done, long total) =>
        string.Create(CultureInfo.InvariantCulture, $"TRANSFER {way} begins: {Kb(total)} KB, {Kb(done)} KB already {(way == "to Drive" ? "there" : "here")}");

    /// <summary>A quarter of the way further, so a run Android ended shows how far it had come and how fast.</summary>
    public static string TransferReached(string way, long done, long total, TimeSpan took) =>
        string.Create(CultureInfo.InvariantCulture, $"TRANSFER {way} at {Kb(done)} of {Kb(total)} KB after {took.TotalSeconds:0} s");

    /// <param name="why">Exception types, or Drive's own status and reason: never a message.</param>
    public static string TransferStopped(string way, long done, long total, string why, TimeSpan wait) =>
        string.Create(CultureInfo.InvariantCulture, $"TRANSFER {way} stopped at {Kb(done)} of {Kb(total)} KB ({why}); trying again in {wait.TotalSeconds:0} s");

    public static string TransferGaveUp(string way, long done, long total, string why, int drops, TimeSpan took) =>
        string.Create(CultureInfo.InvariantCulture, $"TRANSFER {way} gave up at {Kb(done)} KB of {Kb(total)} KB ({why}) after {took.TotalSeconds:0} s, {Drops(drops)}");

    /// <param name="before">How much an earlier run had already brought.</param>
    public static string TransferDone(string way, long total, long before, TimeSpan took, int drops) =>
        string.Create(CultureInfo.InvariantCulture, $"TRANSFER {way} done: {Kb(total)} KB in {took.TotalSeconds:0} s, {Kb(before)} KB from before, {Drops(drops)}");

    private static long Kb(long bytes) => (long)Math.Round(bytes / 1024.0, MidpointRounding.AwayFromZero);

    private static string Drops(int drops) => drops == 1 ? "1 interruption" : string.Create(CultureInfo.InvariantCulture, $"{drops} interruptions");

    /// <summary>A scan of a book that is on the phone and about to be read.</summary>
    public static string BookScanHere(int pages, long bytes, TimeSpan took) =>
        string.Create(CultureInfo.InvariantCulture, $"BOOK scan from Drive: {pages} pages, {bytes / 1024} KB, {took.TotalSeconds:0} s");

    /// <summary>What Claude settled of a scanned book: counts only.</summary>
    public static string BookSettled(string outcome, int doubts, int left, int requests, int read, int written, TimeSpan took) =>
        string.Create(CultureInfo.InvariantCulture, $"BOOK settled {doubts - left} of {doubts} doubts ({outcome}): {requests} requests, {read} tokens in, {written} out, {took.TotalSeconds:0} s");

    /// <summary>A scanned book's pages put together.</summary>
    /// <param name="memory">What Plate held in all by then, in bytes.</param>
    public static string BookTogether(int pages, int doubts, long memory, TimeSpan took) =>
        string.Create(CultureInfo.InvariantCulture, $"BOOK together: {pages} pages, {doubts} doubts, {memory / (1024 * 1024)} MB held, {took.TotalSeconds:0} s");

    /// <summary>A scanned book bound as an epub.</summary>
    public static string BookMade(int pages, int chapters, int notes, int pictures, int left, long bytes, TimeSpan took) =>
        string.Create(CultureInfo.InvariantCulture, $"BOOK made: {pages} pages, {chapters} chapters, {notes} notes, {pictures} pictures, {left} left as they are, {bytes / 1024} KB, {took.TotalSeconds:0} s");

    /// <summary>A scanned book set as pages for the reMarkable.</summary>
    public static string BookSet(int pages, long bytes, TimeSpan took) =>
        string.Create(CultureInfo.InvariantCulture, $"BOOK set for the reMarkable: {pages} pages, {bytes / 1024} KB, {took.TotalSeconds:0} s");

    public static string Errand(string action, bool returned) =>
        returned ? $"ERRAND {action}: returned a result" : $"ERRAND {action}: cancelled";  // not copy: a stage, id or wire word
}
