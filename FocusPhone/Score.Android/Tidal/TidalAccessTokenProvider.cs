using Android.Content;
using Codex.Infrastructure.Music;
using Codex.Ui;
using Codex.Ui.Voice;
using Storyworthtelling.Voice.Secrets;
using Codex.Ui.Http;

namespace Score;

/// <summary>
/// Turns a stored <see cref="TidalAccountStore"/> refresh token into a fresh access
/// token — reading the app's <c>TidalSecrets.ClientId</c>/<c>ClientSecret</c> from the
/// shared vault each time, since nothing keeps them any closer than that.
///
/// Pulled out on its own because two different callers need exactly this: TIDAL's
/// SDK re-asks for credentials over a Player's whole lifetime, so
/// <c>TidalCredentialsProvider</c> in <see cref="PlaybackService"/> wraps this as its
/// repeatable refresh function; a catalogue search just needs one token for one call.
/// Same degrade-quietly shape either way — no account, no vault, or a rejected token
/// all just come back as a non-Success <see cref="TidalTokenPollResult"/> for the
/// caller to react to, never an exception.
///
/// <para>A token is kept for the process until a minute before it expires (efficiency audit §3), so a search, a
/// pick or each track of a saved album no longer opens the vault and refreshes. The player's credentials provider
/// passes <c>fresh: true</c>: the SDK asks again when it needs a new token, and handing back the kept one would
/// answer that with the token it had.</para>
/// </summary>
public sealed class TidalAccessTokenProvider(Context context)
{
    private const string LogTag = "TidalToken";
    private static readonly TidalTokenCache Kept = new();

    /// <summary>The portal app's client id, as the vault last gave it; the player's credentials carry it.</summary>
    internal static string ClientId { get; private set; } = string.Empty;

    public async Task<TidalTokenPollResult> RefreshAsync(CancellationToken cancellationToken, bool fresh = false)
    {
        if (!fresh && Kept.Current(DateTimeOffset.UtcNow) is { } current)
        {
            return current;
        }

        var account = new TidalAccountStore(context).Load();
        if (account is null)
        {
            return new TidalTokenPollResult(TidalTokenPollStatus.Denied);
        }

        var vaultAccess = new SecretsVaultAccess(
            new Score.Google.DeviceAccountTokenProvider().GetAccessToken, "Score");
        var vaultResult = await vaultAccess.Service.LoadAsync(cancellationToken);
        if (vaultResult.Status != SecretsVaultStatus.Loaded || string.IsNullOrEmpty(vaultResult.Vault.Tidal.ClientId))
        {
            return new TidalTokenPollResult(TidalTokenPollStatus.Error);
        }

        ClientId = vaultResult.Vault.Tidal.ClientId;
        var result = await new TidalAuthClient(HeadHttp.Shared).RefreshAsync(
            vaultResult.Vault.Tidal.ClientId, vaultResult.Vault.Tidal.ClientSecret, account.RefreshToken,
            cancellationToken);

        // A rotated refresh token invalidates the old one on TIDAL's side, so the new
        // one has to be saved immediately or the next refresh fails.
        if (!string.IsNullOrEmpty(result.RefreshToken))
        {
            new TidalAccountStore(context).Save(new TidalAccount(account.UserId, result.RefreshToken));
        }

        // ...and backed up to this person's own vault (P14 E3, A22), or a reset would restore the dead one. Not awaited: playback
        // waits for the access token, not for Drive. The backup reads the store as it publishes (release E fix round), so of two
        // rotations close together the newest always wins, whichever backup finishes last.
        if (TidalRotation.Of(account.RefreshToken, result) == TidalRotationKind.Rotated)
        {
            _ = BackUpRotationAsync();
        }

        // The player streams whole tracks only for a user's credentials, so the user id is found wherever it is.
        result = result with { UserId = TidalPlayerCredentials.UserId(result, account.UserId) };
        Kept.Keep(result, DateTimeOffset.UtcNow);
        return result;
    }

    private async Task BackUpRotationAsync()
    {
        TidalBackUp backUp;
        try
        {
            // What the phone holds now, not the token this refresh brought: a later rotation may already have replaced it.
            if (new TidalAccountStore(context).Load() is not { } held)
            {
                HeadLog.Info(LogTag, "TIDAL the rotated sign-in wasn’t backed up: the phone no longer holds one");
                return;
            }

            backUp = await new TidalAccountSync(context).BackUpAsync(held, CancellationToken.None)
                ? TidalBackUp.Published
                : TidalBackUp.NotPublished;
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            // Its shape only: a message can quote what the vault held.
            HeadLog.Quiet(LogTag, TidalRotation.Line(TidalBackUp.Failed), failure);
            return;
        }

        if (TidalRotation.IsProblem(backUp))
        {
            HeadLog.Warn(LogTag, TidalRotation.Line(backUp));
        }
        else
        {
            HeadLog.Info(LogTag, TidalRotation.Line(backUp));
        }
    }
}
