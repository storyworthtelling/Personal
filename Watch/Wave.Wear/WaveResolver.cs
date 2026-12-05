using System.Collections.Concurrent;
using AndroidX.Media3.DataSource;
using Watch.Domain.Keys;
using Watch.Domain.Wave;
using Watch.Domain.Wave.Sources;

namespace Wave.Wear;

/// <summary>
/// The watch's one HTTP seam (W-6.1.2; <c>TheWatchHoldsNoVaultTests</c>): the player names each item by an address of Wave's
/// own (<see cref="SourceFetch.ItemAddress"/>), and as the player opens it this turns it into the real request, from the
/// whereabouts held in memory: an owned track's Drive media address with the read-only token in an Authorization header and
/// nowhere else, an episode's own address with none. The token is asked of the token source (the watch's own account first,
/// the phone second), waited for at most <see cref="WaveWaits.Token"/> on the player's loading thread, never the main one, and
/// remembered for the item, so a 401 lets go of exactly that token. Nothing is logged and nothing is written down.
/// </summary>
internal sealed class WaveResolver(HeldSources held, WatchTokenSource tokens) : Java.Lang.Object, ResolvingDataSource.IResolver
{
    private readonly ConcurrentDictionary<string, AccessToken> used = new(StringComparer.Ordinal);

    public DataSpec? ResolveDataSpec(DataSpec? dataSpec)
    {
        if (dataSpec is null || SourceFetch.IdOf(dataSpec.Uri?.ToString()) is not { } id)
        {
            throw new Java.IO.IOException("Wave plays only its own items.");
        }
        if (SourceFetch.For(held.For(id)) is not { } request)
        {
            throw new Java.IO.IOException("Wave doesn’t know where this item is fetched from.");
        }

        var resolved = dataSpec.WithUri(Android.Net.Uri.Parse(request.Address)!)!;
        if (!request.Bearer)
        {
            return resolved;
        }

        var token = TokenFor(id);
        used[id] = token;
        var headers = new Dictionary<string, string> { ["Authorization"] = token.BearerHeader() };
        return resolved.WithAdditionalHeaders(headers);
    }

    public Android.Net.Uri? ResolveReportedUri(Android.Net.Uri? uri) => uri;

    /// <summary>The token the item was last fetched with, so a refusal lets go of that one.</summary>
    public AccessToken? Used(string id) => used.TryGetValue(id, out var token) ? token : null;

    // Blocking, on the player's loading thread only, bounded.
    private AccessToken TokenFor(string id)
    {
        WatchTokenAnswer answer;
        try
        {
            answer = tokens.TokenAsync(CancellationToken.None).WaitAsync(WaveWaits.Token).GetAwaiter().GetResult();
        }
        catch (TimeoutException failure)
        {
            used.TryRemove(id, out _);
            throw new Java.IO.IOException("Wave’s token didn’t come in time.", Java.Lang.Throwable.FromException(failure));
        }
        return answer.Token ?? throw new Java.IO.IOException("Wave has no token to fetch with.");
    }
}
