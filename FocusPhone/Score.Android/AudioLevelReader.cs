using Android.Media;
using Android.Runtime;

namespace Score;

/// <summary>
/// Wraps a seekable .NET <see cref="Stream"/> as the Java-side data source
/// <see cref="MediaExtractor"/> reads from, so decoding can run directly over the same
/// Drive-backed stream <see cref="MusicTagReader"/> already opens — no local download
/// step just to look for silence.
/// </summary>
internal sealed class StreamMediaDataSource : MediaDataSource
{
    private readonly System.IO.Stream? stream;

    public StreamMediaDataSource(System.IO.Stream stream)
    {
        this.stream = stream;
    }

    // MediaExtractor releases its data source on its own schedule, so the platform can call
    // close() back into this object after the managed side has already disposed it. .NET
    // then rebuilds the managed peer from the native handle, and it can only do that through
    // this constructor. Without it the callback throws NotSupportedException ("Unable to
    // activate instance of type … from native handle") on the Java thread and crashes the app
    // mid-playback. The rebuilt peer has no stream, so it reports end of stream and does
    // nothing on close.
    protected StreamMediaDataSource(nint handle, JniHandleOwnership transfer) : base(handle, transfer)
    {
    }

    public override long Size => stream is { CanSeek: true } seekable ? seekable.Length : -1;

    // ReadAt is invoked by MediaExtractor across the JNI boundary. A .NET exception
    // escaping an overridden Java method there does not unwind back through our own
    // call stack to MusicScanner's retry/catch — it is reported as an unhandled
    // exception and takes the whole app down (this is how a transient DNS/network
    // failure reading the underlying Drive stream crashed Score). Every failure —
    // including a mid-read network drop — has to be swallowed here and turned into
    // the one error signal this contract has: -1, which MediaExtractor treats as
    // end of stream.
    public override int ReadAt(long position, byte[]? buffer, int offset, int size)
    {
        if (buffer is null || stream is null)
        {
            return -1;
        }

        try
        {
            stream.Seek(position, SeekOrigin.Begin);
            var read = stream.Read(buffer, offset, size);
            return read == 0 ? -1 : read;
        }
        catch (Exception e)
        {
            AudioDiagnostics.LogWarning("StreamMediaDataSource", "ReadAt failed; reporting end of stream.", e);
            return -1;
        }
    }

    public override void Close()
    {
    }
}

/// <summary>
/// Decodes a track's audio to a per-frame loudness series for
/// <see cref="Codex.Domain.Music.HiddenTrackDetector"/> — the platform half of hidden-
/// track detection, over <see cref="AudioDecoder"/>. Only loudness survives the decode; the PCM itself is discarded
/// frame by frame; nothing is written to disk.
/// </summary>
public sealed class AudioLevelReader
{
    // Fine enough to place a boundary within a fraction of a second; coarse enough
    // that a whole album's worth of scanning stays cheap.
    public static readonly TimeSpan FrameDuration = TimeSpan.FromMilliseconds(100);

    public (IReadOnlyList<float> Levels, TimeSpan FrameDuration) ReadLevels(
        System.IO.Stream stream, CancellationToken cancellationToken)
    {
        var levels = new List<float>();
        var frame = new List<short>();
        AudioDecoder.Decode(stream, TimeSpan.Zero, null, (sound, rate, channels) =>
        {
            var samplesPerFrame = Math.Max(1, (int)(rate * channels * FrameDuration.TotalSeconds));
            for (var i = 0; i + 1 < sound.Length; i += 2)
            {
                frame.Add((short)(sound[i] | (sound[i + 1] << 8)));
                if (frame.Count >= samplesPerFrame)
                {
                    levels.Add(Rms(frame));
                    frame.Clear();
                }
            }
        }, cancellationToken);

        // Whatever did not fill a whole frame at the very end is still real audio, not
        // silence — folding it into one short final frame beats losing it, and losing
        // it is how a trailing hidden track's last instant would go unreported.
        if (frame.Count > 0)
        {
            levels.Add(Rms(frame));
        }

        return (levels, FrameDuration);
    }

    private static float Rms(List<short> samples)
    {
        var sumSquares = 0.0;
        foreach (var sample in samples)
        {
            var normalized = sample / 32768.0;
            sumSquares += normalized * normalized;
        }

        return (float)Math.Sqrt(sumSquares / samples.Count);
    }
}
