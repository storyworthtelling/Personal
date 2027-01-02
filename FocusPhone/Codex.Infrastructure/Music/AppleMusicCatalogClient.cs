using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Codex.Domain.Design;
using Codex.Domain.Music;

namespace Codex.Infrastructure.Music;

/// <summary>What Apple said of a developer token when asked.</summary>
public enum AppleKeyCheck
{
    Works,

    /// <summary>Apple turned it away: the wrong ids for the key, a revoked key or a lapsed membership.</summary>
    Refused,

    Unreachable,
}

/// <summary>
/// Apple Music's catalogue over its web API (<c>api.music.apple.com/v1</c>), with Score's developer token. It needs no
/// sign-in: that is for playing whole songs. Asked from here rather than through the player's page, where a second call
/// made while a song plays has been known to disturb it.
/// </summary>
public sealed class AppleMusicCatalogClient(HttpClient httpClient, string developerToken, string storefront) : IStreamingCatalog, IArtistPictureSource
{
    /// <summary>What Score's ids for Apple Music's songs start with, beside Drive's file ids.</summary>
    public const string IdPrefix = "apple:"; // not copy: a media-id prefix

    /// <summary>The country's catalogue asked until someone signs in, whose own it is after that.</summary>
    public const string DefaultStorefront = "us"; // not copy: Apple's storefront id

    private const string Api = "https://api.music.apple.com/v1/"; // not copy: an address

    // Plenty for a phone's list row or the now-playing cover; an artist's page wants more.
    private const int CoverPx = 600;
    private const int ArtistPx = 1000;

    // Apple takes 300; fewer keeps the address short.
    private const int MostIds = 100;

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private string Catalog => $"{Api}catalog/{Uri.EscapeDataString(storefront)}/";

    /// <summary>Whether Apple takes this token, before anything is kept.</summary>
    public async Task<AppleKeyCheck> CheckAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var response = await SendAsync($"{Api}storefronts/{Uri.EscapeDataString(storefront)}", null, cancellationToken);
            return response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden ? AppleKeyCheck.Refused
                : response.IsSuccessStatusCode ? AppleKeyCheck.Works
                : AppleKeyCheck.Unreachable;
        }
        catch (Exception e) when (IsUnreachable(e, cancellationToken))
        {
            return AppleKeyCheck.Unreachable;
        }
    }

    /// <summary>The country the signed-in person's subscription is in, or null when Apple didn't say.</summary>
    public async Task<string?> StorefrontOfAsync(string userToken, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await SendAsync($"{Api}me/storefront", userToken, cancellationToken);
            return response.IsSuccessStatusCode
                ? (await ReadAsync<Reply>(response, cancellationToken))?.Data?.FirstOrDefault()?.Id
                : null;
        }
        catch (Exception e) when (IsUnreachable(e, cancellationToken) || e is JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// What a failed song was really about. Apple's player says only that a request failed when Apple turns Score's key or
    /// the person's sign-in away, so each is asked about here; when Apple takes both, or can't be asked, the failure stands
    /// as it was heard.
    /// </summary>
    public async Task<StreamFailure> ExplainAsync(StreamFailure heard, string? userToken, CancellationToken cancellationToken)
    {
        if (heard is not (StreamFailure.Retryable or StreamFailure.NotInPlan or StreamFailure.Unexpected))
        {
            return heard;
        }

        if (await CheckAsync(cancellationToken) == AppleKeyCheck.Refused)
        {
            return StreamFailure.KeyRefused;
        }

        try
        {
            using var response = await SendAsync($"{Api}me/storefront", userToken ?? string.Empty, cancellationToken);
            return response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden ? StreamFailure.NotSignedIn : heard;
        }
        catch (Exception e) when (IsUnreachable(e, cancellationToken))
        {
            return heard;
        }
    }

    public async Task<IReadOnlyList<Track>> SearchAsync(string query, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        var reply = await TryAsync<SearchReply>(
            $"{Catalog}search?types=songs&limit=25&term={Uri.EscapeDataString(query.Trim())}", cancellationToken);
        return Tracks(reply?.Results?.Songs?.Data, albumArtist: null);
    }

    public async Task<StreamLookup> LookUpAsync(string trackId, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await SendAsync(SongAddress(trackId), null, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return StreamLookup.NotCarried;
            }

            if (!response.IsSuccessStatusCode)
            {
                return StreamLookup.Unanswered;
            }

            var song = (await ReadAsync<Reply>(response, cancellationToken))?.Data?.FirstOrDefault();
            return Playable(song) ? new(true, TrackOf(song!, null)) : StreamLookup.NotCarried;
        }
        catch (Exception e) when (IsUnreachable(e, cancellationToken) || e is JsonException)
        {
            return StreamLookup.Unanswered;
        }
    }

    public async Task<IReadOnlyDictionary<string, StreamLookup>> LookUpManyAsync(
        IReadOnlyList<string> trackIds, CancellationToken cancellationToken)
    {
        var answers = new Dictionary<string, StreamLookup>(StringComparer.Ordinal);
        foreach (var batch in trackIds.Chunk(MostIds))
        {
            // Apple leaves out the ones it doesn't carry, so only a reply that came says anything of those.
            var ids = string.Join(',', batch.Select(id => Uri.EscapeDataString(RawId(id))));
            if ((await TryAsync<Reply>($"{Catalog}songs?ids={ids}", cancellationToken))?.Data is not { } songs)
            {
                break;
            }

            var found = songs.Where(Playable).Select(song => TrackOf(song, null)).DistinctBy(track => track.Id)
                .ToDictionary(track => track.Id, StringComparer.Ordinal);
            foreach (var id in batch)
            {
                answers[id] = found.TryGetValue(IdPrefix + RawId(id), out var track) ? new(true, track) : StreamLookup.NotCarried;
            }
        }

        return answers;
    }

    public async Task<string?> ArtworkUrlAsync(string trackId, CancellationToken cancellationToken)
    {
        var reply = await TryAsync<Reply>(SongAddress(trackId), cancellationToken);
        return Sized(reply?.Data?.FirstOrDefault()?.Attributes?.Artwork, CoverPx);
    }

    public async Task<IReadOnlyList<Track>> AlbumTracksAsync(string trackId, CancellationToken cancellationToken)
    {
        // A song names its album only by relationship, so this asks twice; the album carries its songs whole.
        var song = await TryAsync<Reply>(SongAddress(trackId) + "?include=albums", cancellationToken);
        if (song?.Data?.FirstOrDefault()?.Relationships?.Albums?.Data?.FirstOrDefault()?.Id is not { Length: > 0 } albumId)
        {
            return [];
        }

        var album = (await TryAsync<Reply>($"{Catalog}albums/{Uri.EscapeDataString(albumId)}", cancellationToken))?.Data?.FirstOrDefault();
        return Tracks(album?.Relationships?.Tracks?.Data, album?.Attributes?.ArtistName);
    }

    public IArtistPictureSource ArtistPictures => this;

    string IArtistPictureSource.Word => "apple"; // not copy: a log word

    ArtistPhotoSource IArtistPictureSource.Source => ArtistPhotoSource.AppleMusic;

    async Task<(Uri? Picture, string Outcome)> IArtistPictureSource.FindAsync(string artist, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(
            $"{Catalog}search?types=artists&limit=5&term={Uri.EscapeDataString(artist.Trim())}", null, cancellationToken);
        response.EnsureSuccessStatusCode();
        var found = (await ReadAsync<SearchReply>(response, cancellationToken))?.Results?.Artists?.Data ?? [];
        var match = found.FirstOrDefault(resource => FilterMatch.Equals(resource.Attributes?.Name, artist));
        if (match is null)
        {
            return (null, "no match");
        }

        return Uri.TryCreate(Sized(match.Attributes?.Artwork, ArtistPx), UriKind.Absolute, out var picture)
            ? (picture, "found")
            : (null, "no picture");
    }

    /// <summary>Apple's own id for a song, from Score's.</summary>
    public static string RawId(string trackId) =>
        trackId.StartsWith(IdPrefix, StringComparison.Ordinal) ? trackId[IdPrefix.Length..] : trackId;

    private string SongAddress(string trackId) => $"{Catalog}songs/{Uri.EscapeDataString(RawId(trackId))}";

    // Apple lists videos beside an album's songs, and songs it doesn't stream here with no play parameters.
    private static bool Playable(Resource? resource) =>
        resource is { Type: "songs", Id.Length: > 0, Attributes.PlayParams: not null };

    private static List<Track> Tracks(List<Resource>? resources, string? albumArtist) =>
        [.. (resources ?? []).Where(Playable).Select(resource => TrackOf(resource, albumArtist))];

    private static Track TrackOf(Resource song, string? albumArtist)
    {
        var about = song.Attributes!;
        return new Track(
            Id: IdPrefix + song.Id,
            Title: about.Name ?? string.Empty,
            ArtistName: about.ArtistName ?? string.Empty,
            AlbumName: about.AlbumName ?? string.Empty,
            AlbumArtist: albumArtist ?? about.ArtistName ?? string.Empty,
            TrackNumber: about.TrackNumber ?? 0,
            DiscNumber: about.DiscNumber ?? 0,
            // Apple ends every song's list with the genre "Music", which says nothing.
            Genre: about.GenreNames?.FirstOrDefault(genre => genre != "Music") ?? string.Empty, // not copy: Apple's genre name
            Duration: TimeSpan.FromMilliseconds(about.DurationInMillis ?? 0),
            Availability: TrackAvailability.Streaming);
    }

    // The address is a template with the size left to fill in: …/{w}x{h}bb.jpg.
    private static string? Sized(Artwork? artwork, int px)
    {
        if (artwork?.Url is not { Length: > 0 } template)
        {
            return null;
        }

        var side = Math.Min(px, Math.Min(artwork.Width ?? px, artwork.Height ?? px)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return template
            .Replace("{w}", side, StringComparison.Ordinal)
            .Replace("{h}", side, StringComparison.Ordinal)
            .Replace("{c}", "bb", StringComparison.Ordinal)
            .Replace("{f}", "jpg", StringComparison.Ordinal);
    }

    private async Task<T?> TryAsync<T>(string address, CancellationToken cancellationToken) where T : class
    {
        try
        {
            using var response = await SendAsync(address, null, cancellationToken);
            return response.IsSuccessStatusCode ? await ReadAsync<T>(response, cancellationToken) : null;
        }
        catch (Exception e) when (IsUnreachable(e, cancellationToken) || e is JsonException)
        {
            return null;
        }
    }

    private async Task<HttpResponseMessage> SendAsync(string address, string? userToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", developerToken);
        if (userToken is not null)
        {
            request.Headers.TryAddWithoutValidation("Music-User-Token", userToken);
        }

        return await httpClient.SendAsync(request, cancellationToken);
    }

    private static async Task<T?> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken) =>
        JsonSerializer.Deserialize<T>(await response.Content.ReadAsStringAsync(cancellationToken), Json);

    // A timeout arrives as a cancellation nobody asked for.
    private static bool IsUnreachable(Exception e, CancellationToken cancellationToken) =>
        e is HttpRequestException or IOException || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    private sealed record Reply(List<Resource>? Data = null);

    private sealed record SearchReply(SearchResults? Results = null);

    private sealed record SearchResults(Reply? Songs = null, Reply? Artists = null);

    private sealed record Resource(string? Id = null, string? Type = null, Attributes? Attributes = null, Relationships? Relationships = null);

    private sealed record Relationships(Reply? Albums = null, Reply? Tracks = null);

    private sealed record Attributes(
        string? Name = null, string? ArtistName = null, string? AlbumName = null, int? TrackNumber = null, int? DiscNumber = null,
        long? DurationInMillis = null, List<string>? GenreNames = null, Artwork? Artwork = null, PlayParams? PlayParams = null);

    private sealed record Artwork(string? Url = null, int? Width = null, int? Height = null);

    private sealed record PlayParams(string? Id = null);
}
