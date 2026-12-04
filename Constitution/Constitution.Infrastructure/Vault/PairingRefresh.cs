using Storyworthtelling.Voice.Health;

namespace Constitution.Infrastructure.Vault;

/// <summary>
/// Whether a delivery should read the shared vault for the reMarkable pairing before it sends. The rule for taking the vault's value is the
/// suite's own (<c>VaultRestore</c>: a missing pairing, or one the tablet refused, yields to a different one in the vault), so this only decides
/// when to ask. A working or untried pairing is left alone, which spares every delivery a Drive read it does not need.
/// </summary>
public static class PairingRefresh
{
    public static bool Needed(string? local, CredentialHealth health)
    {
        ArgumentNullException.ThrowIfNull(health);
        return string.IsNullOrWhiteSpace(local) || health.Status == CredentialStatus.Failing;
    }
}
