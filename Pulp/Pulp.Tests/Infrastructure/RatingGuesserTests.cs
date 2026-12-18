using System.Net;
using System.Text;
using System.Text.Json;
using Pulp.Domain.Core;
using Pulp.Infrastructure.Catalogue;
using Storyworthtelling.Voice;

namespace Pulp.Tests.Infrastructure;

/// <summary>
/// Claude's guess at a title's US rating when no published one was found (D374): the fast tier, the
/// shared vault key read live, only the title's name, year and kind sent, the answer read into Pulp's
/// two systems and marked a guess; every failure is unrated, never a throw. Invented titles and key.
/// </summary>
public class RatingGuesserTests
{
    private const string FastTier = "fast-tier-example";

    private readonly RecordingHandler handler = new();
    private readonly RecordingHealthSink health = new();
    private readonly VoiceOptions options = new() { ApiKey = "invented-claude-key", Model = "strong-tier-example", FastModel = FastTier };

    private ClaudeRatingGuesser Guesser() => new(new HttpClient(handler), new LiveOptions<VoiceOptions>(() => options), health);

    private static readonly RatingQuestion Harbour = new("Harbour of Small Hours", 2023, TitleKind.Film);

    private static string Reply(string text) =>
        JsonSerializer.Serialize(new { content = new[] { new { type = "text", text } }, stop_reason = "end_turn" });

    [Fact]
    public async Task AnAnswerIsReadAsAGuess()
    {
        handler.Enqueue(HttpStatusCode.OK, Reply("{\"rating\":\"PG-13\"}"));

        var guess = await Guesser().GuessAsync(Harbour, CancellationToken.None);

        Assert.Equal(RatingGuessOutcome.Guessed, guess.Outcome);
        Assert.Equal("PG-13", guess.Rating.Code);
        Assert.True(guess.Rating.IsGuess);
    }

    [Fact]
    public async Task TheRequestSendsOnlyTheTitleOnTheFastTier()
    {
        handler.Enqueue(HttpStatusCode.OK, Reply("{\"rating\":\"TV-14\"}"));

        await Guesser().GuessAsync(new RatingQuestion("Kettle & Crumb", 2021, TitleKind.Show), CancellationToken.None);

        var body = Assert.Single(handler.Bodies);
        using var document = JsonDocument.Parse(body);
        Assert.Equal(FastTier, document.RootElement.GetProperty("model").GetString());
        var user = document.RootElement.GetProperty("messages")[0].GetProperty("content").ToString();
        Assert.Contains("Kettle & Crumb", user);
        Assert.Contains("2021", user);
        Assert.Contains("show", user);
    }

    [Theory]
    [InlineData("{\"rating\":\"\"}")]
    [InlineData("{\"rating\":\"Approved\"}")]
    [InlineData("I am not sure.")]
    public async Task NoUsableAnswerIsUnrated(string text)
    {
        handler.Enqueue(HttpStatusCode.OK, Reply(text));

        var guess = await Guesser().GuessAsync(Harbour, CancellationToken.None);

        Assert.False(guess.Rating.IsRated);
        Assert.NotEqual(RatingGuessOutcome.Guessed, guess.Outcome);
    }

    [Fact]
    public async Task NoKeyAsksNothing()
    {
        options.ApiKey = string.Empty;

        var guess = await Guesser().GuessAsync(Harbour, CancellationToken.None);

        Assert.Equal(RatingGuessOutcome.NoKey, guess.Outcome);
        Assert.Empty(handler.Bodies);
    }

    [Fact]
    public async Task ARefusedKeyIsReportedAndUnrated()
    {
        handler.Enqueue(HttpStatusCode.Unauthorized, "{\"type\":\"error\",\"error\":{\"type\":\"authentication_error\",\"message\":\"invalid x-api-key\"}}");

        var guess = await Guesser().GuessAsync(Harbour, CancellationToken.None);

        Assert.Equal(RatingGuessOutcome.Rejected, guess.Outcome);
        Assert.False(guess.Rating.IsRated);
        Assert.Contains("claude", health.Failing);
    }

    [Fact]
    public async Task AnUnreachableServiceIsUnrated()
    {
        handler.Throw(new HttpRequestException("no route"));

        var guess = await Guesser().GuessAsync(Harbour, CancellationToken.None);

        Assert.Equal(RatingGuessOutcome.Unavailable, guess.Outcome);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> responses = new();

        public List<string> Bodies { get; } = [];

        public void Enqueue(HttpStatusCode status, string body) =>
            responses.Enqueue(() => new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });

        public void Throw(Exception exception) => responses.Enqueue(() => throw exception);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Bodies.Add(request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken));
            return responses.Dequeue()();
        }
    }
}
