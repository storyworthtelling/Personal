using System.Net;
using System.Net.Sockets;
using Storyworthtelling.Voice.Health;
using Xunit;

namespace Storyworthtelling.Voice.Tests.Health;

/// <summary>
/// For a read that bills nothing and changes nothing (asking whether a session finished), a dropped connection is as
/// safe to try again as no connection at all; a reply from the server, refusal or not, is not the network.
/// </summary>
public class NetworkFailureTransientTests
{
    [Fact]
    public void NoNetworkIsTransient() =>
        Assert.True(NetworkFailure.IsTransient(new HttpRequestException("Connection failure", new IOException("Unable to resolve host"))));

    [Fact]
    public void ADroppedConnectionIsTransient() =>
        Assert.True(NetworkFailure.IsTransient(new HttpRequestException("Connection failure",
            new IOException("Software caused connection abort", new SocketException((int)SocketError.ConnectionAborted)))));

    [Fact]
    public void AReplyFromTheServerIsNot() =>
        Assert.False(NetworkFailure.IsTransient(new HttpRequestException("refused", null, HttpStatusCode.BadRequest)));

    [Fact]
    public void AnUnrelatedFailureIsNot() =>
        Assert.False(NetworkFailure.IsTransient(new InvalidOperationException("broken")));
}
