using Storyworthtelling.Google;
using Storyworthtelling.Google.Android;

namespace Score.Google;

/// <summary>
/// The read-only Drive token Score hands Wave on the watch (plan §2.4, A61, B3; P14 C1), the fallback to the watch's own
/// account (A83). It is a token of its own type, apart from Score's full-Drive one (which writes the taste summary back),
/// so handing it over never touches the phone's own; it is fetched through the shared kit's AccountManager path for the
/// account Score signed in with, held in memory by the kit's cache, and never written down or logged. A refused sign-in
/// is reported where Score's own is (<see cref="DeviceAccountTokenProvider.SignInHealth"/>), and Score's sign-in asks for
/// this type's consent too, since Android keys a consent by the token-type string.
/// </summary>
internal static class WristTokenSource
{
    /// <summary>AccountManager's token type for Drive, read-only, alone.</summary>
    internal static readonly string TokenType = GoogleScopes.ToTokenType(GoogleScopes.DriveReadonly);

    private static readonly DeviceAccountTokens Tokens =
        new DeviceAccountTokens(() => MusicSettingsStore.GoogleAccountEmail, TokenType, DeviceAccountTokenProvider.NotSignedIn, DeviceAccountTokenProvider.SignInHealth);

    /// <summary>A token for the wrist: the kit's cached one while it lasts, else a fresh one. Blocking work runs on the pool.</summary>
    public static Task<string> Fetch() => Tokens.GetAccessToken();

    /// <summary>Forgets <paramref name="raw"/> here and in AccountManager, so the next fetch is a fresh token with its whole life.</summary>
    public static void Forget(string raw) => Tokens.Forget(raw);
}
