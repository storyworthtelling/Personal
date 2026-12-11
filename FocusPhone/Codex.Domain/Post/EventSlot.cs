namespace Codex.Domain.Post;

/// <summary>
/// Where an extracted event sits in time, in the household's zone. A timed event with no stated end is an hour long, one that
/// would pass midnight ends at the end of its day, and an all-day event ends the day after its last day (the calendar's own
/// convention). A time that does not exist on a clock-change night moves forward an hour.
/// </summary>
public sealed record EventSlot(bool AllDay, DateTimeOffset Start, DateTimeOffset End, DateOnly StartDate, DateOnly EndDate)
{
    public static readonly TimeSpan DefaultLength = TimeSpan.FromHours(1);

    public TimeSpan Length => End - Start;

    public static EventSlot Resolve(ExtractedEvent item, TimeZoneInfo zone)
    {
        if (item.StartsAt is not { } begins)
        {
            var last = item.EndsOn ?? item.StartsOn;
            var from = At(item.StartsOn, TimeOnly.MinValue, zone);
            return new EventSlot(true, from, At(last.AddDays(1), TimeOnly.MinValue, zone), item.StartsOn, last.AddDays(1));
        }

        var start = At(item.StartsOn, begins, zone);
        var endOfDay = At(item.StartsOn, new TimeOnly(23, 59), zone);
        var end = item.EndsAt is { } stated ? At(item.StartsOn, stated, zone) : start + DefaultLength;
        if (end > endOfDay)
        {
            end = endOfDay;
        }

        return new EventSlot(false, start, end, item.StartsOn, item.StartsOn);
    }

    private static DateTimeOffset At(DateOnly day, TimeOnly time, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(time, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local))
        {
            local = local.AddHours(1);
        }

        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }
}
