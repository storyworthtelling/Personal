using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Codex.Domain.Design;
using Codex.Domain.Music;

namespace Codex.Infrastructure.Music;

/// <summary>What a look for an artist's photo found: the picture and where it came from, or nothing, and one word
/// per source on how it went (for the log, so never the artist's name). <see cref="Answered"/> is false when no
/// source could be asked at all (no network): that is not "they have no photo".</summary>
public sealed record ArtistPhotoSearch(ArtistPhotoSource? Source, byte[]? Bytes, IReadOnlyList<string> Steps, bool Answered = true);

/// <summary>
/// Finds an artist's photo the way the owner asked (Dec 2026): from their official website if possible, otherwise the
/// music service. The site is found through MusicBrainz (keyless; its "official homepage" link), and its photo is the
/// picture the site offers for itself (<see cref="OfficialSitePhoto"/>). Then TIDAL's own artist picture, when Score
/// is signed in, then Deezer's (keyless), the catalogue Score already asks for tempo. Every failure is a word in the
/// steps, never an exception: a page that has no photo still works.
/// </summary>
public sealed class ArtistPhotoFinder(HttpClient httpClient)
{
    // Big enough for any press photo; past this it is not a picture meant for a page.
    private const int MaxPictureBytes = 12 * 1024 * 1024;
    private const int MaxPageBytes = 1024 * 1024;
    private const int PreferredPx = 750;

    // MusicBrainz asks every client to name itself; this names the app, never its owner.
    private const string ClientName = "Score/1.0 (a personal music player)"; // not copy: a User-Agent

    private static readonly JsonSerializerOptions SerializerOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Looks in order until a picture <paramref name="usable"/> accepts (the phone decodes it: a logo-sized
    /// image is not a photo of them).</summary>
    public async Task<ArtistPhotoSearch> FindAsync(
        string artist, string? tidalToken, string countryCode, Func<byte[], bool> usable, CancellationToken cancellationToken)
    {
        var steps = new List<string>();
        var answered = false;
        if (string.IsNullOrWhiteSpace(artist))
        {
            return new(null, null, steps);
        }

        var sources = new (string Word, ArtistPhotoSource Source, Func<Task<(Uri? Picture, string Outcome)>> Find)[]
        {
            ("site", ArtistPhotoSource.ArtistSite, () => FromSiteAsync(artist, cancellationToken)),
            ("tidal", ArtistPhotoSource.Tidal, () => FromTidalAsync(artist, tidalToken, countryCode, cancellationToken)),
            ("deezer", ArtistPhotoSource.Deezer, () => FromDeezerAsync(artist, cancellationToken)),
        };

        foreach (var (word, source, find) in sources)
        {
            try
            {
                var (picture, outcome) = await find();
                answered = true;
                if (picture is null)
                {
                    steps.Add($"{word}: {outcome}");
                    continue;
                }

                var bytes = await PictureAsync(picture, cancellationToken);
                if (bytes is null || !usable(bytes))
                {
                    steps.Add($"{word}: picture unusable");
                    continue;
                }

                steps.Add($"{word}: found");
                return new(source, bytes, steps);
            }
            catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException or UriFormatException)
            {
                steps.Add($"{word}: failed ({e.GetType().Name})");
            }
        }

        return new(null, null, steps, answered);
    }

    private async Task<(Uri?, string)> FromSiteAsync(string artist, CancellationToken cancellationToken)
    {
        var query = Uri.EscapeDataString($"artist:\"{artist}\"");
        var found = await Read<MusicBrainzSearch>(
            $"https://musicbrainz.org/ws/2/artist/?query={query}&limit=5&fmt=json", null, cancellationToken);
        var match = (found?.Artists ?? []).FirstOrDefault(a => a.Score >= 90 && FilterMatch.Equals(a.Name, artist));
        if (match?.Id is not { Length: > 0 } id)
        {
            return (null, "no match");
        }

        var links = await Read<MusicBrainzArtist>(
            $"https://musicbrainz.org/ws/2/artist/{Uri.EscapeDataString(id)}?inc=url-rels&fmt=json", null, cancellationToken);
        var homepage = (links?.Relations ?? [])
            .Where(r => r.Type == "official homepage" && r.Ended != true) // not copy: MusicBrainz's relation type
            .Select(r => Uri.TryCreate(r.Url?.Resource, UriKind.Absolute, out var page) ? page : null)
            .FirstOrDefault(page => page is not null && (page.Scheme == Uri.UriSchemeHttps || page.Scheme == Uri.UriSchemeHttp));
        if (homepage is null)
        {
            return (null, "no homepage");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, homepage);
        using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return (null, $"homepage {(int)response.StatusCode}");
        }

        var html = Encoding.UTF8.GetString(await Capped(response, MaxPageBytes, cancellationToken) ?? []);
        var picture = OfficialSitePhoto.ImageIn(html, response.RequestMessage?.RequestUri ?? homepage);
        return picture is null ? (null, "no picture") : (picture, "found");
    }

    private async Task<(Uri?, string)> FromTidalAsync(
        string artist, string? token, string countryCode, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(token))
        {
            return (null, "not signed in");
        }

        const string Api = "https://openapi.tidal.com/v2/"; // not copy: an address
        var country = Uri.EscapeDataString(countryCode);
        var search = await Read<TidalList>(
            $"{Api}searchResults?filter%5Bquery%5D={Uri.EscapeDataString(artist.Trim())}&countryCode={country}", token, cancellationToken);
        if (search?.Data?.FirstOrDefault()?.Id is not { Length: > 0 } resultId)
        {
            return (null, "no match");
        }

        var result = await Read<TidalOne>(
            $"{Api}searchResults/{Uri.EscapeDataString(resultId)}?countryCode={country}&include=artists", token, cancellationToken);
        var match = (result?.Included ?? []).FirstOrDefault(r => r.Type == "artists" && FilterMatch.Equals(r.Attributes?.Name, artist));
        if (match?.Id is not { Length: > 0 } artistId)
        {
            return (null, "no match");
        }

        var art = await Read<TidalOne>(
            $"{Api}artists/{Uri.EscapeDataString(artistId)}?countryCode={country}&include=profileArt", token, cancellationToken);
        var files = (art?.Included ?? []).FirstOrDefault(r => r.Type == "artworks")?.Attributes?.Files;
        if (files is not { Count: > 0 })
        {
            return (null, "no picture");
        }

        // The smallest that still fills the page; with none that large, the largest on offer.
        var href = files.Where(f => (f.Meta?.Width ?? 0) >= PreferredPx).OrderBy(f => f.Meta!.Width).Select(f => f.Href).FirstOrDefault()
            ?? files.OrderByDescending(f => f.Meta?.Width ?? 0).First().Href;
        return Uri.TryCreate(href, UriKind.Absolute, out var picture) ? (picture, "found") : (null, "no picture");
    }

    private async Task<(Uri?, string)> FromDeezerAsync(string artist, CancellationToken cancellationToken)
    {
        var found = await Read<DeezerArtists>(
            $"https://api.deezer.com/search/artist?q={Uri.EscapeDataString(artist.Trim())}", null, cancellationToken);
        var match = (found?.Data ?? []).FirstOrDefault(a => FilterMatch.Equals(a.Name, artist));
        if (match is null)
        {
            return (null, "no match");
        }

        // Deezer gives every artist an address; one with no picture has an empty hash and draws a silhouette.
        return Uri.TryCreate(match.PictureXl, UriKind.Absolute, out var picture) && !picture.AbsolutePath.Contains("/artist//", StringComparison.Ordinal)
            ? (picture, "found")
            : (null, "no picture");
    }

    private async Task<byte[]?> PictureAsync(Uri address, CancellationToken cancellationToken)
    {
        using var response = await httpClient.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        var type = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
        if (!response.IsSuccessStatusCode || !type.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
            || type.Contains("svg", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return await Capped(response, MaxPictureBytes, cancellationToken);
    }

    /// <summary>The body, or null when it runs past the cap.</summary>
    private static async Task<byte[]?> Capped(HttpResponseMessage response, int cap, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength > cap)
        {
            return null;
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var kept = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (kept.Length + read > cap)
            {
                return null;
            }

            kept.Write(buffer, 0, read);
        }

        return kept.ToArray();
    }

    private async Task<T?> Read<T>(string url, string? bearer, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        if (request.RequestUri!.Host == "musicbrainz.org")
        {
            request.Headers.TryAddWithoutValidation("User-Agent", ClientName);
        }

        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        return JsonSerializer.Deserialize<T>(json, SerializerOptions);
    }

    private sealed record MusicBrainzSearch(List<MusicBrainzHit>? Artists = null);

    private sealed record MusicBrainzHit(string? Id = null, string? Name = null, int Score = 0);

    private sealed record MusicBrainzArtist(List<MusicBrainzRelation>? Relations = null);

    private sealed record MusicBrainzRelation(string? Type = null, bool? Ended = null, MusicBrainzUrl? Url = null);

    private sealed record MusicBrainzUrl(string? Resource = null);

    private sealed record TidalList(List<TidalResource>? Data = null);

    private sealed record TidalOne(TidalResource? Data = null, List<TidalResource>? Included = null);

    private sealed record TidalResource(string? Id = null, string? Type = null, TidalAttributes? Attributes = null);

    private sealed record TidalAttributes(string? Name = null, List<TidalFile>? Files = null);

    private sealed record TidalFile(string? Href = null, TidalFileMeta? Meta = null);

    private sealed record TidalFileMeta(int? Width = null, int? Height = null);

    private sealed record DeezerArtists(List<DeezerArtist>? Data = null);

    private sealed record DeezerArtist(string? Name = null, [property: System.Text.Json.Serialization.JsonPropertyName("picture_xl")] string? PictureXl = null);
}
