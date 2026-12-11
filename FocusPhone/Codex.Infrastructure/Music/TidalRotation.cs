namespace Codex.Infrastructure.Music;

/// <summary>Whether a TIDAL refresh handed back a new refresh token.</summary>
public enum TidalRotationKind
{
    Unchanged,
    Rotated,
}

/// <summary>How the backup of a rotated refresh token to the person's own vault went.</summary>
public enum TidalBackUp
{
    /// <summary>The person's vault now holds the new token.</summary>
    Published,

    /// <summary>The vault would not take it (no passphrase, a refused or unreadable file): said by the vault's own trail.</summary>
    NotPublished,

    /// <summary>The publish threw.</summary>
    Failed,
}

/// <summary>
/// P14 E3, A22: each person's TIDAL sign-in is backed up to their own personal vault, so a reset restores it. TIDAL rotates the
/// refresh token on a refresh and the old one stops working, so a rotation is backed up as well as kept on the phone; otherwise the
/// vault would hold a dead token and a reset would restore it. Pure. The line is words only: never a token, a user id or an account.
/// </summary>
public static class TidalRotation
{
    public static TidalRotationKind Of(string held, TidalTokenPollResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Status == TidalTokenPollStatus.Success
            && !string.IsNullOrEmpty(result.RefreshToken)
            && !string.Equals(result.RefreshToken, held, StringComparison.Ordinal)
                ? TidalRotationKind.Rotated
                : TidalRotationKind.Unchanged;
    }

    public static string Line(TidalBackUp backUp) => backUp switch
    {
        TidalBackUp.Published => "TIDAL refresh token rotated; backed up to this person’s vault",
        TidalBackUp.NotPublished => "TIDAL refresh token rotated; not backed up, so a reset would need a new sign-in",
        TidalBackUp.Failed => "TIDAL refresh token rotated; the backup failed, so a reset would need a new sign-in",
        _ => throw new ArgumentOutOfRangeException(nameof(backUp), backUp, "This backup outcome has no line. Give it one on purpose."),
    };

    /// <summary>Anything but a landed backup is a WARN for the weekly log.</summary>
    public static bool IsProblem(TidalBackUp backUp) => backUp != TidalBackUp.Published;
}
