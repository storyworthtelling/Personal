namespace Codex.Domain.Post;

/// <summary>Why a pairing did not finish, as the bridge reports it (bridge.go's pairingReason).</summary>
public enum PairingFailure
{
    WrongEmoji,
    Cancelled,
    TimedOut,
    NoPhone,
    PhoneNotResponding,
    SignedOut,
    /// <summary>Messages on the phone hasn't been seen on this account lately (libgm's phone inactive or not found).</summary>
    PhoneInactive,
    /// <summary>Google's 403 "The caller does not have permission" with its security-check code (TachyonError 49).</summary>
    AttestationRequired,
    /// <summary>Google's 403 "The caller does not have permission": this account may not pair with Messages for Web.</summary>
    NotPermitted,
    Other,
}

/// <summary>
/// The words of the pairing screen. Static and neutral like every error in Post (never voiced),
/// and each failure says what to do next.
/// </summary>
public static class MessagesPairing
{
    public const string SigningIn = "Sign in with the Google account your phone’s Messages uses.";

    public const string Starting = "Asking Google Messages to pair with Post…";

    public const string Paired = "Post is connected to Google Messages.";

    public static string PickEmoji(string emoji) =>
        $"Google Messages will ask you to confirm. Pick {emoji} there.";

    public static string SignInIncomplete(IReadOnlyList<string> missing) =>
        "The sign-in didn’t finish, so there is nothing to pair with yet (missing "
        + string.Join(", ", missing) + "). Sign in again.";

    public static string Describe(PairingFailure failure) => failure switch
    {
        PairingFailure.WrongEmoji => "That wasn’t the emoji Post showed. Try again and pick the one shown here.",
        PairingFailure.Cancelled => "The pairing was turned down in Google Messages. Try again when you are ready.",
        PairingFailure.TimedOut => "Google Messages didn’t get an answer in time. Try again and confirm a little sooner.",
        PairingFailure.NoPhone => "Google couldn’t find Google Messages on any phone for this account. "
            + "Sign in with the account Messages uses.",
        PairingFailure.PhoneNotResponding => "Google Messages on this phone didn’t answer. "
            + "Check the phone is online, then try again.",
        PairingFailure.SignedOut => "Google didn’t accept the sign-in. Sign in again.",
        PairingFailure.PhoneInactive => "Google Messages on this phone hasn’t been seen on this account lately. "
            + "Open Google Messages, check Device pairing uses the same Google account, then try again.",
        PairingFailure.AttestationRequired => "Google asked for a security check the sign-in couldn’t pass. "
            + "Open Google Messages on this phone, then sign in again here.",
        PairingFailure.NotPermitted => "Google won’t let this account pair with Messages for Web. "
            + "Work, school and supervised accounts often can’t, so sign in with the personal Google account Messages uses.",
        _ => "The pairing didn’t finish. Try again; Diagnostics has the details.",
    };

    public static bool WorthRetrying(PairingFailure failure) =>
        failure is not (PairingFailure.NoPhone or PairingFailure.NotPermitted);

    /// <summary>
    /// The reason of a pairing that would not start. The bridge prefixes the failure with its
    /// reason code (bridge.go's pairingReason), as in "notPermitted: starting …"; anything
    /// else, such as a config fetch that failed first, is Other.
    /// </summary>
    public static PairingFailure ReasonOf(string? message)
    {
        var text = message ?? string.Empty;
        var colon = text.IndexOf(':');
        var code = colon > 0 ? text[..colon] : string.Empty;
        return BridgeEvents.Read(
            System.Text.Json.JsonSerializer.Serialize(new { type = "pairFailed", reason = code }))  // not copy: a wire word
            is BridgePairFailed failed ? failed.Reason : PairingFailure.Other;
    }
}

/// <summary>The one line Settings shows about texting.</summary>
public static class TextsSetting
{
    public static string Describe(bool paired, bool connected) =>
        !paired ? "Texts aren’t connected yet. Connect Post to Google Messages to send and read every text here, RCS included."
        : connected ? "Texts go through Google Messages, RCS included."
        : "Connected to Google Messages; Post reconnects the next time a text arrives or Post refreshes.";
}
