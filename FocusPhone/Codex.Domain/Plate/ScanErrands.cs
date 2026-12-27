using System.Text.Json;
using System.Text.Json.Serialization;

namespace Codex.Domain.Plate;

/// <summary>
/// One place a filed scan is still owed. <see cref="Document"/> is the scan's own file under Documents, read again on
/// every try, so nothing but this line is kept for it.
/// </summary>
public sealed record OwedScan(
    string Id,
    string Document,
    string Title,
    ScanLeg Leg,
    DateTime OwedSince,
    int Failures,
    DateTime NextTryAt,
    ScanSendProblem? Problem,
    string? Reason,
    bool LetGo)
{
    /// <summary>Whether it is a scanned book's tablet copy, which waits in Plate's own files rather than under Documents.</summary>
    [JsonIgnore]
    public bool IsBook => Id.StartsWith(ScanErrands.BookPrefix, StringComparison.Ordinal);
}

/// <summary>
/// What every filed scan is still owed (Phase 2, release 1). A send to the reMarkable that didn't land used to be one
/// status line, gone at the next screen, and the scan was never tried again — which is why the owner still opened the
/// reMarkable's own app. Each place is now owed until it lands, tried again with a growing wait
/// (<see cref="Backoff"/>), and let go only when trying again can't help (<see cref="ScanSendWords.IsFinal"/>) or
/// <see cref="GiveUpAfter"/> has passed; what was let go stays until the owner dismisses the dog-ear that says so.
/// Immutable, like the tray.
/// </summary>
public sealed record ScanErrands(IReadOnlyList<OwedScan> Owed)
{
    internal const string BookPrefix = "book-"; // not copy: part of an id

    /// <summary>How long a place is tried before Plate stops and says so.</summary>
    public static readonly TimeSpan GiveUpAfter = TimeSpan.FromDays(7);

    public static ScanErrands Empty { get; } = new([]);

    /// <summary>The places still being tried.</summary>
    public IReadOnlyList<OwedScan> Waiting => Owed.Where(o => !o.LetGo).ToList();

    /// <summary>The places Plate stopped trying, kept until the owner dismisses them.</summary>
    public IReadOnlyList<OwedScan> LetGoes => Owed.Where(o => o.LetGo).ToList();

    /// <summary>The wait after the nth failure: a minute, five, half an hour, two hours, then six hours each time.</summary>
    public static TimeSpan Backoff(int failures) => failures switch
    {
        <= 1 => TimeSpan.FromMinutes(1),
        2 => TimeSpan.FromMinutes(5),
        3 => TimeSpan.FromMinutes(30),
        4 => TimeSpan.FromHours(2),
        _ => TimeSpan.FromHours(6),
    };

    /// <summary>Owes a newly filed scan each of its places, due at once.</summary>
    public ScanErrands Owe(string id, string document, string title, IEnumerable<ScanLeg> legs, DateTime now) =>
        new([.. Owed, .. legs.Select(leg => new OwedScan(id, document, title, leg, now, 0, now, null, null, false))]);

    /// <summary>What a scanned book is owed under.</summary>
    public static string BookId(string book) => BookPrefix + book;

    /// <summary>Owes a scanned book's tablet copy to the reMarkable, in place of an older copy of the same book.</summary>
    public ScanErrands OweBook(string book, string document, string title, DateTime now) =>
        WithoutBook(book).Owe(BookId(book), document, title, [ScanLeg.Remarkable], now);

    public ScanErrands WithoutBook(string book) => new([.. Owed.Where(o => o.Id != BookId(book))]);

    /// <summary>Whether a scanned book's tablet copy hasn't landed yet.</summary>
    public bool OwesBook(string book) => Owed.Any(o => o.Id == BookId(book));

    /// <summary>What to try now, oldest first, in the order each scan's places were given.</summary>
    public IReadOnlyList<OwedScan> Due(DateTime now) =>
        Owed.Where(o => !o.LetGo && o.NextTryAt <= now).OrderBy(o => o.OwedSince).ToList();

    /// <summary>
    /// How a try ended: no problem is landed, and the place is owed no longer; a problem trying again can mend waits
    /// <see cref="Backoff"/>; one it can't, or a week of failures, is let go with its reason.
    /// </summary>
    public ScanErrands Settle(string id, ScanLeg leg, DateTime now, ScanSendProblem? problem, string? reason = null)
    {
        var index = Owed.ToList().FindIndex(o => o.Id == id && o.Leg == leg && !o.LetGo);
        if (index < 0)
        {
            return this;
        }

        var owed = Owed[index];
        var rest = Owed.Where((_, i) => i != index);
        if (problem is not { } failed)
        {
            return new([.. rest]);
        }

        var failures = owed.Failures + 1;
        var letGo = ScanSendWords.IsFinal(failed) || now - owed.OwedSince >= GiveUpAfter;
        var settled = owed with
        {
            Failures = failures,
            NextTryAt = now + Backoff(failures),
            Problem = failed,
            Reason = reason,
            LetGo = letGo,
        };
        return new([.. Owed.Select((o, i) => i == index ? settled : o)]);
    }

    /// <summary>Everything still being tried is due now: the dog-ear's Try again.</summary>
    public ScanErrands TryNow(DateTime now) =>
        new([.. Owed.Select(o => o.LetGo ? o : o with { NextTryAt = now })]);

    /// <summary>Drops what was let go: the owner has read the dog-ear that said so.</summary>
    public ScanErrands Forget() => new([.. Owed.Where(o => !o.LetGo)]);
}

/// <summary>The errands written down, in Plate's own files. Anything that does not read is no book rather than an exception.</summary>
public static class ScanErrandsCodec
{
    public static string Write(ScanErrands errands) => JsonSerializer.Serialize(errands.Owed);

    /// <summary>The book, empty when nothing was written, or null when what was written does not read.</summary>
    public static ScanErrands? Read(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return ScanErrands.Empty;
        }

        try
        {
            var owed = JsonSerializer.Deserialize<List<OwedScan>>(text);
            return owed is null || owed.Any(o => o is null || string.IsNullOrEmpty(o.Id) || string.IsNullOrEmpty(o.Document))
                ? null
                : new ScanErrands(owed);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
