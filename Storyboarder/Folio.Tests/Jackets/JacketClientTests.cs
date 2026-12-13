using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Folio.Infrastructure.Configuration;
using Folio.Infrastructure.External;
using Folio.Tests.Support;
using Xunit;

namespace Folio.Tests.Jackets;

// The two clients' halves of a jacket: Claude writes the brief and reads the lettering back; Gemini paints
// it, lettered on the jacket model or wordless.
public class JacketClientTests
{
    private static readonly byte[] Png = [137, 80, 78, 71, 9, 9];

    private static (GeminiImageClient Client, FakeHttpMessageHandler Handler) Gemini()
    {
        var handler = new FakeHttpMessageHandler();
        var options = Options.Create(new GeminiOptions
        {
            ApiKey = "key", Model = "gemini-2.5-flash-image", JacketModel = "gemini-3-pro-image",
        });
        return (new GeminiImageClient(new HttpClient(handler), options), handler);
    }

    private static (ClaudeAnalysisClient Client, FakeHttpMessageHandler Handler) Claude()
    {
        var handler = new FakeHttpMessageHandler();
        var options = Options.Create(new ClaudeOptions
        {
            ApiKey = "test-key", Model = "test-model", FastModel = "test-fast-model", MaxTokens = 256,
        });
        return (new ClaudeAnalysisClient(new HttpClient(handler), options), handler);
    }

    private static string ImageReply() => JsonSerializer.Serialize(new
    {
        candidates = new[]
        {
            new { content = new { parts = new[] { new { inlineData = new { mimeType = "image/png", data = Convert.ToBase64String(Png) } } } } },
        },
    });

    private static string Reply(string text)
    {
        var builder = new StringBuilder();
        void Event(string name, string data) => builder.Append("event: ").Append(name).Append("\ndata: ").Append(data).Append("\n\n");
        Event("message_start", "{\"type\":\"message_start\",\"message\":{\"role\":\"assistant\",\"content\":[]}}");
        Event("content_block_start", "{\"type\":\"content_block_start\",\"index\":0,\"content_block\":{\"type\":\"text\",\"text\":\"\"}}");
        Event("content_block_delta", "{\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"text_delta\",\"text\":" + JsonSerializer.Serialize(text) + "}}");
        Event("content_block_stop", "{\"type\":\"content_block_stop\",\"index\":0}");
        Event("message_delta", "{\"type\":\"message_delta\",\"delta\":{\"stop_reason\":\"end_turn\"}}");
        Event("message_stop", "{\"type\":\"message_stop\"}");
        return builder.ToString();
    }

    [Fact]
    public async Task ALetteredJacketGoesToTheJacketModelWithItsTitleToSpell()
    {
        var (client, handler) = Gemini();
        handler.EnqueueOk(ImageReply());

        var image = await client.GenerateJacket("The Salt Line", "A quiet prize-list painting.", lettered: true, CancellationToken.None);

        Assert.Equal(Png, image);
        Assert.Contains("gemini-3-pro-image:generateContent", handler.Requests[0].RequestUri!.AbsoluteUri);
        var body = Regex.Unescape(handler.RequestBodies[0]);
        Assert.Contains("A quiet prize-list painting.", body);
        Assert.Contains("\"The Salt Line\"", body);
        Assert.Contains("exactly", body);
        Assert.Contains("2:3", body);
    }

    [Fact]
    public async Task AWordlessJacketNamesNoTitleAndAsksForNoText()
    {
        var (client, handler) = Gemini();
        handler.EnqueueOk(ImageReply());

        await client.GenerateJacket("The Salt Line", "A quiet prize-list painting.", lettered: false, CancellationToken.None);

        Assert.Contains("gemini-3-pro-image:generateContent", handler.Requests[0].RequestUri!.AbsoluteUri);
        var body = Regex.Unescape(handler.RequestBodies[0]);
        Assert.DoesNotContain("The Salt Line", body);
        Assert.Contains("no text", body);
    }

    [Fact]
    public async Task TheBriefIsWrittenFromTheBooksFrameWithoutTheManuscript()
    {
        var (client, handler) = Claude();
        handler.EnqueueOk(Reply("{\"brief\":\"An airport bestseller: headlights in the rain.\"}"));

        var brief = await client.WriteJacketBrief(
            "Nine Minutes to Halden", "Thriller", "A signaller has nine minutes.", "The synopsis.", CancellationToken.None);

        Assert.Equal("An airport bestseller: headlights in the rain.", brief);
        var body = Regex.Unescape(handler.RequestBodies[0]);
        Assert.Contains("Thriller", body);
        Assert.Contains("A signaller has nine minutes.", body);
        Assert.Contains("The synopsis.", body);
        Assert.Contains("test-fast-model", body);
    }

    [Fact]
    public async Task AnUnreadableBriefIsEmpty()
    {
        var (client, handler) = Claude();
        handler.EnqueueOk(Reply("no idea"));

        Assert.Equal(string.Empty, await client.WriteJacketBrief("T", "G", "L", "S", CancellationToken.None));
    }

    [Fact]
    public async Task TheLetteringIsReadOffTheJacketItself()
    {
        var (client, handler) = Claude();
        handler.EnqueueOk(Reply("{\"lettering\":\"THE SALT LINE\"}"));

        var lettering = await client.ReadJacketLettering(Png, CancellationToken.None);

        Assert.Equal("THE SALT LINE", lettering);
        var body = handler.RequestBodies[0];
        Assert.Contains(Convert.ToBase64String(Png), body);
        Assert.Contains("\"type\":\"image\"", body);
        Assert.Contains("image/png", body);
    }
}
