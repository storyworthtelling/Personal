using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Index.Domain.External;
using Index.Tests.Support;
using Storyworthtelling.Pipeline;
using Xunit;

namespace Index.Tests.External;

/// <summary>
/// Log loop, week of 2026-10-20: connecting a bank never finished. Coming back from Chrome, the check for a finished
/// session failed on its first network error and ended the attempt, and nothing said how Plaid's session had gone.
/// The check now rides out a dropped connection, and how each session ended is read in words and codes only, never
/// the bank's name.
/// </summary>
public class PlaidLinkProgressTests
{
    private static readonly BackoffScheduler Backoff = new(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(8));

    private static (Index.Infrastructure.External.PlaidClient Client, FakeHttpMessageHandler Handler) Create()
    {
        var handler = new FakeHttpMessageHandler();
        var client = new Index.Infrastructure.External.PlaidClient(
            new HttpClient(handler), Microsoft.Extensions.Options.Options.Create(new Index.Infrastructure.Configuration.PlaidOptions
            {
                ClientId = "client-invented", Secret = "secret-invented", Environment = "sandbox",
            }));
        return (client, handler);
    }

    [Fact]
    public async Task ADroppedConnectionWhileCheckingIsNotTheEndOfTheCheck()
    {
        var (client, handler) = Create();
        handler.EnqueueFailure(new HttpRequestException("Connection failure", new IOException("Software caused connection abort")));
        handler.EnqueueFailure(new HttpRequestException("Connection failure", new SocketException((int)SocketError.HostNotFound)));
        handler.EnqueueOk("""
        { "link_sessions": [ { "results": { "item_add_results": [
          { "public_token": "public-sandbox-7", "institution": { "name": "Redwood Bank" } } ] } } ] }
        """);

        var result = await client.PollLinkResultAsync("link-sandbox-abc", 6, Backoff, (_, _) => Task.CompletedTask, CancellationToken.None);

        Assert.Equal("public-sandbox-7", result!.PublicToken);
    }

    [Fact]
    public async Task EveryAttemptFailingOnTheNetworkStillSaysSo()
    {
        var (client, handler) = Create();
        for (var i = 0; i < 3; i++)
            handler.EnqueueFailure(new HttpRequestException("Connection failure", new IOException("Unable to resolve host")));

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.PollLinkResultAsync("link-sandbox-abc", 3, Backoff, (_, _) => Task.CompletedTask, CancellationToken.None));
    }

    [Fact]
    public async Task APlaidRefusalIsNotRetriedAsIfItWereTheNetwork()
    {
        var (client, handler) = Create();
        handler.Enqueue(HttpStatusCode.BadRequest, """{ "error_type": "INVALID_INPUT", "error_code": "INVALID_LINK_TOKEN", "error_message": "x" }""");

        await Assert.ThrowsAnyAsync<Exception>(() =>
            client.PollLinkResultAsync("link-sandbox-abc", 4, Backoff, (_, _) => Task.CompletedTask, CancellationToken.None));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public void ASessionLeftAtTheBanksSignInSaysWhereItStopped()
    {
        using var document = JsonDocument.Parse("""
        { "link_sessions": [
          { "link_session_id": "session-invented-1", "started_at": "2026-10-18T17:58:40Z",
            "events": [
              { "event_name": "OPEN", "event_metadata": { "view_name": "CONSENT" } },
              { "event_name": "SELECT_INSTITUTION", "event_metadata": { "institution_name": "Redwood Bank", "view_name": "SELECT_INSTITUTION" } },
              { "event_name": "OPEN_OAUTH", "event_metadata": { "view_name": "OAUTH" } } ] } ] }
        """);

        var progress = PlaidLinkProgress.Read(document.RootElement);

        Assert.Equal("1 session; latest not finished; events OPEN, SELECT_INSTITUTION, OPEN_OAUTH; last view OAUTH", progress.Line());
        Assert.DoesNotContain("Redwood", progress.Line());
        Assert.DoesNotContain("session-invented", progress.Line());
    }

    [Fact]
    public void ASessionThatEndedWithAnErrorNamesItsCodeAndStatus()
    {
        using var document = JsonDocument.Parse("""
        { "link_sessions": [
          { "finished_at": "2026-10-18T18:04:00Z",
            "exit": { "error": { "error_type": "ITEM_ERROR", "error_code": "INSTITUTION_NOT_RESPONDING", "error_message": "the bank said something" },
                      "metadata": { "status": "requires_credentials", "institution": { "name": "Redwood Bank" } } } } ] }
        """);

        var line = PlaidLinkProgress.Read(document.RootElement).Line();

        Assert.Equal("1 session; latest finished; exit status requires_credentials; error ITEM_ERROR INSTITUTION_NOT_RESPONDING", line);
    }

    [Fact]
    public void NoSessionMeansPlaidsPageWasNeverOpened()
    {
        using var document = JsonDocument.Parse("""{ "link_sessions": [] }""");

        Assert.Equal("no session yet", PlaidLinkProgress.Read(document.RootElement).Line());
    }

    [Fact]
    public void AnythingThatIsNotACodeIsLeftOut()
    {
        using var document = JsonDocument.Parse("""
        { "link_sessions": [ { "events": [ { "event_name": "Redwood Bank 555-0142" } ] } ] }
        """);

        Assert.Equal("1 session; latest not finished; events ?", PlaidLinkProgress.Read(document.RootElement).Line());
    }
}
