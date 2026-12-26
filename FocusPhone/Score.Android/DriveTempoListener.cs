using System.Net;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Ui.Http;
using Score.Google;
using Storyworthtelling.Google.Android;

namespace Score;

/// <summary>
/// Listens to the middle of a song in the owner's Drive for its tempo (<see cref="TempoDetector"/>), fetching only the part
/// of the file it needs. Nothing it hears is kept but the tempo.
/// </summary>
public sealed class DriveTempoListener(
    DeviceAccountTokenProvider tokens, IReadOnlyDictionary<string, MusicFileVersion> files) : ITempoListener
{
    // A song is a few seconds' work; past this the codec or the connection has stuck.
    private static readonly TimeSpan LongestListen = TimeSpan.FromSeconds(90);

    public Task<TempoReading?> ListenAsync(Track track, CancellationToken cancellationToken) => Task.Run(() =>
    {
        if (!files.TryGetValue(track.ResolvedSourceId, out var file) || file.SizeBytes <= 0)
        {
            throw new InvalidDataException("The scan has no size for this song's file.");
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(LongestListen);
        using var stream = new BlockStream(new DriveSeekableStream(
            track.ResolvedSourceId, file.SizeBytes, tokens.GetAccessToken, DeviceAccountTokens.ForgetEverywhere, HeadHttp.Shared));

        var (from, length) = TempoDetector.PassageOf(track);
        var samples = new List<float>();
        var sampleRate = 0;
        try
        {
            AudioDecoder.Decode(stream, from, length, (sound, rate, channels) =>
            {
                sampleRate = rate;
                Mix(sound, channels, samples);
            }, limit.Token);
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
        if (limit.IsCancellationRequested)
        {
            throw new TimeoutException("Listening took too long.");
        }
        if (sampleRate == 0)
        {
            throw new InvalidDataException("No sound in the file.");
        }

        return TempoDetector.Read(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(samples), sampleRate);
    }, cancellationToken);

    private static bool IsTheSongs(Exception failure) => failure is DriveReadException
    {
        StatusCode: HttpStatusCode.NotFound or HttpStatusCode.RequestedRangeNotSatisfiable,
    };

    private static void Mix(byte[] sound, int channels, List<float> samples)
    {
        for (var at = 0; at + (2 * channels) <= sound.Length; at += 2 * channels)
        {
            var sum = 0;
            for (var channel = 0; channel < channels; channel++)
            {
                sum += (short)(sound[at + (2 * channel)] | (sound[at + (2 * channel) + 1] << 8));
            }
            samples.Add(sum / (32_768f * channels));
        }
    }
}
