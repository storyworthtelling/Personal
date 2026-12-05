namespace Watch.Domain.Keys;

/// <summary>One step of the sign-in check (A83, P14 C1), in the order it runs.</summary>
public enum ProbeStep
{
    /// <summary>How many Google accounts the watch lets Wave see.</summary>
    Accounts,

    /// <summary>With none, whether the system's account picker opens on the watch, and what the owner chose.</summary>
    Picker,

    /// <summary>
    /// A read-only Drive token through AccountManager, asked without a screen. (Play services' GoogleAuthUtil is not asked:
    /// Microsoft's binding of play-services-auth-base does not carry the class.)
    /// </summary>
    AccountManager,

    /// <summary>The consent screen Google asked for, shown, and what the owner said.</summary>
    Consent,

    /// <summary>The phone's handover (B3): an ask to Score on <see cref="WatchIdentity.GoogleKeysPath"/>, and its answer.</summary>
    Phone,

    /// <summary>What Wave's token source would use, the watch's own account first (<see cref="WatchTokenSource"/>).</summary>
    Verdict,
}

/// <summary>What one step of the check found.</summary>
public enum ProbeOutcome
{
    /// <summary>Accounts the watch shows Wave (with a count).</summary>
    Found,

    /// <summary>No account the watch shows Wave.</summary>
    NoneVisible,

    /// <summary>The picker opened.</summary>
    PickerShown,

    /// <summary>No picker on this watch.</summary>
    NoPicker,

    /// <summary>The owner chose an account in the picker.</summary>
    Chosen,

    /// <summary>The owner left the picker or the consent screen without an answer.</summary>
    Cancelled,

    /// <summary>A token was issued (never written: only that one came).</summary>
    Issued,

    /// <summary>Something came back as the token that is not a token's shape.</summary>
    NotAToken,

    /// <summary>Google asked for the owner's OK first.</summary>
    ConsentNeeded,

    /// <summary>The consent screen was shown.</summary>
    ConsentShown,

    /// <summary>Google refused (with a <see cref="GoogleRefusal"/>).</summary>
    Refused,

    /// <summary>The step failed (with the exception's type).</summary>
    Failed,

    /// <summary>The step had nothing to work on: no account to ask for.</summary>
    Skipped,

    /// <summary>The phone has no token until the owner signs in again there.</summary>
    SignIn,

    /// <summary>No phone carrying Score was in reach.</summary>
    NoPhone,

    /// <summary>The phone was asked and did not answer within the wait.</summary>
    NoAnswer,

    /// <summary>The verdict: the watch's own account's token.</summary>
    FromWatch,

    /// <summary>The verdict: the phone's handed token.</summary>
    FromPhone,

    /// <summary>The verdict: no token from either.</summary>
    Neither,
}

/// <summary>The sign-in check's last two steps, as outcomes: the phone's answer and the token source's verdict.</summary>
public static class SignInVerdict
{
    public static ProbeOutcome Of(TokenFrom from) => from switch
    {
        TokenFrom.Watch => ProbeOutcome.FromWatch,
        TokenFrom.Phone => ProbeOutcome.FromPhone,
        _ => ProbeOutcome.Neither,
    };

    /// <summary>The phone's answer to the check's ask, or, with none, whether a phone was found to ask.</summary>
    public static ProbeOutcome OfPhone(KeyMessage? answer, bool phoneFound) => answer switch
    {
        TokenHandoff => ProbeOutcome.Issued,
        TokenNone { Why: TokenRefusal.SignIn } => ProbeOutcome.SignIn,
        TokenNone => ProbeOutcome.Failed,
        _ => phoneFound ? ProbeOutcome.NoAnswer : ProbeOutcome.NoPhone,
    };
}

/// <summary>The few refusals Google names in an auth error's text, as fixed words, so the check can say which without the text.</summary>
public enum GoogleRefusal
{
    /// <summary>The app's package and signature are not registered as an OAuth client.</summary>
    Unregistered,

    /// <summary>The owner has to grant the scope first.</summary>
    NeedsPermission,

    /// <summary>The account's credentials were refused.</summary>
    BadAuthentication,

    /// <summary>The service is turned off for the account.</summary>
    ServiceDisabled,

    /// <summary>The scope asked for is not one Google knows.</summary>
    InvalidScope,

    /// <summary>A network error.</summary>
    Network,

    /// <summary>None of these.</summary>
    Other,
}

/// <summary>
/// The sign-in check's pure half (A83): which <see cref="GoogleRefusal"/> an auth error's text names. The text itself is
/// never logged, written or shown, since it can carry whatever the call was given; only the fixed word it matched.
/// </summary>
public static class GoogleRefusals
{
    // The words Google's auth errors are known to carry, each with the refusal it names, matched without regard to case.
    private static readonly (string Word, GoogleRefusal Refusal)[] Words =
    [
        ("UNREGISTERED_ON_API_CONSOLE", GoogleRefusal.Unregistered),
        ("NeedPermission", GoogleRefusal.NeedsPermission),
        ("BadAuthentication", GoogleRefusal.BadAuthentication),
        ("ServiceDisabled", GoogleRefusal.ServiceDisabled),
        ("INVALID_SCOPE", GoogleRefusal.InvalidScope),
        ("NetworkError", GoogleRefusal.Network),
    ];

    public static GoogleRefusal Of(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return GoogleRefusal.Other;
        }
        foreach (var (word, refusal) in Words)
        {
            if (text.Contains(word, StringComparison.OrdinalIgnoreCase))
            {
                return refusal;
            }
        }
        return GoogleRefusal.Other;
    }
}
