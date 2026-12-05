using Codex.Domain.Music;
using Watch.Domain.Wave;
using Watch.Domain.Wave.Sources;

namespace Codex.Infrastructure.Wave;

/// <summary>
/// Score's answer to the wrist's ask for where an item is fetched from (P14 C2, W-6.1.2, A83), one at a time: an owned
/// track's Drive file (the shared file and its clip for a hidden-track part), an episode's audio address, or why not. A
/// streamed track's whereabouts never cross (A62): it plays through the phone, and the answer says so. Nothing that is not
/// a Drive file id's shape is ever named as a file, whatever the track claims to be.
/// </summary>
public static class WaveSources
{
    public static SourceMessage Answer(SourceAsk ask, WaveLibrary library)
    {
        if (library.Track(ask.Id) is { } track)
        {
            if (track.Availability != TrackAvailability.Local)
            {
                // A streamed track plays through the phone (A62): its whereabouts never cross, whatever its id looks like.
                return new NoSource(ask.Id, SourceRefusal.Phone);
            }
            var file = track.ResolvedSourceId;
            if (!SourceCodec.IsFile(file))
            {
                return new NoSource(ask.Id, SourceRefusal.Unknown);
            }
            if (track.ClipStart is not { } start)
            {
                return new TrackSource(ask.Id, file, TimeSpan.Zero, TimeSpan.Zero);
            }
            var (from, length) = (Whole(start), Whole(track.Duration));
            return from + length <= WaveLimits.Length
                ? new TrackSource(ask.Id, file, from, length)
                : new NoSource(ask.Id, SourceRefusal.Unknown);
        }
        if (library.Episode(ask.Id) is { AudioUrl: { } address } && SourceCodec.IsAddress(address))
        {
            return new EpisodeSource(ask.Id, address);
        }
        return new NoSource(ask.Id, SourceRefusal.Unknown);
    }

    // Whole milliseconds within the wire's longest, as the codec writes them.
    private static TimeSpan Whole(TimeSpan span) =>
        span <= TimeSpan.Zero ? TimeSpan.Zero
        : span >= WaveLimits.Length ? WaveLimits.Length
        : TimeSpan.FromMilliseconds(Math.Floor(span.TotalMilliseconds));
}
