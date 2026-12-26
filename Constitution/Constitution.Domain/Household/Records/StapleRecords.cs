using Constitution.Domain.Groceries;
using Storyworthtelling.Household;

namespace Constitution.Domain.Household.Records;

/// <summary>What one meal sheet's ink changed, as counts.</summary>
public readonly record struct StapleInkOutcome(int Marked, int Added);

/// <summary>
/// Every change to the household's staples (D184), as edits to the household document. A change that changes nothing hands the same document back, so
/// nothing is saved or synced, and a record this build cannot read is left exactly as it is.
/// </summary>
public static class StapleRecords
{
    // A sheet goes out in the days before its own Sunday, so a staple taken off since then outranks the words that added it.
    private const int SheetIsOutDays = 3;

    /// <summary>Adds each name nobody keeps yet, in the aisle its name suggests, unticked.</summary>
    public static HouseholdDocument Add(HouseholdDocument document, IEnumerable<string> names, HlcTimestamp stamp, string writer)
    {
        ArgumentNullException.ThrowIfNull(names);
        return names.Aggregate(document, (held, name) => AddOne(held, name, null, stamp, writer));
    }

    /// <summary>Ticks or unticks the named staples.</summary>
    public static HouseholdDocument Need(HouseholdDocument document, IEnumerable<string> names, bool needed, HlcTimestamp stamp, string writer)
    {
        ArgumentNullException.ThrowIfNull(names);
        return names.Aggregate(document, (held, name) =>
            Find(held, name) is { } staple && staple.NeedMore != needed ? Put(held, staple with { NeedMore = needed }, stamp, writer) : held);
    }

    public static HouseholdDocument Move(HouseholdDocument document, string name, Aisle aisle, HlcTimestamp stamp, string writer) =>
        Find(document, name) is { } staple && staple.Aisle != aisle ? Put(document, staple with { Aisle = aisle }, stamp, writer) : document;

    /// <summary>The staple under its new name, with its aisle and tick. The caller has checked the name is free (<see cref="IsKept"/>).</summary>
    public static HouseholdDocument Rename(HouseholdDocument document, string name, string to, HlcTimestamp stamp, string writer)
    {
        if (Find(document, name) is not { } staple)
        {
            return document;
        }

        var renamed = staple with { Name = to.Trim() };
        var next = PantryMaps.Staple.KeyOf(renamed) == PantryMaps.Staple.KeyOf(staple)
            ? document
            : HouseholdRecords.Remove(document, PantryMaps.Staple, staple, stamp, writer);
        return Put(next, renamed, stamp, writer);
    }

    public static HouseholdDocument Remove(HouseholdDocument document, string name, HlcTimestamp stamp, string writer) =>
        Find(document, name) is { } staple ? HouseholdRecords.Remove(document, PantryMaps.Staple, staple, stamp, writer) : document;

    /// <summary>A removed staple back as it was; one added again meanwhile is left alone.</summary>
    public static HouseholdDocument PutBack(HouseholdDocument document, Staple staple, HlcTimestamp stamp, string writer) =>
        IsKept(document, staple.Name) ? document : Put(document, staple, stamp, writer);

    /// <summary>Whether a live record holds this ingredient, readable or not.</summary>
    public static bool IsKept(HouseholdDocument document, string name)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.Live(KeyOf(name)) is not null;
    }

    /// <summary>
    /// What the household wrote on the sheet for <paramref name="week"/>: ticked staples are ticked, words on the blank lines are added unticked. Each
    /// sheet counts once for a staple, however often and from however many tablets it is read.
    /// </summary>
    public static (HouseholdDocument Document, StapleInkOutcome Outcome) FromInk(
        HouseholdDocument document, DateOnly week, IEnumerable<string> ticked, IEnumerable<string> words, HlcTimestamp stamp, string writer)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(ticked);
        ArgumentNullException.ThrowIfNull(words);
        var next = document;
        var ticks = 0;
        var added = 0;
        foreach (var name in ticked)
        {
            if (Find(next, name) is { } staple && staple.InkWeek != week)
            {
                ticks += staple.NeedMore ? 0 : 1;
                next = Put(next, staple with { NeedMore = true, InkWeek = week }, stamp, writer);
            }
        }

        var sheetOut = new DateTimeOffset(week.AddDays(-SheetIsOutDays).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).ToUnixTimeMilliseconds();
        foreach (var name in words)
        {
            if (next.Find(KeyOf(name)) is { IsTombstone: true } gone && gone.Stamp.WallMillis >= sheetOut)
            {
                continue;
            }

            var grown = AddOne(next, name, week, stamp, writer);
            added += ReferenceEquals(grown, next) ? 0 : 1;
            next = grown;
        }

        return (next, new StapleInkOutcome(ticks, added));
    }

    private static HouseholdDocument AddOne(HouseholdDocument document, string name, DateOnly? inkWeek, HlcTimestamp stamp, string writer)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!IsKept(document, name))
        {
            return Put(document, new Staple(name, Aisles.Of(name), needMore: false) { InkWeek = inkWeek }, stamp, writer);
        }

        // A one-off item already on hand becomes a staple; a staple stays as it is.
        return Find(document, name, standingOnly: false) is { Standing: false } item
            ? Put(document, item with { Standing = true, InkWeek = inkWeek }, stamp, writer)
            : document;
    }

    private static HouseholdDocument Put(HouseholdDocument document, Staple staple, HlcTimestamp stamp, string writer) =>
        HouseholdRecords.Put(document, PantryMaps.Staple, staple, stamp, writer);

    private static RecordKey KeyOf(string name) => PantryMaps.Staple.KeyOf(new Staple(name, Aisle.Other, needMore: false));

    private static Staple? Find(HouseholdDocument document, string name, bool standingOnly = true)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Live(KeyOf(name)) is not { } record)
        {
            return null;
        }

        try
        {
            var staple = PantryMaps.Staple.Read(new RecordReader(record));
            return staple.Standing || !standingOnly ? staple : null;
        }
        catch (HouseholdRecordException)
        {
            // Perhaps a newer build's record: left as it is.
            return null;
        }
    }
}
