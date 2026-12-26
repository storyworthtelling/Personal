namespace Foreword.Domain.Tasks;

/// <summary>Days away, inclusive at both ends: the last morning away is still a morning away.</summary>
public readonly record struct AwayDays(DateOnly From, DateOnly Until)
{
    public bool Covers(DateOnly date) => date >= From && date <= Until;

    /// <summary>The last day of the unbroken stretch away that <paramref name="date"/> is in, or null when it is in none.</summary>
    public static DateOnly? StretchEnd(IReadOnlyList<AwayDays> days, DateOnly date)
    {
        DateOnly? end = null;
        for (var day = date; days.Where(range => range.Covers(day)).ToList() is { Count: > 0 } covering; day = end.Value.AddDays(1))
        {
            end = covering.Max(range => range.Until);
        }

        return end;
    }
}

/// <summary>A trip found on the calendar. The key is its title and first day, so "Not away" holds for that trip only.</summary>
public sealed record AwayTrip(string Key, string Title, DateOnly From, DateOnly Until, bool IsBooking)
{
    public static AwayTrip Of(string title, DateOnly from, DateOnly until, bool isBooking) =>
        new($"{from:yyyy-MM-dd} {title.Trim().ToLowerInvariant()}", title.Trim(), from, until, isBooking);
}

/// <summary>
/// The away pause (A1): the days the owner is away, and what happens meanwhile.
///
/// <para>The days are the owner's own two dates and the trips found on the calendar (<see cref="TripFinder"/>),
/// less any let go with "Not away". A task that needs them at home and fires while they are away is worse than
/// useless, so it waits: it is <b>not late and does not pile up</b>. The mornings simply pass, and the one after is
/// ordinary.</para>
///
/// <para>What does <i>not</i> wait matters as much. The morning still goes out by default, because a holiday is
/// exactly when a day sheet earns its place; a repeating task that can be done anywhere still prints; and so does
/// anything with a date of its own, because it did not come from a rule.</para>
///
/// <para>Stored on the phone, so the property names are frozen.</para>
/// </summary>
public sealed record AwayPause
{
    public DateOnly? From { get; init; }
    public DateOnly? Until { get; init; }

    public bool PauseRecurring { get; init; } = true;
    public bool PauseWorkBlocks { get; init; } = true;

    /// <summary>Whether a document goes out at all. Yes by default — see above.</summary>
    public bool StillDeliver { get; init; } = true;

    /// <summary>What the last look at the calendar found, let go or not.</summary>
    public IReadOnlyList<AwayTrip> Trips { get; init; } = [];

    /// <summary>The keys of the trips the owner answered "Not away".</summary>
    public IReadOnlyList<string> LetGo { get; init; } = [];

    public static AwayPause None { get; } = new();

    /// <summary>The trips that count, soonest first.</summary>
    public IReadOnlyList<AwayTrip> Standing() =>
        [.. Trips.Where(trip => !LetGo.Contains(trip.Key)).OrderBy(trip => trip.From).ThenBy(trip => trip.Title, StringComparer.Ordinal)];

    /// <summary>Every range that counts, the owner's own first. Half a range is a trip being typed in, and is not one yet.</summary>
    public IReadOnlyList<AwayDays> Days() =>
    [
        .. From is { } from && Until is { } until && until >= from ? [new AwayDays(from, until)] : Array.Empty<AwayDays>(),
        .. Standing().Select(trip => new AwayDays(trip.From, trip.Until)),
    ];

    public bool Covers(DateOnly date) => Days().Any(range => range.Covers(date));

    /// <summary>The last day of the stretch away <paramref name="date"/> is in, trips that touch counted as one.</summary>
    public DateOnly? UntilOn(DateOnly date) => AwayDays.StretchEnd(Days(), date);

    /// <summary>How many mornings the owner's own dates cover.</summary>
    public int Mornings() =>
        From is { } from && Until is { } until && until >= from
            ? until.DayNumber - from.DayNumber + 1
            : 0;

    /// <summary>What the household is told: the days still to come, or none when tasks print as usual anyway.</summary>
    public IReadOnlyList<AwayDays> Shared(DateOnly today) =>
        PauseRecurring ? [.. Days().Where(range => range.Until >= today)] : [];

    /// <summary>Takes a look's findings. A "Not away" is forgotten once its trip has gone from the calendar.</summary>
    public AwayPause WithFound(IReadOnlyList<AwayTrip> found) => this with
    {
        Trips = found,
        LetGo = [.. LetGo.Where(key => found.Any(trip => trip.Key == key))],
    };

    public AwayPause NotAway(string key) => LetGo.Contains(key) ? this : this with { LetGo = [.. LetGo, key] };

    public AwayPause AwayAfterAll(string key) => this with { LetGo = [.. LetGo.Where(kept => kept != key)] };

    /// <summary>
    /// The owner's From: an Until that is empty or already behind it becomes the same day, so one tap is a day away
    /// rather than half a range that pauses nothing.
    /// </summary>
    public AwayPause Starting(DateOnly from) => this with { From = from, Until = Until is { } until && until >= from ? until : from };

    public AwayPause Ending(DateOnly until) => this with { Until = until, From = From is { } from && from <= until ? from : until };

    /// <summary>The owner's own dates once they are behind today, let go so the page reads "Not set" again.</summary>
    public AwayPause Current(DateOnly today) => Until is { } until && until < today ? this with { From = null, Until = null } : this;
}
