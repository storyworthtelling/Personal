using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Foreword.Domain.Document;
using Foreword.Infrastructure.Handwriting;
using Foreword.Infrastructure.ReadBack;
using Xunit;

namespace Foreword.Tests.ReadBack;

public class ChecklistReadBackStoreTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("checklist-shown").FullName;

    private string FilePath => Path.Combine(folder, "checklist-shown.json");

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private static readonly ChecklistShown Page = new(
        new DateOnly(2026, 6, 1), [new ChecklistLine("t1", "Call the plumber", false), new ChecklistLine("c1", "Empty the dishwasher", true)]);

    [Fact]
    public void ThePageShownIsReadBackForItsOwnDayOnly()
    {
        new ChecklistShownFile(FilePath).Shown(Page);

        var book = new ChecklistShownFile(FilePath);

        Assert.Equal(Page.Lines, book.ShownOn(Page.Date)!.Lines);
        Assert.Null(book.ShownOn(Page.Date.AddDays(1)));
    }

    [Fact]
    public void AFileThatWillNotReadIsNoPage()
    {
        File.WriteAllText(FilePath, "not json");

        Assert.Null(new ChecklistShownFile(FilePath).ShownOn(Page.Date));
    }

    [Fact]
    public void NoFileIsNoPage() => Assert.Null(new ChecklistShownFile(FilePath).ShownOn(Page.Date));

    [Fact]
    public async Task TheReaderSendsTheNumberedLinesAndAsksOnlyForClearTicks()
    {
        string? body = null;
        var reader = new ClaudeChecklistTickReader(
            new HttpClient(new StubHandler(request =>
            {
                body = request.Content!.ReadAsStringAsync().Result;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($$"""{"content":[{"type":"text","text":{{JsonSerializer.Serialize("""{"checked":[2]}""")}}}]}"""),
                };
            })),
            Options.Create(new AnthropicOptions { ApiKey = "key", Model = "m" }));

        var reply = await reader.ReadAsync([37, 80, 68, 70], ChecklistTicks.Question(Page), CancellationToken.None);

        Assert.Equal(["c1"], ChecklistTicks.Parse(reply, Page).Select(line => line.Id));
        Assert.Contains("2. Empty the dishwasher", body);
        Assert.Contains("Checklist", body);
        Assert.Contains("clearly", body);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
