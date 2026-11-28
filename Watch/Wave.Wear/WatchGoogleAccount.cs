using Android.Accounts;
using Android.Content;
using Android.OS;
using Watch.Domain.Keys;
using Watch.Domain.Wave;

namespace Wave.Wear;

/// <summary>
/// The watch's own Google account (A83), through the platform's AccountManager: a read-only Drive token for the first
/// Google account the watch lets Wave see, asked for with no screen and no notification. When Google wants the owner's OK
/// first, it keeps the platform's consent screen (<see cref="Consent"/>) for the app to show when the owner taps. The raw
/// token is kept in memory only, beside the token it became, so a token Google refused can be forgotten by the platform
/// too; nothing is written down and nothing about the token or the account is logged. Every blocking call runs on the
/// pool, waited for at most <see cref="WaveWaits.AccountFetch"/>.
/// </summary>
internal sealed class WatchGoogleAccount(Context context) : IWatchAccount
{
    /// <summary>AccountManager's token type for Drive, read-only, alone (the phone's handover asks for the same, B3).</summary>
    internal const string TokenType = "oauth2:https://www.googleapis.com/auth/drive.readonly";

    internal const string GoogleType = "com.google"; // not copy: Android's account type for a Google account

    private static readonly long Milliseconds = (long)WaveWaits.AccountFetch.TotalMilliseconds;

    private readonly Lock gate = new();
    private string? lastRaw;
    private AccessToken? last;
    private Intent? consent;

    /// <summary>The platform's consent screen, when the last ask was answered with one; null otherwise.</summary>
    public Intent? Consent
    {
        get
        {
            lock (gate)
            {
                return consent;
            }
        }
    }

    /// <summary>The Google accounts the watch lets Wave see.</summary>
    public Account[] Accounts() => AccountManager.Get(context)?.GetAccountsByType(GoogleType) ?? [];

    public Task<WatchAccountAnswer> TokenAsync(CancellationToken cancel) => TokenAsync(null, cancel);

    /// <summary>A token for <paramref name="chosen"/>, or for the first account the watch shows when none is chosen.</summary>
    public async Task<WatchAccountAnswer> TokenAsync(Account? chosen, CancellationToken cancel)
    {
        try
        {
            return await Task.Run(() => Fetch(chosen), cancel).WaitAsync(WaveWaits.AccountFetch, cancel);
        }
        catch (TimeoutException failure)
        {
            WaveLog.Quiet("KEYS the watch’s account didn’t answer in time", failure);
            return new AccountMissing(AccountTrouble.Failed);
        }
    }

    public void Invalidate(AccessToken refused)
    {
        string? raw;
        lock (gate)
        {
            raw = refused.Equals(last) ? lastRaw : null;
            if (raw is not null)
            {
                last = null;
                lastRaw = null;
            }
        }
        if (raw is not null)
        {
            AccountManager.Get(context)?.InvalidateAuthToken(GoogleType, raw);
        }
    }

    // Blocking: on the pool only. notifyAuthFailure false, so Google posts no notification; a consent it wants comes back
    // as the platform's intent, kept for the owner's tap.
    private WatchAccountAnswer Fetch(Account? chosen)
    {
        var manager = AccountManager.Get(context);
        var account = chosen ?? manager?.GetAccountsByType(GoogleType)?.FirstOrDefault();
        if (manager is null || account is null)
        {
            return new AccountMissing(AccountTrouble.NoAccount);
        }

        Bundle? bundle;
        try
        {
            var future = manager.GetAuthToken(account, TokenType, null, false, null, null);
            var raw = future?.GetResult(Milliseconds, Java.Util.Concurrent.TimeUnit.Milliseconds);
            bundle = raw is null ? null : Android.Runtime.Extensions.JavaCast<Bundle>(raw);
        }
        catch (AuthenticatorException failure)
        {
            WaveLog.Warn(KeyLogLines.ProbeRefused(ProbeStep.AccountManager, GoogleRefusals.Of(failure.Message)));
            return new AccountMissing(AccountTrouble.Refused);
        }
        catch (Exception failure) when (failure is Android.Accounts.OperationCanceledException or Java.IO.IOException)
        {
            WaveLog.Warn(KeyLogLines.ProbeFailed(ProbeStep.AccountManager, failure));
            return new AccountMissing(AccountTrouble.Failed);
        }

        if (bundle?.GetString(AccountManager.KeyAuthtoken) is { Length: > 0 } issued)
        {
            if (AccessToken.From(issued) is not { } token)
            {
                WaveLog.Warn(KeyLogLines.Probe(ProbeStep.AccountManager, ProbeOutcome.NotAToken));
                return new AccountMissing(AccountTrouble.Failed);
            }
            lock (gate)
            {
                lastRaw = issued;
                last = token;
                consent = null;
            }
            return new AccountToken(token);
        }

        if (bundle?.GetParcelable(AccountManager.KeyIntent, Java.Lang.Class.FromType(typeof(Intent))) is Intent wanted)
        {
            lock (gate)
            {
                consent = wanted;
            }
            return new AccountConsent();
        }
        return new AccountMissing(AccountTrouble.Failed);
    }
}
