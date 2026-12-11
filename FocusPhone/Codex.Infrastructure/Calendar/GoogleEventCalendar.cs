using System.Net;
using Codex.Domain.Post;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Calendar.v3;
using Google.Apis.Services;

namespace Codex.Infrastructure.Calendar;

/// <summary>
/// <see cref="IEventCalendar"/> over Google Calendar. NOT RUN against the live calendar: the mapping is tested
/// (<see cref="GoogleEventShapes"/>), the calls are not. A failure becomes an <see cref="EventCalendarException"/> with a fixed
/// sentence and the HTTP status; nothing Google said, no title and no calendar id is copied into it.
/// </summary>
public sealed class GoogleEventCalendar(Func<CancellationToken, Task<CalendarService>> service) : IEventCalendar
{
    public const string NotSignedIn = "Google isn’t signed in on this phone.";

    /// <summary>Builds the service from the head's token, which is used for the service and never kept or quoted.</summary>
    public static Func<CancellationToken, Task<CalendarService>> ServiceFrom(Func<bool> isSignedIn, Func<CancellationToken, Task<string>> token, string applicationName) =>
        async cancellation =>
        {
            if (!isSignedIn())
            {
                throw new EventCalendarException(NotSignedIn);
            }

            string given;
            try
            {
                given = await token(cancellation);
            }
            catch (Exception failure) when (failure is InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                throw new EventCalendarException("Google wouldn’t give Post a calendar sign-in.", failure);
            }

            return string.IsNullOrWhiteSpace(given)
                ? throw new EventCalendarException("Google wouldn’t give Post a calendar sign-in.")
                : new CalendarService(new BaseClientService.Initializer { HttpClientInitializer = GoogleCredential.FromAccessToken(given), ApplicationName = applicationName });
        };

    public async Task<IReadOnlyList<ExistingEvent>> EventsOnAsync(string calendarId, DateOnly day, TimeZoneInfo zone, CancellationToken cancellation)
    {
        var start = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        var request = (await service(cancellation)).Events.List(calendarId);
        request.TimeMinDateTimeOffset = new DateTimeOffset(start, zone.GetUtcOffset(start));
        request.TimeMaxDateTimeOffset = new DateTimeOffset(start.AddDays(1), zone.GetUtcOffset(start.AddDays(1)));
        request.SingleEvents = true;
        request.ShowDeleted = false;
        request.MaxResults = 100;

        var events = await Run(() => request.ExecuteAsync(cancellation), "read the day");
        return (events.Items ?? [])
            .Select(item => GoogleEventShapes.FromGoogle(item, calendarId, zone))
            .OfType<ExistingEvent>()
            .Where(item => item.Day == day || (item.AllDay && item.Day <= day && DateOnly.FromDateTime(item.End.DateTime) > day))
            .Select(item => item with { Day = day })
            .ToList();
    }

    public async Task<string> InsertAsync(string calendarId, ExtractedEvent item, EventSlot slot, TimeZoneInfo zone, CancellationToken cancellation)
    {
        var request = (await service(cancellation)).Events.Insert(GoogleEventShapes.ToGoogle(item, slot, zone), calendarId);
        request.SendUpdates = EventsResource.InsertRequest.SendUpdatesEnum.None;
        var created = await Run(() => request.ExecuteAsync(cancellation), "add the event");
        return created.Id ?? throw new EventCalendarException("Google Calendar didn’t say which event it added.");
    }

    public async Task UpdateAsync(string calendarId, string eventId, EventSlot slot, string? location, string? title, TimeZoneInfo zone, CancellationToken cancellation)
    {
        var request = (await service(cancellation)).Events.Patch(GoogleEventShapes.PatchFrom(slot, location, title, zone), calendarId, eventId);
        request.SendUpdates = EventsResource.PatchRequest.SendUpdatesEnum.None;
        await Run(() => request.ExecuteAsync(cancellation), "change the event");
    }

    public async Task RestoreAsync(string calendarId, string eventId, EventSnapshot before, TimeZoneInfo zone, CancellationToken cancellation)
    {
        var request = (await service(cancellation)).Events.Patch(GoogleEventShapes.PatchFrom(before, zone), calendarId, eventId);
        request.SendUpdates = EventsResource.PatchRequest.SendUpdatesEnum.None;
        await Run(() => request.ExecuteAsync(cancellation), "put the event back");
    }

    public async Task DeleteAsync(string calendarId, string eventId, CancellationToken cancellation)
    {
        var request = (await service(cancellation)).Events.Delete(calendarId, eventId);
        request.SendUpdates = EventsResource.DeleteRequest.SendUpdatesEnum.None;
        try
        {
            await Run(() => request.ExecuteAsync(cancellation), "delete the event");
        }
        catch (EventCalendarException failure) when (failure.InnerException is Google.GoogleApiException { HttpStatusCode: HttpStatusCode.NotFound or HttpStatusCode.Gone })
        {
            throw new EventGoneException();
        }
    }

    private static async Task<T> Run<T>(Func<Task<T>> call, string what)
    {
        try
        {
            return await call();
        }
        catch (Google.GoogleApiException failure)
        {
            throw new EventCalendarException($"Google Calendar wouldn’t {what} ({(int)failure.HttpStatusCode}).", failure);
        }
        catch (HttpRequestException failure)
        {
            throw new EventCalendarException($"Google Calendar couldn’t be reached to {what}.", failure);
        }
    }
}
