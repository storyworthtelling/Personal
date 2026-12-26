using Android.Content;
using Codex.Domain.Credentials;
using Codex.Infrastructure.Music;
using Codex.Ui;
using Codex.Ui.Voice;
using Storyworthtelling.Voice.Secrets;

namespace Score;

/// <summary>
/// What this phone keeps of Apple Music: the developer token Score signed, and this person's sign-in with the country
/// their subscription is in. The key the token is signed with stays in the vault.
/// </summary>
public sealed class AppleMusicStore(Context context)
{
    private const string PreferencesName = "apple_music"; // not copy: a preferences file
    private const string DeveloperTokenKey = "developerToken";
    private const string DeveloperExpiresKey = "developerExpires";
    private const string UserTokenKey = "userToken";
    private const string StorefrontKey = "storefront";
    private const string EndedKey = "signInEnded";

    private ISharedPreferences Prefs => context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;

    public AppleToken? DeveloperToken
    {
        get => Prefs.GetString(DeveloperTokenKey, null) is { Length: > 0 } token
            ? new(token, DateTimeOffset.FromUnixTimeSeconds(Prefs.GetLong(DeveloperExpiresKey, 0)))
            : null;
        set => Prefs.Edit()!
            .PutString(DeveloperTokenKey, value?.Value)!
            .PutLong(DeveloperExpiresKey, value?.Expires.ToUnixTimeSeconds() ?? 0)!
            .Apply();
    }

    /// <summary>This person's token, or null when nobody is signed in or Apple has ended it.</summary>
    public string? UserToken => SignInEnded || Prefs.GetString(UserTokenKey, null) is not { Length: > 0 } token ? null : token;

    public string Storefront => Prefs.GetString(StorefrontKey, null) is { Length: > 0 } storefront
        ? storefront
        : AppleMusicCatalogClient.DefaultStorefront;

    /// <summary>Apple turned the sign-in away. Remembered, so the vault's copy of the same dead one isn't put back.</summary>
    public bool SignInEnded => Prefs.GetBoolean(EndedKey, false);

    public void SignIn(string userToken, string? storefront) => Prefs.Edit()!
        .PutString(UserTokenKey, userToken)!
        .PutString(StorefrontKey, storefront)!
        .Remove(EndedKey)!
        .Apply();

    public void EndSignIn() => Prefs.Edit()!.PutBoolean(EndedKey, true)!.Apply();

    public void SignOut() => Prefs.Edit()!.Remove(UserTokenKey)!.Remove(StorefrontKey)!.Remove(EndedKey)!.Apply();
}

/// <summary>
/// The two halves of Apple Music's access and where each is kept: the household's MusicKit key in the shared vault, and
/// this person's sign-in in their own, so a reset costs a passphrase rather than a setup.
/// </summary>
public sealed class AppleMusicAccess(Context context)
{
    private const string LogTag = "AppleMusic"; // not copy: a log source

    // A phone with no key asks its vault at most this often, or every artist's photo would open the vault again.
    private static readonly TimeSpan AskAgain = TimeSpan.FromMinutes(10);
    private static DateTimeOffset notBefore = DateTimeOffset.MinValue;

    private readonly AppleMusicStore store = new(context);

    private static SecretsVaultAccess Vault() => new(new Score.Google.DeviceAccountTokenProvider().GetAccessToken, "Score");

    /// <summary>
    /// The developer token: the phone's own while it has months left, else one signed with the vault's key. A phone that
    /// can't reach the vault uses the one it has until it stops working. Null when there is none to be had.
    /// </summary>
    public async Task<string?> DeveloperTokenAsync(CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var held = store.DeveloperToken;
        if (held is { } good && !good.NeedsAnother(now))
        {
            return good.Value;
        }

        if (now >= notBefore)
        {
            notBefore = now + AskAgain;
            if (await SignFromVaultAsync(now, cancellationToken) is { } signed)
            {
                notBefore = DateTimeOffset.MinValue;
                store.DeveloperToken = signed;
                return signed.Value;
            }
        }

        return held is { } old && old.Works(now) ? old.Value : null;
    }

    private static async Task<AppleToken?> SignFromVaultAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            var loaded = await Vault().Service.LoadAsync(cancellationToken);
            if (loaded.Status != SecretsVaultStatus.Loaded || loaded.Vault.AppleMusic is not { PrivateKey.Length: > 0 } kept)
            {
                return null;
            }

            var key = new AppleMusicKey(kept.TeamId, kept.KeyId, kept.PrivateKey);
            if (key.Problem() is not null)
            {
                HeadLog.Warn(LogTag, "APPLE MUSIC the vault’s key can’t sign");
                return null;
            }

            HeadLog.Info(LogTag, "APPLE MUSIC developer token signed");
            return AppleDeveloperToken.Sign(key, now);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            // Its shape only: a message can quote what the vault held.
            HeadLog.Quiet(LogTag, "APPLE MUSIC developer token not signed", failure);
            return null;
        }
    }

    /// <summary>
    /// Keeps a new key: the token signed with it on this phone, the key itself in the vault. What the vault said, since the
    /// phone works either way and only the copy may have failed.
    /// </summary>
    public async Task<SecretsVaultPublishResult> KeepKeyAsync(AppleMusicKey key, AppleToken token, CancellationToken cancellationToken)
    {
        store.DeveloperToken = token;
        return await Vault().Service.PublishAsync(
            vault => vault with
            {
                AppleMusic = vault.AppleMusic with { TeamId = key.TeamId, KeyId = key.KeyId, PrivateKey = key.PrivateKey },
            },
            cancellationToken);
    }

    /// <summary>Apple turned the developer token away: the phone's copy goes, so the next is signed with the vault's key as
    /// it is now, and Settings says so.</summary>
    public void KeyRefused()
    {
        store.DeveloperToken = null;
        notBefore = DateTimeOffset.MinValue;
        HeadCredentialHealth.Store().MarkFailing(CredentialIds.AppleMusic, "Apple Music turned Score’s key away.");
    }

    public void SignInEnded() => store.EndSignIn();

    public async Task<bool> SignedInAsync(string userToken, string? storefront, CancellationToken cancellationToken)
    {
        store.SignIn(userToken, storefront);
        return await Vault().Personal.PublishAsync(
            vault => vault with
            {
                AppleMusicAccount = vault.AppleMusicAccount with { UserToken = userToken, Storefront = storefront ?? string.Empty },
            },
            cancellationToken);
    }

    /// <summary>Signing out reaches the vault too, or the next launch would put the account back.</summary>
    public async Task SignOutAsync(CancellationToken cancellationToken)
    {
        store.SignOut();
        await Vault().Personal.PublishAsync(
            vault => vault with { AppleMusicAccount = new Storyworthtelling.Voice.Secrets.AppleMusicAccount() }, cancellationToken);
    }

    /// <summary>The sign-in from this person's vault, only when this phone has none of its own.</summary>
    public async Task RestoreAsync(CancellationToken cancellationToken)
    {
        if (store.UserToken is not null || store.SignInEnded)
        {
            return;
        }

        var loaded = await Vault().Personal.LoadAsync(cancellationToken);
        if (loaded.Status == PersonalVaultStatus.Loaded && loaded.Vault.AppleMusicAccount is { UserToken.Length: > 0 } account)
        {
            store.SignIn(account.UserToken, account.Storefront);
        }
    }
}
