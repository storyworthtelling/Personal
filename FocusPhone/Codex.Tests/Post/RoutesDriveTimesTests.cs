using System.Net;
using Codex.Infrastructure.Calendar;
using Xunit;

namespace Codex.Tests.Post;

public class RoutesDriveTimesTests
{
    private const string Url = "https://routes.googleapis.com/directions/v2:computeRoutes";
    private static readonly DateTimeOffset Now = new(2026, 9, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Arrive = new(2026, 9, 17, 21, 0, 0, TimeSpan.Zero);

    private static (RoutesDriveTimes Client, FakeHttpMessageHandler Handler) Make(string body, HttpStatusCode status = HttpStatusCode.OK, string? key = "k")
    {
        var handler = new FakeHttpMessageHandler();
        handler.Respond(Url, body, status: status);
        return (new RoutesDriveTimes(new HttpClient(handler), () => key, () => Now), handler);
    }

    [Fact]
    public async Task ADurationInSecondsBecomesMinutesRoundedUp()
    {
        var (client, _) = Make("{\"routes\":[{\"duration\":\"1201s\"}]}");

        Assert.Equal(21, await client.MinutesAsync("Field A", "Gym B", Arrive, default));
    }

    [Fact]
    public async Task TheRequestNamesBothPlacesAndAsksForOnlyTheDuration()
    {
        var (client, handler) = Make("{\"routes\":[{\"duration\":\"600s\"}]}");

        await client.MinutesAsync("Field A", "Gym B", Arrive, default);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("k", request.Headers.GetValues("X-Goog-Api-Key").Single());
        Assert.Equal("routes.duration", request.Headers.GetValues("X-Goog-FieldMask").Single());
        var body = Assert.Single(handler.RequestBodies)!;
        Assert.Contains("Field A", body);
        Assert.Contains("Gym B", body);
        Assert.Contains("DRIVE", body);
    }

    [Fact]
    public async Task NoKeyAsksNothing()
    {
        var (client, handler) = Make("{}", key: null);

        Assert.Null(await client.MinutesAsync("A", "B", Arrive, default));
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "{}")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, "not json")]
    public async Task AnythingUnreadableIsNoAnswerNotAFailure(HttpStatusCode status, string body)
    {
        var (client, _) = Make(body, status);

        Assert.Null(await client.MinutesAsync("A", "B", Arrive, default));
    }

    [Fact]
    public async Task APairAskedTwiceIsAskedOnce()
    {
        var (client, handler) = Make("{\"routes\":[{\"duration\":\"600s\"}]}");

        await client.MinutesAsync("A", "B", Arrive, default);
        await client.MinutesAsync("a", "b", Arrive.AddDays(1), default);

        Assert.Single(handler.Requests);
    }
}
