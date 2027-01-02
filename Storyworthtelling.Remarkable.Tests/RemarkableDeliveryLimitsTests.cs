using System.Net;
using Microsoft.Extensions.Options;
using Storyworthtelling.Remarkable.Tests.Support;
using Storyworthtelling.Voice;
using Storyworthtelling.Voice.Health;

namespace Storyworthtelling.Remarkable.Tests;

// The safety limits every app's delivery shares (audit 01 §11). They lived in Folio alone, so Foreword, Index,
// Constitution and Plate would hold a 173 MB report in memory twice and try again after running out.
public class RemarkableDeliveryLimitsTests
{
    [Fact]
    public void TheLimitsAreTheTabletsAndOneTimeoutForEveryHead()
    {
        Assert.Equal(300_000_000, RemarkableLimits.MaxBytes);
        Assert.Equal(TimeSpan.FromMinutes(5), RemarkableLimits.Timeout);
    }

    [Theory]
    [InlineData(300_000_000, false)]
    [InlineData(300_000_001, true)]
    public void AFileOverTheLimitIsRefusedBeforeItIsRead(long bytes, bool refused) =>
        Assert.Equal(refused, RemarkableLimits.TooLarge(bytes) is not null);

    [Fact]
    public void ARefusalSaysWhyInPlainWords()
    {
        Assert.Equal(
            "the PDF is 373 MB, over the tablet’s 300 MB limit",
            RemarkableLimits.TooLarge(373_000_000)!.Sentence);
        Assert.Equal(
            "the reMarkable’s cloud won’t take a PDF this large (214 MB)",
            new RemarkableRefusedException(RemarkableRefusal.CloudTooLarge, 214_000_000).Sentence);
        Assert.Equal(
            "the phone ran out of memory sending it (173 MB)",
            new RemarkableRefusedException(RemarkableRefusal.OutOfMemory, 173_000_000).Sentence);
    }

    [Fact]
    public async Task AnOversizedUploadSendsNothing()
    {
        var handler = new RecordingHandler();
        var client = new RemarkableStorageClient(new HttpClient(handler), new StubAuthProvider());

        var refused = await Assert.ThrowsAsync<RemarkableRefusedException>(
            () => client.Upload("Big", Stream.Null, RemarkableLimits.MaxBytes + 1, null, CancellationToken.None));

        Assert.Equal(RemarkableRefusal.TooLarge, refused.Reason);
        Assert.Empty(handler.Requests);
    }

    // Over 100 MB is past what the web app is documented to take, so the cloud may say no itself.
    [Fact]
    public async Task TheCloudsOwnSizeRefusalIsFinal()
    {
        var client = new RemarkableStorageClient(
            new HttpClient(new RecordingHandler(new HttpResponseMessage(HttpStatusCode.RequestEntityTooLarge))), new StubAuthProvider());

        var refused = await Assert.ThrowsAsync<RemarkableRefusedException>(
            () => client.Upload("Report", [1, 2, 3], null, CancellationToken.None));

        Assert.Equal(RemarkableRefusal.CloudTooLarge, refused.Reason);
    }

    [Theory]
    [InlineData(100_000_000, 5, 5, true)]
    [InlineData(214_000_000, 30, 1, true)]
    [InlineData(214_000_000, 30, 2, false)]
    public void AVeryLargePdfIsGivenLongerAndFewerTries(long bytes, int minutes, int failures, bool again)
    {
        Assert.Equal(TimeSpan.FromMinutes(minutes), RemarkableLimits.TimeoutFor(bytes));
        Assert.Equal(again, RemarkableLimits.WorthAnotherTry(bytes, failures));
    }

    [Fact]
    public async Task RunningOutOfMemoryIsARefusalNotARetry()
    {
        var client = new RemarkableStorageClient(
            new HttpClient(new ThrowingHandler(new InvalidOperationException("Failed to allocate a 90000016 byte allocation"))),
            new StubAuthProvider());

        var refused = await Assert.ThrowsAsync<RemarkableRefusedException>(
            () => client.Upload("Report", [1, 2, 3], null, CancellationToken.None));

        Assert.Equal(RemarkableRefusal.OutOfMemory, refused.Reason);
        Assert.IsType<InvalidOperationException>(refused.InnerException);
    }

    [Fact]
    public async Task AnyOtherFailureIsLeftAsItWas()
    {
        var client = new RemarkableStorageClient(
            new HttpClient(new ThrowingHandler(new HttpRequestException("connection reset"))), new StubAuthProvider());

        await Assert.ThrowsAsync<HttpRequestException>(
            () => client.Upload("Report", [1, 2, 3], null, CancellationToken.None));
    }

    [Fact]
    public async Task TheUploadHonoursCancellation()
    {
        var client = new RemarkableStorageClient(new HttpClient(new RecordingHandler()), new StubAuthProvider());
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.Upload("Report", [1], null, cancelled.Token));
    }

    [Fact]
    public async Task TheConnectionIsOneClientForAuthAndStorageAndReportsHealth()
    {
        var handler = new RecordingHandler(RecordingHandler.Ok(Jwt()), RecordingHandler.Ok());
        var health = new RecordingSink();
        var client = RemarkableConnection.Create(
            new HttpClient(handler), Options.Create(new RemarkableOptions { DeviceToken = "device" }), health);

        await client.Upload("Report", [1], null, CancellationToken.None);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Contains("token", handler.Requests[0].RequestUri!.ToString());
        Assert.Contains("doc/v2/files", handler.Requests[1].RequestUri!.ToString());
        Assert.Equal([RemarkableCredentialId.Value], health.Ok);
    }

    [Fact]
    public async Task ARePairIsReadLiveNotFromASnapshot()
    {
        var token = "first";
        var handler = new RecordingHandler(
            RecordingHandler.Ok(Jwt()), RecordingHandler.Ok(), RecordingHandler.Ok(Jwt()), RecordingHandler.Ok());
        var client = RemarkableConnection.Create(
            new HttpClient(handler), new LiveOptions<RemarkableOptions>(() => new RemarkableOptions { DeviceToken = token }));

        await client.Upload("One", [1], null, CancellationToken.None);
        token = "second";
        await client.Upload("Two", [1], null, CancellationToken.None);

        var exchanges = handler.Requests.Where(r => r.RequestUri!.ToString().Contains("token")).ToList();
        Assert.Equal(2, exchanges.Count);
        Assert.Equal("second", exchanges[1].Headers.Authorization!.Parameter);
    }

    // A JWT whose payload expires far in the future, so the exchange is cached.
    private static string Jwt()
    {
        static string Part(string json) =>
            Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return $"{Part("{\"alg\":\"none\"}")}.{Part("{\"sub\":\"u\",\"exp\":4102444800}")}.sig";
    }

    private sealed class ThrowingHandler(Exception failure) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw failure;
    }

    private sealed class RecordingSink : ICredentialHealthSink
    {
        public List<string> Ok { get; } = [];
        public void MarkOk(string credentialId) => Ok.Add(credentialId);
        public void MarkFailing(string credentialId, string message) { }
    }
}
