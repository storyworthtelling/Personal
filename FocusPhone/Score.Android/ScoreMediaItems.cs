using AndroidX.Media3.Common;
using Codex.Domain.Audio;
using Codex.Domain.Music;

namespace Score;

/// <summary>
/// The one way Score builds what its player plays (P14 C2): a track and an episode, each as Score's own screens built them
/// in <c>MusicLibrary</c> and <c>PodcastsArea</c>, taken out unchanged so the wrist starts the phone's player with the
/// same items the owner's taps do.
/// </summary>
internal static class ScoreMediaItems
{
    public static MediaItem ForTrack(Track track)
    {
        var metadata = new MediaMetadata.Builder()
            .SetTitle(track.DisplayTitle)!
            .SetArtist(track.DisplayArtist)!
            .SetAlbumTitle(track.DisplayAlbum)!
            .Build()!;
        // A TIDAL track's uri is inert — TidalMediaSessionPlayer.HandleSetMediaItems
        // reads only MediaId (stripping the "tidal:" prefix to recover the SDK's
        // product id; TIDAL's own Player resolves the actual stream, never Media3's
        // DataSource pipeline) — but MediaItem still needs a well-formed uri, and
        // "drive://tidal:…" would be actively misleading if ever inspected.
        var uri = track.Availability == TrackAvailability.Streaming ? track.Id : $"drive://{track.ResolvedSourceId}";
        var builder = new MediaItem.Builder()
            .SetMediaId(track.Id)!
            .SetUri(uri)!
            .SetMediaMetadata(metadata)!;

        // A hidden-track split segment plays a clipped range of the file it shares
        // with its sibling segment, rather than a copy of it — the silence between
        // them is never in either range, so it is never decoded or heard either.
        if (track.ClipStart is { } start)
        {
            builder.SetClippingConfiguration(new MediaItem.ClippingConfiguration.Builder()
                .SetStartPositionMs((long)start.TotalMilliseconds)!
                .SetEndPositionMs((long)(start + track.Duration).TotalMilliseconds)!
                .Build()!);
        }

        return builder.Build()!;
    }

    public static MediaItem ForEpisode(Episode episode)
    {
        // The description rides along so the Playing area can show notes without
        // reaching back into podcast state for the episode behind the media id. The feed id
        // rides along the same way, so Now Playing can fall back to the feed's own artwork.
        var extras = new Android.OS.Bundle();
        extras.PutString(PodcastsArea.FeedIdExtraKey, episode.FeedId);
        var metadata = new MediaMetadata.Builder()
            .SetTitle(episode.Title)!
            .SetDescription(episode.Description)!
            .SetExtras(extras)!
            .Build()!;
        return new MediaItem.Builder()
            .SetMediaId(episode.Id)!
            .SetUri(episode.AudioUrl)!
            .SetMediaMetadata(metadata)!
            .Build()!;
    }
}
