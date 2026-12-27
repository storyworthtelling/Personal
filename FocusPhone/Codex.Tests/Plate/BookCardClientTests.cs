using System.Net;
using System.Text;
using Codex.Infrastructure.Plate;
using Microsoft.Extensions.Options;
using Storyworthtelling.Voice;
using Storyworthtelling.Voice.Claude;
using Xunit;

namespace Codex.Tests.Plate;

public class BookCardClientTests
{
    private const string Card = "{\"title\":\"The Saltmarsh Bell\",\"author\":\"Mara Lind\",\"genre\":\"Fantasy\",\"series\":\"\",\"shared\":false}";

    [Fact]
    public async Task ACoverAndATitlePageAreSentTogetherAndReadBackAsACard()
    {
        var web = new FakeWeb(HttpStatusCode.OK, Card);

        var card = await Client(web).AskAsync([[1, 2], [3, 4]], ["Fantasy", "History"], CancellationToken.None);

        Assert.Equal(("The Saltmarsh Bell", "Mara Lind", "Fantasy"), (card!.Title, card.Author, card.Genre));
        Assert.Contains(Convert.ToBase64String([1, 2]), web.Sent);
        Assert.Contains(Convert.ToBase64String([3, 4]), web.Sent);
        Assert.Contains("History", web.Sent);
        Assert.Contains(ClaudeModels.Fast, web.Sent);
    }

    [Fact]
    public async Task ARefusalGivesNoCardAndALineThatSaysNothingOfTheBook()
    {
        var lines = new List<string>();

        Assert.Null(await Client(new FakeWeb(HttpStatusCode.TooManyRequests, ""), log: lines.Add).AskAsync([[1]], [], CancellationToken.None));
        Assert.Contains("book-card", Assert.Single(lines));
    }

    [Fact]
    public async Task WithNoKeyNothingIsSent()
    {
        var web = new FakeWeb(HttpStatusCode.OK, Card);

        Assert.Null(await Client(web, key: "").AskAsync([[1]], [], CancellationToken.None));
        Assert.Equal("", web.Sent);
    }

    private static BookCardClient Client(FakeWeb web, string key = "test", Action<string>? log = null) =>
        new(new HttpClient(web), Options.Create(new VoiceOptions { ApiKey = key }), log: log);

    private sealed class FakeWeb(HttpStatusCode status, string text) : HttpMessageHandler
    {
        public string Sent { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Sent = await request.Content!.ReadAsStringAsync(cancellationToken);
            var body = System.Text.Json.JsonSerializer.Serialize(new { content = new[] { new { type = "text", text } }, stop_reason = "end_turn" });
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
