using System.Net;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Ui.Http;
using Score.Google;
using Storyworthtelling.Google.Android;

namespace Score;

/// <summary>
/// The sound of a song in the owner's Drive, mixed to one channel as it is decoded, fetching only the part of the file it
/// needs. The file itself is only ever read, and nothing is written down.
/// </summary>
internal static class DriveSound
{
    /// <summary>Hands over the sound a piece at a time with its rate, and returns the rate.</summary>
    /// <param name="limit">How long before the codec or the connection counts as stuck.</param>
    public static int Read(
        Track track, TimeSpan from, TimeSpan? length, DeviceAccountTokenProvider tokens, IReadOnlyDictionary<string, MusicFileVersion> files,
        TimeSpan limit, Action<float[], int> onSound, CancellationToken cancellationToken)
    {
        if (!files.TryGetValue(track.ResolvedSourceId, out var file) || file.SizeBytes <= 0)
        {
            throw new InvalidDataException("The scan has no size for this song’s file.");
        }

        using var limited = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limited.CancelAfter(limit);
        using var stream = new BlockStream(new DriveSeekableStream(
            track.ResolvedSourceId, file.SizeBytes, tokens.GetAccessToken, DeviceAccountTokens.ForgetEverywhere, HeadHttp.Shared));

        var sampleRate = 0;
        try
        {
            AudioDecoder.Decode(stream, from, length, (sound, rate, channels) =>
            {
                sampleRate = rate;
                onSound(Mixed(sound, channels), rate);
            }, limited.Token);
        }
        catch (Exception) when (stream.Failure is not null)
        {
            // The extractor reports a failed fetch as a broken file; the check below says which it was.
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (stream.Failure is { } failure)
        {
            throw IsTheSongs(failure) ? failure : new TempoUnreachableException(failure);
        }
        if (limited.IsCancellationRequested)
        {
            throw new TimeoutException("Listening took too long.");
        }
        return sampleRate > 0 ? sampleRate : throw new InvalidDataException("No sound in the file.");
    }

    private static bool IsTheSongs(Exception failure) => failure is DriveReadException
    {
        StatusCode: HttpStatusCode.NotFound or HttpStatusCode.RequestedRangeNotSatisfiable,
    };

    private static float[] Mixed(byte[] sound, int channels)
    {
        var mixed = new float[sound.Length / (2 * channels)];
        for (var frame = 0; frame < mixed.Length; frame++)
        {
            var sum = 0;
            for (var channel = 0; channel < channels; channel++)
            {
                var at = 2 * ((frame * channels) + channel);
                sum += (short)(sound[at] | (sound[at + 1] << 8));
            }
            mixed[frame] = sum / (32_768f * channels);
        }
        return mixed;
    }
}
