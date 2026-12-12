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

    // ---- browse, podcasts and the queue (P14 C4; mock: Browse, Podcasts) ----

    /// <summary>Browse's first row, in Wave's colour (mock: Browse).</summary>
    public const string SearchByVoice = "Search by voice";

    public const string Playlists = "Playlists";

    /// <summary>Now playing's way into Browse (Phase 2, release 1).</summary>
    public const string Library = "Library";

    public const string Artists = "Artists";

    public const string Albums = "Albums";

    public const string Genres = "Genres";

    public const string Songs = "Songs";

    /// <summary>The queue after what plays (mock: Podcasts' heading).</summary>
    public const string UpNext = "Up next";

    public const string Podcasts = "Podcasts";

    /// <summary>The podcasts' last row: every show the owner follows.</summary>
    public const string AllShows = "All shows";

    public const string UnknownArtist = "Unknown artist";

    public const string UnknownAlbum = "Unknown album";

    public const string UnknownGenre = "Unknown genre";

    /// <summary>An episode the owner has heard (a label).</summary>
    public const string Heard = "Heard";

    /// <summary>Under the Undo ring, as Dash's (mock: Filed, with Undo).</summary>
    public const string TapToUndo = "Tap to undo";

    public const string LibraryEmpty = "Your library is empty.";

    /// <summary>Loading: the library's words are on their way.</summary>
    public const string OpeningLibrary = "Opening your library.";

    public const string NothingFound = "Nothing by that name.";

    public const string NothingUpNext = "Nothing is up next.";

    public const string QueueFull = "The queue is full.";

    /// <summary>The watch has no dictation to search with.</summary>
    public const string NoDictation = "This watch can’t listen for a search.";

    /// <summary>The dictation's prompt.</summary>
    public const string WhatToPlay = "What to play?";

    /// <summary>A removal from the queue, said over the Undo ring.</summary>
    public static string Removed(string title) => $"{title} removed.";

    /// <summary>An episode's time left from its resume point: "38 min left".</summary>
    public static string Left(TimeSpan left) => $"{Quantities.Duration(left)} left";

    /// <summary>Why an edit of the queue didn't happen, or null when it did.</summary>
    public static string? For(QueueRefusal refusal) => refusal switch
    {
        QueueRefusal.Full => QueueFull,
        QueueRefusal.WrongKind => CantPlay,
        _ => null,
    };

    /// <summary>A song's or an episode's choice.</summary>
    public static string For(ItemChoice choice) => choice switch
    {
        ItemChoice.Play => "Play",
        ItemChoice.PlayNext => "Play next",
        ItemChoice.AddToEnd => "Add to the end",
        _ => "Remove",
    };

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

    // ---- the tile and cadence tempo (P14 C5) ----

    /// <summary>The tile's name in the system's list of tiles (mock: Tile: Now playing).</summary>
    public const string NowPlaying = "Now playing";

    /// <summary>The tile's place line: the watch plays it.</summary>
    public const string OnThisWatch = "On this watch";

    /// <summary>The tile's place line: the phone plays it.</summary>
    public const string OnYourPhone = "On your phone";

    /// <summary>Browse's row and the screen's heading.</summary>
    public const string MatchSteps = "Match your steps";

    public const string TurnOn = "Turn on";

    public const string TurnOff = "Turn off";

    public const string AskAgain = "Ask again";

    public const string CantCountSteps = "This watch can’t count your steps.";

    public const string StepsOff = "Music on this watch follows your steps when you walk or run.";

    /// <summary>The step counter refused, said where it happened.</summary>
    public const string StepsRefused = "Your steps can’t be counted without your OK.";

    public const string StepsWaiting = "Your music on this watch will follow your steps.";

    public const string StepsStill = "Walk or run to set the tempo.";

    /// <summary>The cadence, said plainly: "112 steps a minute".</summary>
    public static string Steps(int perMinute) => $"{Quantities.Count(perMinute, "step")} a minute";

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
