using Watch.Domain.Wave;

namespace Watch.Tests.Wave;

/// <summary>
/// A failure as Wave's log writes it (P14 C4): its types and its frames, never a message. The player's fetch fails with an
/// exception whose message, and whose Java causes' messages, can hold the stream's address: a Drive file id, an episode's
/// address, or a host. On Android a Java exception's stack trace also carries its causes' "Caused by:" lines with their
/// messages, so only frame lines are kept, and none that holds an address.
/// </summary>
public class WaveFailureTests
{
    private const string DriveAddress = "https://www.googleapis.com/drive/v3/files/1AbCdEfGhIjKlMnOp?alt=media";
    private const string EpisodeAddress = "https://feeds.example.com/the-long-field/episode-42.mp3";

    [Fact]
    public void TheTypesAreWritten()
    {
        var shape = WaveFailure.Shape(Thrown());

        Assert.StartsWith($"{typeof(InvalidOperationException).FullName} < {typeof(IOException).FullName}", shape, StringComparison.Ordinal);
    }

    [Fact]
    public void NoMessageIsWritten()
    {
        var shape = WaveFailure.Shape(Thrown());

        Assert.DoesNotContain("://", shape, StringComparison.Ordinal);
        Assert.DoesNotContain("1AbCdEf", shape, StringComparison.Ordinal);
        Assert.DoesNotContain("example.com", shape, StringComparison.Ordinal);
        Assert.DoesNotContain("Unable", shape, StringComparison.Ordinal);
    }

    [Fact]
    public void ManagedFramesAreKept()
    {
        var shape = WaveFailure.Shape(Thrown());

        Assert.Contains($"at {typeof(WaveFailureTests).FullName}", shape, StringComparison.Ordinal);
    }

    [Fact]
    public void AJavaTracesCausesAreDropped()
    {
        var shape = WaveFailure.Shape(new JavaLike());

        Assert.Contains("at androidx.media3.datasource.DefaultHttpDataSource.open(DefaultHttpDataSource.java:412)", shape, StringComparison.Ordinal);
        Assert.DoesNotContain("Caused by", shape, StringComparison.Ordinal);
        Assert.DoesNotContain("googleapis", shape, StringComparison.Ordinal);
        Assert.DoesNotContain("feeds.example.com", shape, StringComparison.Ordinal);
    }

    [Fact]
    public void AFrameHoldingAnAddressIsDropped()
    {
        var shape = WaveFailure.Shape(new JavaLike());

        Assert.DoesNotContain("at https", shape, StringComparison.Ordinal);
    }

    private static Exception Thrown()
    {
        try
        {
            try
            {
                throw new IOException($"Unable to connect to {EpisodeAddress}");
            }
            catch (IOException inner)
            {
                throw new InvalidOperationException($"Fetching {DriveAddress} failed", inner);
            }
        }
        catch (InvalidOperationException outer)
        {
            return outer;
        }
    }

    // What a Java exception's stack trace looks like through the binding: its own frames, then each cause's line with its
    // message, then that cause's frames.
    private sealed class JavaLike() : Exception($"Source error: {DriveAddress}")
    {
        public override string StackTrace =>
            "  at Wave.Wear.WavePlayerService.Failed(PlaybackException error)\n"
            + "  --- End of managed stack trace ---\n"
            + $"androidx.media3.exoplayer.ExoPlaybackException: Source error: {DriveAddress}\n"
            + "\tat androidx.media3.exoplayer.ExoPlayerImplInternal.handleIoException(ExoPlayerImplInternal.java:736)\n"
            + $"Caused by: androidx.media3.datasource.HttpDataSource$HttpDataSourceException: Unable to connect to {EpisodeAddress}\n"
            + "\tat androidx.media3.datasource.DefaultHttpDataSource.open(DefaultHttpDataSource.java:412)\n"
            + $"\tat https://feeds.example.com/odd-frame\n"
            + "\t... 12 more";
    }
}
