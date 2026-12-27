using Android.Content;
using Codex.Domain.Credentials;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Ui;
using Codex.Ui.Http;

namespace Score;

/// <summary>TIDAL as Score's streaming service. Not in the build: see <see cref="StreamingService"/>.</summary>
public sealed class TidalStreaming : StreamingService
{
    // TIDAL's own catalogue coverage is the deciding factor for this, not the owner's locale, so it is fixed rather than
    // read from the phone.
    private const string CountryCode = "US"; // not copy: a country code

    public override string Name => "TIDAL";

    public override string IdPrefix => "tidal:"; // not copy: a media-id prefix

    public override string CredentialId => CredentialIds.Tidal;

    public override Type SignInScreen => typeof(TidalPairingActivity);

    public override string SavedSongs => "savedTidalTracks"; // not copy: a preferences file

    public override bool CanPlay => !TidalPlayerFactory.GaveUp;

    public override IReadOnlyList<string> SavedElsewhere => [YouTubeMusicStreaming.Saved];

    public override string MoveKey => "becameTidal"; // not copy: a preferences key

    public override bool IsSignedIn(Context context) => new TidalAccountStore(context).Load() is not null;

    public override string SignInWords(Context context) => "Sign in to TIDAL";

    public override async Task<IStreamingCatalog?> CatalogAsync(Context context, CancellationToken cancellationToken)
    {
        var token = await new TidalAccessTokenProvider(context).RefreshAsync(cancellationToken);
        return token.Status == TidalTokenPollStatus.Success && token.AccessToken is { Length: > 0 } accessToken
            ? new Catalog(accessToken, IdPrefix)
            : null;
    }

    public override Task RestoreAsync(Context context, CancellationToken cancellationToken) =>
        new TidalAccountSync(context).RestoreAsync(cancellationToken);

    public override async Task<Func<IStreamEngine>?> PrepareAsync(
        Android.App.Application application, CancellationToken cancellationToken)
    {
        const string LogTag = "PlaybackService.Tidal"; // not copy: a log source

        // Asked by TidalCredentialsProvider each time the SDK wants fresh credentials, over the player's whole life, not
        // just once here.
        var tokenProvider = new TidalAccessTokenProvider(application);
        var probe = await tokenProvider.RefreshAsync(cancellationToken);
        if (probe.Status != TidalTokenPollStatus.Success)
        {
            HeadLog.Warn(LogTag, $"Stored TIDAL refresh token did not exchange (status={probe.Status}); skipping the TIDAL session.");
            return null;
        }

        var credentials = new TidalCredentialsProvider(fresh => tokenProvider.RefreshAsync(CancellationToken.None, fresh));
        if (TidalPlayerFactory.Create(application, credentials, appVersion: "1.0.0") is not { } player)
        {
            AudioDiagnostics.LogWarning(LogTag, "TidalPlayerFactory.Create returned null; skipping the TIDAL session.");
            return null;
        }

        return () => new TidalPlaybackBridge(player);
    }

    private sealed class Catalog(string accessToken, string idPrefix) : IStreamingCatalog
    {
        private readonly TidalCatalogClient client = new(HeadHttp.Shared);

        public IArtistPictureSource ArtistPictures => new TidalArtistPictures(HeadHttp.Shared, accessToken, CountryCode);

        public Task<IReadOnlyList<Track>> SearchAsync(string query, CancellationToken cancellationToken) =>
            client.SearchAsync(accessToken, query, CountryCode, cancellationToken);

        // TIDAL's client says null for a song it doesn't carry and for one it couldn't ask about alike.
        public async Task<StreamLookup> LookUpAsync(string trackId, CancellationToken cancellationToken) =>
            new(true, await client.GetTrackAsync(accessToken, Raw(trackId), CountryCode, cancellationToken));

        public Task<string?> ArtworkUrlAsync(string trackId, CancellationToken cancellationToken) =>
            client.GetTrackArtworkUrlAsync(accessToken, Raw(trackId), CountryCode, cancellationToken);

        public Task<IReadOnlyList<Track>> AlbumTracksAsync(string trackId, CancellationToken cancellationToken) =>
            client.GetAlbumTracksAsync(accessToken, Raw(trackId), CountryCode, cancellationToken);

        private string Raw(string trackId) =>
            trackId.StartsWith(idPrefix, StringComparison.Ordinal) ? trackId[idPrefix.Length..] : trackId;
    }
}
