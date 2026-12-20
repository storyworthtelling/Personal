using System.Net;
using System.Text;

namespace Index.Tests.Support;

// Records outgoing requests (and their bodies) and returns queued responses in order, so a test can
// drive the typed Plaid HttpClient through multiple calls and assert exactly what was sent.
public sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpResponseMessage>> responses = new();

    public List<HttpRequestMessage> Requests { get; } = [];
    public List<string> RequestBodies { get; } = [];

    public FakeHttpMessageHandler Enqueue(HttpStatusCode status, string body, string mediaType = "application/json")
    {
        responses.Enqueue(() => new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, mediaType)
        });
        return this;
    }

    /// <summary>The next request fails before any reply, as a dropped connection or a failed lookup does.</summary>
    public FakeHttpMessageHandler EnqueueFailure(Exception failure)
    {
        responses.Enqueue(() => throw failure);
        return this;
    }

    public FakeHttpMessageHandler EnqueueOk(string body) => Enqueue(HttpStatusCode.OK, body);

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        RequestBodies.Add(request.Content is null
            ? string.Empty
            : await request.Content.ReadAsStringAsync(cancellationToken));

        if (responses.Count == 0)
            throw new InvalidOperationException("No fake HTTP response was queued for this request.");

        return responses.Dequeue()();
    }
}
