using Storyworthtelling.Time;
using Watch.Domain.Keys;

namespace Watch.Domain.Wave;

/// <summary>
/// Wave's fixed words (WD §6, A37; P14 C1): one short sentence at most, never an exclamation, no app named (A48), so the
/// phone is "your phone". The quiet line's three are the mockups' own; no service is ever named (A73). The sign-in check's
/// sentences are a diagnostic screen's, which no mockup draws; its verdict alone names Wave, the app the check is for.
/// </summary>
public static class WaveWords
{
    public const string PlayOnPhone = "Play on phone";

    public const string PlayingOnPhone = "Playing on phone";

    public const string NeedsPhone = "Needs your phone nearby";

    /// <summary>Loading (WD §6's own example): the first answers are on their way, or the song's words are.</summary>
    public const string Finding = "Finding the song.";

    /// <summary>Nothing plays and nothing is queued.</summary>
    public const string NothingQueued = "Nothing is queued.";

    /// <summary>Nothing plays and the phone, which holds the library, is out of reach.</summary>
    public const string PhoneAway = "Your phone isn’t in reach.";

    /// <summary>Started on the watch with no headphones and no phone near to play it instead (A20).</summary>
    public const string NoHeadphones = "Connect headphones to play on this watch.";

    /// <summary>The phone has no such item, or the watch could not fetch it.</summary>
    public const string CantPlay = "This can’t play right now.";

    /// <summary>A track that plays only through the phone, asked to move to the watch (A62).</summary>
    public const string PlaysOnPhone = "This one plays only on your phone.";

    /// <summary>A track or episode whose title the library left blank (a label, not a sentence).</summary>
    public const string Untitled = "Untitled";

    /// <summary>Why a start on the watch plays nothing, or null when it plays.</summary>
    public static string? For(StartPlan plan) => plan switch
    {
        StartPlan.NeedsPhone => NeedsPhone,
        StartPlan.NoHeadphones => NoHeadphones,
        _ => null,
    };

    /// <summary>Why a move did not happen, or null when there is nothing to say (it moved, or there was nothing to move).</summary>
    public static string? For(MoveVerdict verdict) => verdict switch
    {
        MoveVerdict.NeedsPhone => NeedsPhone,
        MoveVerdict.NoHeadphones => NoHeadphones,
        MoveVerdict.StaysOnPhone => PlaysOnPhone,
        _ => null,
    };

    /// <summary>The sign-in check's heading.</summary>
    public const string CheckHeading = "Sign-in check";

    /// <summary>The sign-in check stopped before it finished.</summary>
    public const string CheckStopped = "The check stopped before it finished.";

    /// <summary>The quiet line's words, or null for none.</summary>
    public static string? For(WaveLine line) => line switch
    {
        WaveLine.PlayOnPhone => PlayOnPhone,
        WaveLine.PlayingOnPhone => PlayingOnPhone,
        WaveLine.NeedsPhone => NeedsPhone,
        _ => null,
    };

    /// <summary>What stands between Wave and the owner's music, said plainly; null when nothing does.</summary>
    public static string? For(TokenTrouble trouble) => trouble switch
    {
        TokenTrouble.ConsentOnWatch => "Your music needs your OK on this watch first.",
        TokenTrouble.NoAccountOnWatch => "This watch has no Google account for your music.",
        TokenTrouble.SignInOnPhone => "Sign in again on your phone to play your music.",
        TokenTrouble.NoPhone => "Your music can’t be reached without your phone right now.",
        TokenTrouble.Unreachable => "Your music can’t be reached right now.",
        _ => null,
    };

    /// <summary>The sign-in check's one sentence for a step's outcome.</summary>
    public static string Probe(ProbeStep step, ProbeOutcome outcome, int count = 0) => (step, outcome) switch
    {
        (ProbeStep.Accounts, ProbeOutcome.Found) => $"This watch shows {Quantities.Count(count, "Google account")}.",
        (ProbeStep.Accounts, _) => "This watch shows no Google account.",
        (ProbeStep.Picker, ProbeOutcome.NoPicker) => "This watch has no account picker.",
        (ProbeStep.Picker, ProbeOutcome.PickerShown) => "The account picker opened.",
        (ProbeStep.Picker, ProbeOutcome.Chosen) => "You chose an account.",
        (ProbeStep.Picker, ProbeOutcome.Cancelled) => "You left the picker without choosing.",
        (ProbeStep.Phone, ProbeOutcome.Issued) => "Your phone handed over a token.",
        (ProbeStep.Phone, ProbeOutcome.SignIn) => "Your phone needs you to sign in again.",
        (ProbeStep.Phone, ProbeOutcome.NoPhone) => "No phone with your music is in reach.",
        (ProbeStep.Phone, ProbeOutcome.NoAnswer) => "Your phone didn’t answer.",
        (ProbeStep.Verdict, ProbeOutcome.FromWatch) => "Wave would use this watch’s own token.",
        (ProbeStep.Verdict, ProbeOutcome.FromPhone) => "Wave would use the token from your phone.",
        (ProbeStep.Verdict, _) => "Wave would have no token.",
        (_, ProbeOutcome.Issued) => $"{Way(step)} gave a token.",
        (_, ProbeOutcome.NotAToken) => $"{Way(step)} gave something that isn’t a token.",
        (_, ProbeOutcome.ConsentNeeded) => $"{Way(step)} wants your OK first.",
        (_, ProbeOutcome.ConsentShown) => "The consent screen opened.",
        (_, ProbeOutcome.Cancelled) => "You left the consent screen without answering.",
        (_, ProbeOutcome.Refused) => $"{Way(step)} refused.",
        (_, ProbeOutcome.Failed) => $"{Way(step)} couldn’t finish.",
        (_, ProbeOutcome.Skipped) => $"{Way(step)} had no account to ask for.",
        _ => $"{Way(step)} said {outcome}.",
    };

    // The step, as the check's screen names it.
    private static string Way(ProbeStep step) => step switch
    {
        ProbeStep.AccountManager => "The account manager",
        ProbeStep.Consent => "The consent screen",
        ProbeStep.Picker => "The account picker",
        ProbeStep.Phone => "Your phone",
        _ => "This watch",
    };
}
