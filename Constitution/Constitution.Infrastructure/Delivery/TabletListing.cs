using System.Net;

namespace Constitution.Infrastructure.Delivery;

/// <summary>
/// Whether the tablet's cloud said it does not offer the document listing at all (405 MethodNotAllowed, 404 NotFound, or 501). That is an answer about the
/// endpoint, not a failure of this delivery, and it will not change on a retry, so a delivery that looked a title up first goes on without it
/// rather than uploading nothing for ever. Any other failure (no network, a refused key, a timeout) is still a failure.
/// </summary>
public static class TabletListing
{
    public static bool IsUnsupported(Exception? failure) =>
        failure is HttpRequestException { StatusCode: HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotImplemented or HttpStatusCode.NotFound };
}
