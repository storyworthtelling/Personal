namespace Watch.Domain.Keys;

/// <summary>What the watch's own Google account said when Wave asked it for a read-only Drive token (A83).</summary>
public abstract record WatchAccountAnswer;

/// <summary>A token, from the watch's own account.</summary>
public sealed record AccountToken(AccessToken Token) : WatchAccountAnswer;

/// <summary>Google wants the owner's OK on the watch first: one consent screen, the first time (A83).</summary>
public sealed record AccountConsent : WatchAccountAnswer;

/// <summary>No token, and why.</summary>
public sealed record AccountMissing(AccountTrouble Why) : WatchAccountAnswer;

/// <summary>Why the watch's own account gave no token.</summary>
public enum AccountTrouble
{
    /// <summary>No Google account on this watch that Wave can see.</summary>
    NoAccount,

    /// <summary>Google refused this watch's sign-in, or this watch can't issue such a token at all.</summary>
    Refused,

    /// <summary>Anything else: no network, a timeout, an answer that could not be read.</summary>
    Failed,
}

/// <summary>
/// The watch's own Google account (A83), on the watch: <c>AccountManager</c> in the watch kit. It never shows a screen: when
/// Google wants consent it says so (<see cref="AccountConsent"/>), and the app shows the screen when the owner taps.
/// </summary>
public interface IWatchAccount
{
    Task<WatchAccountAnswer> TokenAsync(CancellationToken cancel);

    /// <summary>Google refused <paramref name="refused"/>: the platform is told to forget it, so the next ask fetches a fresh one.</summary>
    void Invalidate(AccessToken refused);
}

/// <summary>
/// The phone's handover (B3, A61): an ask on <see cref="WatchIdentity.GoogleKeysPath"/> to the phone's Score, and its answer,
/// or null when no phone was in reach or none answered within the wait.
/// </summary>
public interface IPhoneKeys
{
    Task<KeyMessage?> AskAsync(TokenAsk ask, CancellationToken cancel);
}

/// <summary>Where the token in hand came from.</summary>
public enum TokenFrom
{
    None,
    Watch,
    Phone,
}

/// <summary>What stands between Wave and a token, said plainly (<c>WaveWords</c>).</summary>
public enum TokenTrouble
{
    None,

    /// <summary>The watch's own account wants the owner's OK on the watch.</summary>
    ConsentOnWatch,

    /// <summary>The watch has no Google account Wave can see.</summary>
    NoAccountOnWatch,

    /// <summary>The phone has no token until the owner signs in again there.</summary>
    SignInOnPhone,

    /// <summary>The watch's account gave none and no phone was in reach to hand one over.</summary>
    NoPhone,

    /// <summary>Neither could answer, for any other reason.</summary>
    Unreachable,
}

/// <summary>
/// A token, where it came from, and what stands in the way of the watch's own account (<paramref name="Trouble"/>, None
/// when the watch's own account gave it). With no token, the trouble is the one the owner can do most about.
/// </summary>
public sealed record WatchTokenAnswer(AccessToken? Token, TokenFrom From, TokenTrouble Trouble);

/// <summary>
/// Wave's read-only Drive token (A83, P14 C1): the watch's own Google account first, so Drive music keeps playing with the
/// phone off (A15), and the phone's handover second (B3's <see cref="TokenHold"/>), so a watch whose account gives none still
/// plays while the phone is on. Every token is held in memory only, in two <see cref="TokenHold"/>s, and never written down;
/// one Google refused is let go wherever it is held (<see cref="Refused"/>). When neither can answer it says why
/// (<see cref="TokenTrouble"/>). One ask at a time; safe from more than one thread. It logs nothing itself: each answer and each
/// let-go is told to <see cref="TokenRoutes"/>, which says each outcome once (P14 C4).
/// </summary>
public sealed class WatchTokenSource(IWatchAccount account, IPhoneKeys phone, Func<DateTimeOffset> clock, TokenRoutes? routes = null)
{
    /// <summary>After the watch's account failed for a passing reason, it is not asked again within this.</summary>
    public static readonly TimeSpan AccountSpacing = TimeSpan.FromMinutes(1);

    /// <summary>After the watch's account had none to give (no account, a refusal), it is asked again after this.</summary>
    public static readonly TimeSpan AccountRecheck = TimeSpan.FromMinutes(15);

    private readonly SemaphoreSlim oneAtATime = new(1, 1);
    private readonly TokenHold own = new();
    private readonly TokenHold handed = new();
    private readonly Lock gate = new();
    private DateTimeOffset accountNotBefore = DateTimeOffset.MinValue;
    private bool consentWanted;
    private AccountTrouble? accountTrouble;
    private TokenTrouble phoneTrouble;

    /// <summary>A token, and where from; each answer is told to the routes, when there are any (P14 C4).</summary>
    public async Task<WatchTokenAnswer> TokenAsync(CancellationToken cancel)
    {
        var answer = await AnswerAsync(cancel);
        routes?.Answered(answer);
        return answer;
    }

    private async Task<WatchTokenAnswer> AnswerAsync(CancellationToken cancel)
    {
        await oneAtATime.WaitAsync(cancel);
        try
        {
            var now = clock();
            if (own.Current(now) is { } held)
            {
                return new WatchTokenAnswer(held, TokenFrom.Watch, TokenTrouble.None);
            }

            if (AccountDue(now))
            {
                var answer = await account.TokenAsync(cancel);
                if (Heard(answer, now) is { } mine)
                {
                    return new WatchTokenAnswer(mine, TokenFrom.Watch, TokenTrouble.None);
                }
            }

            var watchTrouble = WatchTrouble();
            now = clock();
            if (handed.AskDue(now))
            {
                handed.Asked(now);
                Heard(await phone.AskAsync(new TokenAsk(TokenScope.DriveReadOnly), cancel), now);
            }
            if (handed.Current(clock()) is { } theirs)
            {
                return new WatchTokenAnswer(theirs, TokenFrom.Phone, watchTrouble);
            }
            return new WatchTokenAnswer(null, TokenFrom.None, Neither(watchTrouble));
        }
        finally
        {
            oneAtATime.Release();
        }
    }

    /// <summary>Google refused <paramref name="token"/> (a 401 from Drive): it is let go wherever it is held.</summary>
    public void Refused(AccessToken token)
    {
        if (own.Forget(token))
        {
            account.Invalidate(token);
            lock (gate)
            {
                accountNotBefore = DateTimeOffset.MinValue;
            }
            routes?.Refused(TokenFrom.Watch);
        }
        if (handed.Forget(token))
        {
            routes?.Refused(TokenFrom.Phone);
        }
    }

    /// <summary>The owner said OK on the consent screen: the watch's account is asked again at the next need.</summary>
    public void Consented()
    {
        lock (gate)
        {
            consentWanted = false;
            accountNotBefore = DateTimeOffset.MinValue;
        }
    }

    public override string ToString() => "WatchTokenSource { [access tokens held in memory] }";

    private bool AccountDue(DateTimeOffset now)
    {
        lock (gate)
        {
            return !consentWanted && now >= accountNotBefore;
        }
    }

    // The watch's own account answered: a token is held for the phone's reuse window, since the platform says nothing of
    // how long it lasts; anything else is remembered, and the account left alone for its spacing.
    private AccessToken? Heard(WatchAccountAnswer answer, DateTimeOffset now)
    {
        lock (gate)
        {
            switch (answer)
            {
                case AccountToken token:
                    accountTrouble = null;
                    own.Take(new TokenHandoff(TokenScope.DriveReadOnly, token.Token, KeyLimits.LongestHold), now);
                    return token.Token;
                case AccountConsent:
                    consentWanted = true;
                    return null;
                case AccountMissing { Why: AccountTrouble.Failed }:
                    accountTrouble = AccountTrouble.Failed;
                    accountNotBefore = now + AccountSpacing;
                    return null;
                case AccountMissing missing:
                    accountTrouble = missing.Why;
                    accountNotBefore = now + AccountRecheck;
                    return null;
                default:
                    return null;
            }
        }
    }

    // The phone answered, or did not: a handoff is held for its life; a refusal lets go of what it handed before.
    private void Heard(KeyMessage? answer, DateTimeOffset now)
    {
        lock (gate)
        {
            switch (answer)
            {
                case TokenHandoff handoff:
                    handed.Take(handoff, now);
                    phoneTrouble = TokenTrouble.None;
                    break;
                case TokenNone none:
                    handed.Refused(none);
                    phoneTrouble = none.Why == TokenRefusal.SignIn ? TokenTrouble.SignInOnPhone : TokenTrouble.Unreachable;
                    break;
                default:
                    phoneTrouble = TokenTrouble.NoPhone;
                    break;
            }
        }
    }

    // What stands in the way of the watch's own account.
    private TokenTrouble WatchTrouble()
    {
        lock (gate)
        {
            if (consentWanted)
            {
                return TokenTrouble.ConsentOnWatch;
            }
            return accountTrouble == AccountTrouble.NoAccount ? TokenTrouble.NoAccountOnWatch : TokenTrouble.None;
        }
    }

    // With no token from either, the one the owner can do most about: the watch's own account, then the phone.
    private TokenTrouble Neither(TokenTrouble watchTrouble)
    {
        lock (gate)
        {
            if (watchTrouble != TokenTrouble.None)
            {
                return watchTrouble;
            }
            return phoneTrouble == TokenTrouble.None ? TokenTrouble.Unreachable : phoneTrouble;
        }
    }
}
