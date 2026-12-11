using Codex.Domain.Post;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Codex.Infrastructure.Calendar;

/// <summary>
/// How long a drive takes, from Google's Routes API. Asked only for the duration, with the household's Maps key read live
/// from the vault. Every failure (no key, a refused key, no network, a reply that is not a route) is simply no answer:
/// an unknown drive is never a conflict. A pair is asked once per process, whatever the case it is spelled in, so a day
/// with two events at the same two fields costs one request.
/// </summary>
public sealed class RoutesDriveTimes(HttpClient http, Func<string?> apiKey, Func<DateTimeOffset> clock)
{
    private const string Endpoint = "https://routes.googleapis.com/directions/v2:computeRoutes";
    private readonly Dictionary<(string, string), int?> remembered = [];

    public async Task<int?> MinutesAsync(string from, string to, DateTimeOffset arriveBy, CancellationToken cancellation)
    {
        var key = apiKey();
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        var pair = (from.Trim().ToLowerInvariant(), to.Trim().ToLowerInvariant());
        if (remembered.TryGetValue(pair, out var known))
        {
            return known;
        }

        var minutes = await AskAsync(from, to, arriveBy, key, cancellation);
        remembered[pair] = minutes;
        return minutes;
    }

    private async Task<int?> AskAsync(string from, string to, DateTimeOffset arriveBy, string key, CancellationToken cancellation)
    {
        try
        {
            var body = new JsonObject
            {
                ["origin"] = new JsonObject { ["address"] = from },
                ["destination"] = new JsonObject { ["address"] = to },
                ["travelMode"] = "DRIVE",
            };

            // Traffic for the hour it will be driven, when that is still ahead: the API refuses a departure in the past.
            var leaving = arriveBy - TimeSpan.FromMinutes(30);
            if (leaving > clock())
            {
                body["routingPreference"] = "TRAFFIC_AWARE";
                body["departureTime"] = leaving.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint) { Content = JsonContent.Create(body) };
            request.Headers.Add("X-Goog-Api-Key", key);
            request.Headers.Add("X-Goog-FieldMask", "routes.duration");
            using var response = await http.SendAsync(request, cancellation);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var reply = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellation));
            var duration = reply?["routes"]?[0]?["duration"]?.GetValue<string>();
            if (duration is null || !duration.EndsWith('s') || !double.TryParse(duration[..^1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds))
            {
                return null;
            }

            return (int)Math.Ceiling(seconds / 60);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException or FormatException or TaskCanceledException)
        {
            return null;
        }
    }
}

/// <summary>The parents' days and the drives, put together for the clash check. A parent calendar that can't be read is left out, not counted busy.</summary>
public sealed class HouseholdClashSources(IEventCalendar calendar, IReadOnlyList<string> parentCalendarIds, Func<string, string, DateTimeOffset, CancellationToken, Task<int?>>? drive) : IClashSources
{
    public async Task<IReadOnlyList<IReadOnlyList<ExistingEvent>>> ParentDaysAsync(DateOnly day, TimeZoneInfo zone, CancellationToken cancellation)
    {
        var days = new List<IReadOnlyList<ExistingEvent>>();
        foreach (var id in parentCalendarIds)
        {
            try
            {
                days.Add(await calendar.EventsOnAsync(id, day, zone, cancellation));
            }
            catch (EventCalendarException)
            {
                // Not read, so not counted.
            }
        }

        return days;
    }

    public Task<int?> DriveMinutesAsync(string from, string to, DateTimeOffset arriveBy, CancellationToken cancellation) =>
        drive is null ? Task.FromResult<int?>(null) : drive(from, to, arriveBy, cancellation);
}
