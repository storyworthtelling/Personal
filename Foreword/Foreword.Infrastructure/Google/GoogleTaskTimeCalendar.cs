using global::Google.Apis.Calendar.v3;
using global::Google.Apis.Calendar.v3.Data;
using Microsoft.Extensions.Options;
using Foreword.Domain.Chores;
using Foreword.Infrastructure.Chores;

namespace Foreword.Infrastructure.Google;

/// <summary>
/// Task time on a Google calendar. Blocks are found by the private property they carry, never by
/// their title (Google can only filter on a property's value, not on its being there, so the days are
/// read and ours picked out), so a person's own event called "Task time" is not ours to touch. Guests are never
/// invited and nobody is emailed: a block is a hold on the person's own time.
/// </summary>
public sealed class GoogleTaskTimeCalendar : ITaskTimeCalendar
{
    private const int PageSize = 250;
    private const int MostPages = 20;

    private readonly IGoogleClientFactory factory;
    private readonly TimeZoneInfo timeZone;

    public GoogleTaskTimeCalendar(IGoogleClientFactory factory, IOptions<GoogleOptions> options)
    {
        this.factory = factory;
        timeZone = TimeZoneInfo.FindSystemTimeZoneById(options.Value.TimeZoneId);
    }

    public async Task<IReadOnlyList<ExistingTaskTime>> ReadAsync(string calendarId, DateOnly from, DateOnly to)
    {
        var service = factory.CreateCalendarService();
        var found = new List<ExistingTaskTime>();
        string? pageToken = null;

        for (var page = 0; page < MostPages; page++)
        {
            var request = service.Events.List(calendarId);
            request.TimeMinDateTimeOffset = Offset(from.ToDateTime(TimeOnly.MinValue));
            request.TimeMaxDateTimeOffset = Offset(to.AddDays(1).ToDateTime(TimeOnly.MinValue));
            request.SingleEvents = true;
            request.ShowDeleted = false;
            request.MaxResults = PageSize;
            request.PageToken = pageToken;

            var events = await request.ExecuteAsync();
            foreach (var item in events.Items ?? [])
            {
                if (HeldFrom(item) is { } held)
                {
                    found.Add(held);
                }
            }

            pageToken = events.NextPageToken;
            if (string.IsNullOrEmpty(pageToken))
            {
                return found;
            }
        }

        throw new InvalidOperationException($"The calendar held more than {MostPages * PageSize} Task time events in {from:yyyy-MM-dd} to {to:yyyy-MM-dd}, so it was not read to the end.");
    }

    public async Task CreateAsync(string calendarId, TaskTimeBlock block)
    {
        var request = factory.CreateCalendarService().Events.Insert(Body(block), calendarId);
        request.SendUpdates = EventsResource.InsertRequest.SendUpdatesEnum.None;
        await request.ExecuteAsync();
    }

    public async Task UpdateAsync(string calendarId, string eventId, TaskTimeBlock block)
    {
        var request = factory.CreateCalendarService().Events.Patch(Body(block), calendarId, eventId);
        request.SendUpdates = EventsResource.PatchRequest.SendUpdatesEnum.None;
        await request.ExecuteAsync();
    }

    public async Task DeleteAsync(string calendarId, string eventId)
    {
        var request = factory.CreateCalendarService().Events.Delete(calendarId, eventId);
        request.SendUpdates = EventsResource.DeleteRequest.SendUpdatesEnum.None;
        await request.ExecuteAsync();
    }

    private Event Body(TaskTimeBlock block) => new()
    {
        Summary = block.Summary,
        Description = block.Description,
        Start = new EventDateTime { DateTimeDateTimeOffset = Offset(block.Start) },
        End = new EventDateTime { DateTimeDateTimeOffset = Offset(block.End) },
        ExtendedProperties = new Event.ExtendedPropertiesData
        {
            Private__ = new Dictionary<string, string> { [TaskTimeKey.Property] = block.Key },
        },
    };

    private ExistingTaskTime? HeldFrom(Event item)
    {
        if (string.IsNullOrWhiteSpace(item.Id)
            || item.ExtendedProperties?.Private__ is not { } own
            || !own.TryGetValue(TaskTimeKey.Property, out var key)
            || item.Start?.DateTimeDateTimeOffset is not { } start
            || item.End?.DateTimeDateTimeOffset is not { } end)
        {
            return null;
        }

        return new ExistingTaskTime(item.Id, key, Local(start), Local(end), item.Summary ?? string.Empty, item.Description ?? string.Empty);
    }

    private DateTime Local(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, timeZone).DateTime;

    private DateTimeOffset Offset(DateTime local)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        return new DateTimeOffset(unspecified, timeZone.GetUtcOffset(unspecified));
    }
}
