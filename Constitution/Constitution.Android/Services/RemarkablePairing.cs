using Android.Content;
using Codex.Ui.Voice;
using Constitution.Infrastructure.Vault;
using Storyworthtelling.Voice.Health;

namespace Constitution.Services;

/// <summary>
/// Brings the household's reMarkable pairing in from the shared vault before a delivery, when this phone has none or the tablet refused it.
/// The pairing is made once, in Foreword, and lives in the vault (D85); Constitution only keeps a copy, and until now that copy was mended at
/// launch, so a worker that ran without the app open delivered with a dead copy for as long as the app stayed closed.
///
/// <para>It never blocks a delivery for long (the vault read is bounded) and never fails one: whatever happens, the delivery goes on and says
/// what it found. The restore leaves its own line in the vault trail, so a pairing that was or was not mended is in the log.</para>
/// </summary>
public static class RemarkablePairing
{
    /// <summary>The longest a delivery waits for the vault before it goes on with what it has.</summary>
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

    public static async Task RefreshAsync(Context context, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(context);
        var appContext = context.ApplicationContext ?? context;
        var health = HeadCredentialHealth.Store().Load().Get(SharedCredentialIds.Remarkable);
        if (!PairingRefresh.Needed(new ConstitutionConnections(appContext).RemarkableDeviceToken, health))
        {
            return;
        }

        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        bounded.CancelAfter(Wait);
        try
        {
            await ConstitutionVaults.Create(appContext).RestoreAsync(bounded.Token);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            // Only the wait ran out, not the caller leaving: the delivery goes on with the pairing it has, and says so if that fails.
        }
    }
}
