using Storyworthtelling.Updates;

namespace Hardcover.Domain.Vault;

/// <summary>
/// What Hardcover makes of Flyleaf's one-shot passphrase hand-over (H25). The verdict never holds the passphrase:
/// the receiver keeps the one it was given only when <see cref="HandoverVerdict.Kept"/>, and logs only the line.
/// </summary>
public static class VaultHandover
{
    public static HandoverVerdict Read(int? version, string? passphrase)
    {
        if (version is not { } v)
        {
            return HandoverVerdict.Refused("no version");
        }
        if (v > HardcoverContract.Version)
        {
            return HandoverVerdict.Refused("newer version");
        }
        if (string.IsNullOrWhiteSpace(passphrase))
        {
            return HandoverVerdict.Refused("empty");
        }
        return new HandoverVerdict(true, HardcoverContract.ResultKept, "VAULT HANDOVER kept");
    }
}

public sealed record HandoverVerdict(bool Kept, int ResultCode, string LogLine)
{
    public static HandoverVerdict Refused(string why) =>
        new(false, HardcoverContract.ResultRefused, "VAULT HANDOVER refused: " + why);
}
