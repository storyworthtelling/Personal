using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Remarkable.Tests.Support;

namespace Storyworthtelling.Remarkable.Tests;

// The owner asked for what the cloud actually says when it refuses a call. Every value here is invented: the hashes are
// runs of one hex digit, the tokens are made-up strings shaped like the real thing, and the address is at example.com.
public class RemarkableReplyTests
{
    private static readonly string Hash = new('a', 64);
    private const string Jwt = "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJpbnZlbnRlZCJ9.c2lnbmF0dXJlLWludmVudGVk";
    private const string DeviceToken = "device-token-invented-0001";
    private static readonly string DocId = new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11).ToString();

    private static HttpResponseMessage Refusal(HttpStatusCode status, string body, string method = "GET", string url = "https://internal.cloud.remarkable.com/sync/v3/files/")
    {
        var request = new HttpRequestMessage(new HttpMethod(method), url.EndsWith('/') ? url + Hash : url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", DeviceToken);
        return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "text/plain"), RequestMessage = request };
    }

    [Theory]
    [InlineData("/sync/v3/files/HASH", "/sync/v3/files/{hash}")]
    [InlineData("/doc/v2/files/GUID", "/doc/v2/files/{id}")]
    [InlineData("/doc/v2/files/doc-1", "/doc/v2/files/{id}")]
    [InlineData("/doc/v2/files", "/doc/v2/files")]
    [InlineData("/sync/v3/root", "/sync/v3/root")]
    [InlineData("/token/json/2/user/new", "/token/json/2/user/new")]
    public void ARouteKeepsItsShapeButNotItsIdsOrHashes(string path, string expected) =>
        Assert.Equal(expected, RemarkableReply.Route(path.Replace("HASH", Hash).Replace("GUID", DocId)));

    [Fact]
    public void HashesTokensAndAddressesAreRedacted()
    {
        var text = $"hash {Hash} token {Jwt} auth Bearer {DeviceToken} owner someone@example.com id {DocId}";

        var redacted = RemarkableReply.Redact(text);

        Assert.Equal("hash {hash} token {token} auth Bearer {token} owner {email} id {id}", redacted);
    }

    [Fact]
    public void ARefusedReplyCarriesTheMethodRouteStatusHeadersAndBody()
    {
        var response = Refusal(HttpStatusCode.BadRequest, $"unexpected header 'rm-filename' on {Hash}\n(see docs)");
        response.ReasonPhrase = "Bad Request";
        response.Headers.Add("x-goog-generation", "17");
        response.Headers.Add("rm-trace", "trace-invented");
        response.Headers.Add("x-auth-token", "secret-invented");
        response.Headers.Add("set-cookie", "session=secret-invented");
        response.Headers.Date = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);

        var reply = RemarkableReply.Describe(response, $"unexpected header 'rm-filename' on {Hash}\n(see docs)");

        Assert.StartsWith("HTTP 400 Bad Request [GET /sync/v3/files/{hash}] headers{", reply);
        Assert.Contains("x-goog-generation: 17", reply);
        Assert.Contains("rm-trace: trace-invented", reply);
        Assert.Contains("content-type: text/plain; charset=utf-8", reply);
        Assert.Contains("x-auth-token", reply);
        Assert.Contains("set-cookie", reply);
        Assert.Contains("date", reply);
        Assert.DoesNotContain("secret-invented", reply);
        Assert.EndsWith("body \"unexpected header 'rm-filename' on {hash} (see docs)\"", reply);
        Assert.DoesNotContain(Hash, reply);
        Assert.DoesNotContain(DeviceToken, reply);
    }

    [Fact]
    public void ARefusalSaysWhichMethodsTheRouteAllows()
    {
        var response = Refusal(HttpStatusCode.MethodNotAllowed, "", url: "https://internal.cloud.remarkable.com/doc/v2/files");
        response.Content.Headers.Allow.Add("POST");
        response.Content.Headers.Allow.Add("OPTIONS");

        var reply = RemarkableReply.Describe(response, "");

        Assert.StartsWith("HTTP 405 Method Not Allowed [GET /doc/v2/files; allows POST, OPTIONS]", reply);
        Assert.EndsWith("body empty", reply);
    }

    [Fact]
    public void ALongBodyIsCutAfterRedaction()
    {
        var body = new string('z', 2000);

        var reply = RemarkableReply.Describe(Refusal(HttpStatusCode.BadGateway, body), body);

        Assert.Contains("body \"" + new string('z', RemarkableReply.MaxBody) + "…\"", reply);
        Assert.DoesNotContain(new string('z', RemarkableReply.MaxBody + 1), reply);
    }

    [Fact]
    public void AReplyNeverCarriesTheMarksThatSplitARecordedError()
    {
        var body = $"one{PlainError.LogOnlyMark}two ← three";

        var reply = RemarkableReply.Describe(Refusal(HttpStatusCode.BadRequest, body), body);

        Assert.DoesNotContain(PlainError.LogOnlyMark.Trim(), reply);
        Assert.DoesNotContain("←", reply);
    }

    [Fact]
    public async Task ARefusedSyncReadIsLoggedWithWhatTheCloudSaid()
    {
        var lines = new List<(bool Problem, string Line)>();
        var refusal = Refusal(HttpStatusCode.BadRequest, $"unexpected header: rm-filename (blob {Hash})");
        var handler = new RecordingHandler(
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"{{\"hash\":\"{Hash}\",\"generation\":3}}") },
            refusal);
        var sync = new RemarkableSyncClient(new HttpClient(handler), new StubAuthProvider(Jwt), (problem, line) => lines.Add((problem, line)));

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => sync.ListAsync());

        var line = Assert.Single(lines, entry => entry.Problem).Line;
        Assert.StartsWith("REMARKABLE sync get root index: HTTP 400 Bad Request [GET /sync/v3/files/{hash}]", line);
        Assert.Contains("body \"unexpected header: rm-filename (blob {hash})\"", line);
        Assert.DoesNotContain(Hash, line);
        Assert.DoesNotContain(Jwt, line);
        Assert.Contains("unexpected header: rm-filename", failure.Message);
        Assert.Contains("400", PlainError.Describe(failure));
        Assert.DoesNotContain("rm-filename", PlainError.Describe(failure));
    }

    [Fact]
    public async Task ARefusedUploadLogsTheReplyButNeverTheTitle()
    {
        var lines = new List<(bool Problem, string Line)>();
        var response = new HttpResponseMessage(HttpStatusCode.MethodNotAllowed) { Content = new StringContent("{\"message\":\"method not allowed on this route\"}") };
        var client = new RemarkableStorageClient(new HttpClient(new RecordingHandler(response)), new StubAuthProvider(Jwt), trail: (problem, line) => lines.Add((problem, line)));

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => client.Upload("A private title", [1, 2, 3], null, CancellationToken.None));

        var line = Assert.Single(lines, entry => entry.Problem).Line;
        Assert.StartsWith("REMARKABLE document-route upload: HTTP 405 Method Not Allowed [POST /doc/v2/files]", line);
        Assert.Contains("method not allowed on this route", line);
        Assert.DoesNotContain("private", line);
        Assert.DoesNotContain("private", failure.Message);
        Assert.DoesNotContain(Jwt, line);
    }

    [Fact]
    public async Task ARefusedTokenExchangeLogsTheReplyButNeverTheDeviceToken()
    {
        var lines = new List<(bool Problem, string Line)>();
        var response = new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent($"invalid device token {DeviceToken} for someone@example.com") };
        var auth = new RemarkableAuthService(
            new HttpClient(new RecordingHandler(response)),
            Microsoft.Extensions.Options.Options.Create(new RemarkableOptions { DeviceToken = DeviceToken }),
            trail: (problem, line) => lines.Add((problem, line)));

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => auth.GetUserToken(CancellationToken.None));

        var line = Assert.Single(lines, entry => entry.Problem).Line;
        Assert.StartsWith("REMARKABLE auth user token: HTTP 401 Unauthorized [POST /token/json/2/user/new]", line);
        Assert.Contains("{email}", line);
        Assert.Equal(HttpStatusCode.Unauthorized, failure.StatusCode);
        Assert.Contains("[POST /token/json/2/user/new]", failure.Message);
        foreach (var text in new[] { line, failure.Message })
        {
            Assert.DoesNotContain(DeviceToken, text);
            Assert.DoesNotContain("example.com", text);
        }
    }

    [Fact]
    public async Task ARefusedRegistrationCarriesTheReplyButNeverTheCode()
    {
        var response = new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("{\"error\":\"code expired\"}") };
        var client = new RemarkableRegistrationClient(new HttpClient(new RecordingHandler(response)));

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => client.Register("abcdwxyz"));

        Assert.Contains("[POST /token/json/2/device/new]", failure.Message);
        Assert.Contains("code expired", failure.Message);
        Assert.DoesNotContain("abcdwxyz", failure.Message);
    }
}
