using System.Net.Http.Headers;
using System.Text.Json;
using Codex.Domain.Design;
using Codex.Domain.Music;

namespace Codex.Infrastructure.Music;

/// <summary>TIDAL's own artist pictures, asked with its access token. Kept with the TIDAL path Score no longer streams from.</summary>
public sealed class TidalArtistPictures(HttpClient httpClient, string? token, string countryCode) : IArtistPictureSource
{
    private const int PreferredPx = 750;

    private static readonly JsonSerializerOptions SerializerOptions = new() { PropertyNameCaseInsensitive = true };

    public string Word => "tidal"; // not copy: a log word

    public ArtistPhotoSource Source => ArtistPhotoSource.Tidal;

    public async Task<(Uri? Picture, string Outcome)> FindAsync(string artist, CancellationToken cancellationToken)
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

    private async Task<T?> Read<T>(string url, string bearer, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return JsonSerializer.Deserialize<T>(await response.Content.ReadAsStringAsync(cancellationToken), SerializerOptions);
    }

    private sealed record TidalList(List<TidalResource>? Data = null);

    private sealed record TidalOne(TidalResource? Data = null, List<TidalResource>? Included = null);

    private sealed record TidalResource(string? Id = null, string? Type = null, TidalAttributes? Attributes = null);

    private sealed record TidalAttributes(string? Name = null, List<TidalFile>? Files = null);

    private sealed record TidalFile(string? Href = null, TidalFileMeta? Meta = null);

    private sealed record TidalFileMeta(int? Width = null, int? Height = null);
}
