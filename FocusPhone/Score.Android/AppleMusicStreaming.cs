using Android.Content;
using Codex.Domain.Credentials;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Ui;
using Codex.Ui.Http;

namespace Score;

/// <summary>Apple Music as Score's streaming service.</summary>
public sealed class AppleMusicStreaming : StreamingService
{
    public const string ServiceName = "Apple Music";

    public override string Name => ServiceName;

    public override string IdPrefix => AppleMusicCatalogClient.IdPrefix;

    public override string CredentialId => CredentialIds.AppleMusic;

    public override Type SignInScreen => typeof(AppleMusicActivity);

    public override string SavedSongs => "savedAppleTracks"; // not copy: a preferences file

    public override IReadOnlyList<string> SavedElsewhere => [YouTubeMusicStreaming.Saved, "savedTidalTracks"]; // not copy: preferences files

    public override string MoveKey => "became"; // not copy: a preferences key

    public override bool IsSignedIn(Context context) => new AppleMusicStore(context).UserToken is not null;

    public override string SignInWords(Context context) =>
        new AppleMusicStore(context).DeveloperToken is null ? "Set up Apple Music" : "Sign in to Apple Music";

    public override async Task<IStreamingCatalog?> CatalogAsync(Context context, CancellationToken cancellationToken) =>
        await new AppleMusicAccess(context).DeveloperTokenAsync(cancellationToken) is { } token
            ? new AppleMusicCatalogClient(HeadHttp.Shared, token, new AppleMusicStore(context).Storefront)
            : null;

    public override Task RestoreAsync(Context context, CancellationToken cancellationToken) =>
        new AppleMusicAccess(context).RestoreAsync(cancellationToken);

    public override async Task<Func<IStreamEngine>?> PrepareAsync(
        Android.App.Application application, CancellationToken cancellationToken)
    {
        if (await new AppleMusicAccess(application).DeveloperTokenAsync(cancellationToken) is null)
        {
            HeadLog.Warn("AppleMusic", "APPLE MUSIC no developer token; skipping the streaming session"); // not copy: a log line
            return null;
        }

        return () => new AppleMusicEngine(application);
    }
}
