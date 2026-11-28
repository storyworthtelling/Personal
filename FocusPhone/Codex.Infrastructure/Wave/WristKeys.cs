using Watch.Domain.Keys;
using Watch.Domain.Updates;

namespace Codex.Infrastructure.Wave;

/// <summary>What the phone does with a message on the keys path (<see cref="WristKeys.Turn"/>).</summary>
public abstract record KeysTurn;

/// <summary>An ask from the wrist: fetch a token of <paramref name="Scope"/> and answer it.</summary>
public sealed record KeysAnswer(TokenScope Scope) : KeysTurn;

/// <summary>Nothing to answer: a message the codec refused, or the watch's half of the contract arriving at the phone.</summary>
public sealed record KeysIgnored : KeysTurn;

/// <summary>What fetching the wrist's token on the phone came to.</summary>
public abstract record PhoneFetch;

/// <summary>A token as the platform gave it (<paramref name="Raw"/>, held in memory only), fetched at <paramref name="At"/>.</summary>
public sealed record PhoneFetched(string Raw, DateTimeOffset At) : PhoneFetch
{
    public override string ToString() => "PhoneFetched { [access token] }";
}

/// <summary>Google wants the owner to sign in again, or confirm, on the phone; or nobody has signed in to Score yet.</summary>
public sealed record PhoneSignIn : PhoneFetch;

/// <summary>Anything else: no network, a timeout, the platform refusing for a reason it did not name.</summary>
public sealed record PhoneUnfetched : PhoneFetch;

/// <summary>The last token the phone handed the wrist, in memory only: as fetched, and when it was handed.</summary>
public sealed record Handed(string Raw, DateTimeOffset FetchedAt, DateTimeOffset HandedAt)
{
    public override string ToString() => "Handed { [access token] }";
}

/// <summary>What the phone does before it answers an ask.</summary>
public enum FetchPlan
{
    /// <summary>Fetch one: nothing was handed in this process.</summary>
    Fetch,

    /// <summary>Hand the same one again: the last was handed within a minute, so this ask crossed it.</summary>
    Reuse,

    /// <summary>Have the platform forget the one handed last, then fetch a fresh one with its whole life.</summary>
    ForgetThenFetch,
}

/// <summary>
/// Score's half of the handed-over token (plan §2.4, A61, B3; P14 C1), the pure decisions: an ask from Wave is answered once,
/// on the node that asked, with a read-only Drive token or with why not (<see cref="TokenNone"/>). Each ask but one crossing
/// another gets a freshly fetched token, so a token Google refused on the wrist is never handed back, and its life is the
/// phone's own reuse window less what has passed since it was fetched. Post and Flyleaf answer nothing on this path (B3).
/// It logs nothing; the listener logs through <c>KeyLogLines</c>.
/// </summary>
public static class WristKeys
{
    /// <summary>What the phone does with a message read on the keys path: an ask is answered, and nothing else is.</summary>
    public static KeysTurn Turn(ContractRead<KeyMessage> read) =>
        read is { Accepted: true, Message: TokenAsk ask } ? new KeysAnswer(ask.Scope) : new KeysIgnored();

    /// <summary>
    /// What the phone does before it answers: fetch, or, when it handed one before, hand the same one again only to an ask
    /// that crossed it (within <see cref="KeyLimits.AskSpacing"/>, the least time between the wrist's own asks), and
    /// otherwise forget it first, since the wrist asks again only when it has none, its own is nearly done, or Google refused it.
    /// </summary>
    public static FetchPlan Plan(Handed? last, DateTimeOffset now)
    {
        if (last is null)
        {
            return FetchPlan.Fetch;
        }
        return now - last.HandedAt < KeyLimits.AskSpacing ? FetchPlan.Reuse : FetchPlan.ForgetThenFetch;
    }

    /// <summary>
    /// The answer: the token, for the phone's own reuse window less what has passed since it was fetched, in whole seconds
    /// (a clock that stepped back gives no more than the window); or why not. Something of no token's shape is never handed.
    /// </summary>
    public static KeyMessage Answer(TokenScope scope, PhoneFetch fetched, DateTimeOffset now)
    {
        switch (fetched)
        {
            case PhoneFetched { Raw: var raw, At: var at } when AccessToken.From(raw) is { } token:
                var age = now - at;
                var left = KeyLimits.LongestHold - (age > TimeSpan.Zero ? age : TimeSpan.Zero);
                var seconds = (long)Math.Floor(left.TotalSeconds);
                return seconds >= 1
                    ? new TokenHandoff(scope, token, TimeSpan.FromSeconds(seconds))
                    : new TokenNone(scope, TokenRefusal.Failed);
            case PhoneSignIn:
                return new TokenNone(scope, TokenRefusal.SignIn);
            default:
                return new TokenNone(scope, TokenRefusal.Failed);
        }
    }

    /// <summary>The answer's outcome, for the log line.</summary>
    public static KeyOutcome Outcome(KeyMessage answer) => answer switch
    {
        TokenHandoff => KeyOutcome.Answered,
        TokenNone { Why: TokenRefusal.SignIn } => KeyOutcome.SignIn,
        _ => KeyOutcome.Failed,
    };
}

/// <summary>
/// The phone's waits for an ask from the wrist (after Post's <c>DashReplies</c>, B2): the whole turn, the one-at-a-time gate,
/// the platform's fetch and the answer. Chosen, not measured. An answer that does not land is dropped and counted, never
/// queued or tried again: the wrist asks again when it needs to.
/// </summary>
public sealed class KeyReplies
{
    /// <summary>The whole of one ask: waiting its turn, fetching and answering.</summary>
    public static readonly TimeSpan TurnWait = TimeSpan.FromSeconds(45);

    /// <summary>How long an ask waits for the one before it (one at a time) before it is dropped as busy.</summary>
    public static readonly TimeSpan GateWait = TimeSpan.FromSeconds(15);

    /// <summary>How long the platform's fetch of a token is waited for (AccountManager's own call may run on past it).</summary>
    public static readonly TimeSpan FetchWait = TimeSpan.FromSeconds(20);

    /// <summary>How long the one answer to the wrist is waited for.</summary>
    public static readonly TimeSpan ReplyWait = TimeSpan.FromSeconds(10);

    private int missed;

    /// <summary>An answer the wrist did not take; the count since the last one that landed.</summary>
    public int Missed() => Interlocked.Increment(ref missed);

    /// <summary>An answer landed: the count starts again.</summary>
    public void Landed() => Interlocked.Exchange(ref missed, 0);
}
