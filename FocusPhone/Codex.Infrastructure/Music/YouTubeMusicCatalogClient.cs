using System.Net;
using System.Text.Json;
using System.Xml;
using Codex.Domain.Design;
using Codex.Domain.Music;
using Storyworthtelling.Voice.Health;

namespace Codex.Infrastructure.Music;

/// <summary>
/// Songs by YouTube's own Data API, for playing in YouTube Music's app. YouTube has no catalogue of music as such: a search
/// answers with videos, and among them are the labels' own recordings, which say their song, artists and album
/// (<see cref="YouTubeSongs"/>). Those come first.
///
/// <para>YouTube allows a key about a hundred searches a day and thousands of anything else, so a search is asked only when
/// nothing cheaper will do. Covers and an album's order come from Deezer, which YouTube doesn't give.</para>
/// </summary>
public sealed class YouTubeMusicCatalogClient(
    HttpClient httpClient, string key, ICredentialHealthSink? health = null, Action<string>? log = null)
    : IStreamingCatalog, IArtistPictureSource
{
    /// <summary>What Score's ids for these songs start with, beside Drive's file ids.</summary>
    public const string IdPrefix = "ytm:"; // not copy: a media-id prefix

    /// <summary>The name Pulp keeps this key's health under too.</summary>
    public const string CredentialId = "youtube"; // not copy: a credential's name

    private const string Api = "https://www.googleapis.com/youtube/v3/"; // not copy: an address
    private const int ForASearch = 25;
    private const int ForAnAlbum = 50;
    private const int MostIds = 50;

    private readonly DeezerAlbumFinder albums = new(httpClient);

    /// <summary>
    /// Whether Google takes this key for YouTube, before anything is kept: null when it couldn't be asked. It asks about one
    /// video, which costs next to nothing.
    /// </summary>
    public async Task<bool?> CheckAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var request = Asking("videos?part=id&id=dQw4w9WgXcQ");
            using var response = await httpClient.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode ? true
                : IsKeysFault(response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken)) ? false
                : null;
        }
        catch (Exception e) when (e is HttpRequestException or FormatException
            || (e is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return e is FormatException ? false : null; // a key with a line break in it can't be sent at all
        }
    }

    public async Task<IReadOnlyList<Track>> SearchAsync(string query, CancellationToken cancellationToken) =>
        [.. (await FindAsync(query, ForASearch, cancellationToken)).Select(video => YouTubeSongs.Read(video, IdPrefix))];

    public async Task<StreamLookup> LookUpAsync(string trackId, CancellationToken cancellationToken) =>
        await VideosAsync([RawId(trackId)], cancellationToken) is not { } videos ? StreamLookup.Unanswered
            : videos.FirstOrDefault() is { } video ? new(true, YouTubeSongs.Read(video, IdPrefix))
            : StreamLookup.NotCarried;

    public async Task<IReadOnlyDictionary<string, StreamLookup>> LookUpManyAsync(
        IReadOnlyList<string> trackIds, CancellationToken cancellationToken)
    {
        var answers = new Dictionary<string, StreamLookup>(StringComparer.Ordinal);
        foreach (var batch in trackIds.Chunk(MostIds))
        {
            if (await VideosAsync([.. batch.Select(RawId)], cancellationToken) is not { } videos)
            {
                break; // a used-up day or no network: the rest would be refused too
            }

            var found = videos.ToDictionary(video => video.Id, StringComparer.Ordinal);
            foreach (var id in batch)
            {
                answers[id] = found.TryGetValue(RawId(id), out var video)
                    ? new(true, YouTubeSongs.Read(video, IdPrefix)) : StreamLookup.NotCarried;
            }
        }

        return answers;
    }

    public async Task<string?> ArtworkUrlAsync(string trackId, CancellationToken cancellationToken)
    {
        if ((await LookUpAsync(trackId, cancellationToken)).Track is not { } track)
        {
            return null;
        }

        return await CoverUrlAsync(track, cancellationToken);
    }

    /// <summary>Asks YouTube nothing, so covers for thousands of saved songs leave the day's allowance alone.</summary>
    public async Task<string?> CoverUrlAsync(Track track, CancellationToken cancellationToken) =>
        (await albums.FindAsync(FirstArtist(track), track.AlbumName, cancellationToken))?.CoverUrl
            ?? $"https://i.ytimg.com/vi/{RawId(track.Id)}/hqdefault.jpg";

    public async Task<IReadOnlyList<Track>> AlbumTracksAsync(string trackId, CancellationToken cancellationToken)
    {
        if ((await LookUpAsync(trackId, cancellationToken)).Track is not { AlbumName.Length: > 0 } track)
        {
            return [];
        }

        var artist = FirstArtist(track);
        var order = (await albums.FindAsync(artist, track.AlbumName, cancellationToken))?.Songs ?? [];
        var found = (await FindAsync($"{artist} {track.AlbumName}", ForAnAlbum, cancellationToken))
            .Where(YouTubeSongs.IsRecording)
            .Select(video => YouTubeSongs.Read(video, IdPrefix))
            .Where(song => FilterMatch.Equals(song.AlbumName, track.AlbumName) && TrackIdentity.SameArtist(song.ArtistName, artist))
            .Prepend(track)
            .DistinctBy(song => FilterMatch.Fold(song.Title));

        // Songs Deezer doesn't list go last, in the order they were found.
        return
        [
            .. found
                .Select(song => (Song: song, Place: order.ToList().FindIndex(title => FilterMatch.Equals(title, song.Title))))
                .OrderBy(placed => placed.Place < 0 ? int.MaxValue : placed.Place)
                .Select(placed => placed.Song with { AlbumArtist = artist, TrackNumber = placed.Place + 1 }),
        ];
    }

    /// <summary>
    /// Has YouTube make an unsaved list of these songs, so its app goes from one to the next by itself. Null, and why, when
    /// it wouldn't; the app is then opened for each song. An ordinary public page, not part of the Data API.
    /// </summary>
    public static async Task<(string? List, string Why)> ListOfAsync(
        HttpClient httpClient, IReadOnlyList<string> ids, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await httpClient.GetAsync(
                YouTubeMusicLinks.MakeAList(ids), HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            var list = YouTubeMusicLinks.ListIn(response.Headers.Location?.OriginalString)
                ?? YouTubeMusicLinks.ListIn(response.RequestMessage?.RequestUri?.OriginalString);
            return (list, list is null ? $"HTTP {(int)response.StatusCode}" : string.Empty);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            return (null, e.GetType().Name);
        }
    }

    public IArtistPictureSource ArtistPictures => this;

    string IArtistPictureSource.Word => "youtube"; // not copy: a log word

    ArtistPhotoSource IArtistPictureSource.Source => ArtistPhotoSource.Deezer;

    // An artist's picture would cost one of the day's hundred searches, and Deezer is asked next for nothing.
    Task<(Uri? Picture, string Outcome)> IArtistPictureSource.FindAsync(string artist, CancellationToken cancellationToken) =>
        Task.FromResult<(Uri?, string)>((null, "not asked"));

    private static string RawId(string trackId) =>
        trackId.StartsWith(IdPrefix, StringComparison.Ordinal) ? trackId[IdPrefix.Length..] : trackId;

    // A label's credits name everyone on the song; the first is who the record is by.
    private static string FirstArtist(Track track) => track.ArtistName.Split(", ")[0];

    // A search says only which videos; what each is comes from asking about them, all at once.
    private async Task<IReadOnlyList<YouTubeVideo>> FindAsync(string query, int most, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        var ids = await AskAsync(
            $"search?part=id&type=video&videoCategoryId=10&maxResults={most}&q={Uri.EscapeDataString(query.Trim())}",
            item => item.TryGetProperty("id", out var id) ? Text(id, "videoId") : string.Empty, cancellationToken);
        return ids is null or { Count: 0 } ? []
            : [.. (await VideosAsync([.. ids.Where(id => id.Length > 0)], cancellationToken) ?? []).OrderByDescending(YouTubeSongs.IsRecording)];
    }

    /// <summary>What YouTube says of these videos, in its order; null when it couldn't be asked.</summary>
    private Task<IReadOnlyList<YouTubeVideo>?> VideosAsync(IReadOnlyList<string> ids, CancellationToken cancellationToken) =>
        AskAsync($"videos?part=snippet,contentDetails&maxResults=50&id={Uri.EscapeDataString(string.Join(',', ids))}", VideoOf, cancellationToken);

    private static YouTubeVideo VideoOf(JsonElement item)
    {
        var about = item.GetProperty("snippet");
        return new(Text(item, "id"), Text(about, "title"), Text(about, "channelTitle"), Text(about, "description"),
            item.TryGetProperty("contentDetails", out var details) ? LengthOf(Text(details, "duration")) : TimeSpan.Zero);
    }

    private static TimeSpan LengthOf(string iso)
    {
        try
        {
            return XmlConvert.ToTimeSpan(iso);
        }
        catch (FormatException)
        {
            return TimeSpan.Zero;
        }
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : string.Empty;

    private async Task<IReadOnlyList<T>?> AskAsync<T>(string question, Func<JsonElement, T> read, CancellationToken cancellationToken)
    {
        try
        {
            using var request = Asking(question);
            using var response = await httpClient.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                Refused(response.StatusCode, body);
                return null;
            }

            using var document = JsonDocument.Parse(body);
            return document.RootElement.TryGetProperty("items", out var items)
                ? [.. items.EnumerateArray().Select(read)]
                : [];
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException
            || (e is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            log?.Invoke($"YOUTUBE MUSIC catalogue not answered ({e.GetType().Name})"); // not copy: a log line
            return null;
        }
    }

    private HttpRequestMessage Asking(string question)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, Api + question);
        request.Headers.Add("X-Goog-Api-Key", key); // in a header, so an address in a log never holds it
        return request;
    }

    private void Refused(HttpStatusCode status, string body)
    {
        log?.Invoke($"YOUTUBE MUSIC catalogue refused: {(IsUsedUp(body) ? "the day’s searches are used up" : $"HTTP {(int)status}")}"); // not copy: a log line
        if (IsKeysFault(status, body))
        {
            health?.MarkFailing(CredentialId, "Google turned the YouTube key away.");
        }
    }

    // A used-up day is a 403 like a turned-away key, and only the second is the key's fault.
    private static bool IsKeysFault(HttpStatusCode status, string body) =>
        !IsUsedUp(body) && AuthFailure.IsHttpCredentialRejection((int)status, body);

    private static bool IsUsedUp(string body) =>
        body.Contains("quotaExceeded", StringComparison.Ordinal) || body.Contains("rateLimitExceeded", StringComparison.Ordinal);
}
