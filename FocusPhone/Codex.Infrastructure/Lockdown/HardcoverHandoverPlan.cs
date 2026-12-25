using Storyworthtelling.Updates;

namespace Codex.Infrastructure.Lockdown;

/// <summary>What Flyleaf knows when it considers handing Hardcover the passphrase: never the passphrase itself.</summary>
public sealed record HandoverFacts(bool HardcoverInstalled, bool Kept, bool HasPassphrase, DateTimeOffset? LastTried);

/// <summary>
/// Release 2 of the Hardcover move (H25): Flyleaf hands Hardcover the vault passphrase once Hardcover is
/// installed, over the signature-protected <see cref="HardcoverContract.VaultHandoverAction"/>. Once Hardcover
/// answers kept it is never sent again; a refusal or silence is tried a day later, never in a loop.
/// </summary>
public static class HardcoverHandoverPlan
{
    public static readonly TimeSpan RetryAfter = TimeSpan.FromDays(1);

    public static bool Due(HandoverFacts facts, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (!facts.HardcoverInstalled || facts.Kept || !facts.HasPassphrase)
        {
            return false;
        }
        return facts.LastTried is not { } last || now - last >= RetryAfter;
    }

    public static bool Kept(int resultCode) => resultCode == HardcoverContract.ResultKept;

    public static string Line(int resultCode) => Kept(resultCode) ? "HARDCOVER handover kept" : "HARDCOVER handover refused";
}
