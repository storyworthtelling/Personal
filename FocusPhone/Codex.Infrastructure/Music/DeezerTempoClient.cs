using System.Text.Json;
using Codex.Domain.Music;

namespace Codex.Infrastructure.Music;

/// <summary>
/// Where a tempo comes from when the file's tags do not carry one. An interface
/// because tempo, like lyrics, is independent of whoever provides the music.
/// </summary>
public interface ITempoSource
{
    /// <summary>The track's tempo in BPM, 0 when the source has none, or null when it couldn't be asked.</summary>
    Task<int?> LookupAsync(string artist, string title, CancellationToken cancellationToken);
}

/// <summary>
/// Tempo from Deezer's public catalogue — keyless, no account, and it answers for
/// music the owner owns rather than only for music somebody streams.
///
/// It is here because most consumer files carry no BPM tag at all, which would leave
/// the workout pool empty however good the matching is. What it doesn't have, Score
/// listens for (<see cref="TempoRun"/>), which means fetching and decoding some of the
/// song; a lookup costs two HTTP calls and no battery, so it comes first.
///
/// Two calls, because the search names the song and the tempo lives on the track
/// itself — worth saying out loud, since it doubles the cost of a backfill over a
/// library.
///
/// A result is <b>refused unless it is the same song</b>. A wrong tempo is worse than
/// none: a pool built on it plays music that does not keep step, and nothing on the
/// screen would say why.
/// </summary>
public sealed class DeezerTempoClient : ITempoSource
{
    private const string SearchUrl = "https://api.deezer.com/search?q=";
    private const string TrackUrl = "https://api.deezer.com/track/";
    private const int MostReleases = 3;

    private static readonly JsonSerializerOptions SerializerOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly HttpClient httpClient;

    public DeezerTempoClient(HttpClient httpClient) => this.httpClient = httpClient;

    public async Task<int?> LookupAsync(string artist, string title, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(artist) || string.IsNullOrWhiteSpace(title))
        {
            return 0;
        }

        try
        {
            var query = Uri.EscapeDataString($"artist:\"{artist}\" track:\"{title}\"");
            var results = await Read<SearchReply>(SearchUrl + query, cancellationToken);

            // Refused, most often for asking too fast. It comes as an ordinary 200 with an error inside, and used to be
            // read as "no such song".
            if (results is null || results.Error is not null)
            {
                return null;
            }

            // The same song is often there from several releases, and only some of them measured.
            var matches = (results.Data ?? [])
                .Where(found => TrackIdentity.SameSong(found.Title, found.Artist?.Name, title, artist))
                .Take(MostReleases);
            foreach (var match in matches)
            {
                var track = await Read<TrackReply>(TrackUrl + match.Id, cancellationToken);
                if (track?.Error is { } refused && !refused.IsMissing)
                {
                    return null;
                }

                // Deezer reports 0 for a track nobody has measured, which is the same thing
                // Score means by it: unknown, not slow.
                // Away from zero, not to even: 142.5 is 143 to anyone reading it.
                if (track?.Bpm is > 0)
                {
                    return (int)Math.Round(track.Bpm, MidpointRounding.AwayFromZero);
                }
            }

            return 0;
        }
        catch (HttpRequestException e) when (e.StatusCode is System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.NotFound)
        {
            return 0; // this song's question, not the service: asking again tomorrow gets the same answer
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || (e is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }

    private async Task<T?> Read<T>(string url, CancellationToken cancellationToken)
    {
        var json = await httpClient.GetStringAsync(url, cancellationToken);
        return JsonSerializer.Deserialize<T>(json, SerializerOptions);
    }

    private sealed record SearchReply(List<SearchResult>? Data, ReplyError? Error);

    private sealed record SearchResult(long Id, string? Title, ArtistReply? Artist);

    private sealed record ArtistReply(string? Name);

    private sealed record TrackReply(double Bpm, ReplyError? Error);

    // Deezer's own code for a track it no longer has; every other one (4 is asking too fast, 700 is busy) is about the service.
    private sealed record ReplyError(int Code)
    {
        public bool IsMissing => Code == 800;
    }
}
