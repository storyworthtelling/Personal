namespace Watch.Domain.Beat;

/// <summary>What opening a held session came to.</summary>
public enum HeldOpening
{
    /// <summary>It opened and read as a session.</summary>
    Opened,

    /// <summary>It can never open: its seal doesn't match, its key is gone for good, or it opened and isn't a session.</summary>
    Unopenable,

    /// <summary>It didn't open this time for a reason that may pass: kept, and tried again later.</summary>
    NotNow,
}

/// <summary>
/// Whether a held session that didn't open is let go (P14 release D fix round, A29). It is the only copy until Constitution says
/// kept, so it goes only when it can never open: AES-GCM's tag refused it (<see cref="BadTag"/>: the file damaged, or sealed under a
/// key the keystore no longer has), the key was permanently invalidated (<see cref="KeyGone"/>), or it opened and isn't a session.
/// Anything else (a keystore busy or not yet unlocked after a restart, a provider that stumbled) keeps it for the next try. Pure:
/// a failure is named by its type, as the platform's exceptions are bound.
/// </summary>
public static class HeldOpenings
{
    /// <summary>The seal's tag didn't match (<c>javax.crypto.AEADBadTagException</c>).</summary>
    public const string BadTag = "AEADBadTagException";

    /// <summary>The key can never be used again (<c>android.security.keystore.KeyPermanentlyInvalidatedException</c>).</summary>
    public const string KeyGone = "KeyPermanentlyInvalidatedException";

    /// <param name="failureType">The failure's type name, never its message.</param>
    public static HeldOpening Failed(string failureType) =>
        failureType is BadTag or KeyGone ? HeldOpening.Unopenable : HeldOpening.NotNow;

    /// <summary>A file that decrypted: a session, or something that never will be one.</summary>
    public static HeldOpening Decoded(bool isSession) => isSession ? HeldOpening.Opened : HeldOpening.Unopenable;

    /// <summary>Whether the held file is deleted.</summary>
    public static bool LetGo(HeldOpening opening) => opening == HeldOpening.Unopenable;
}
