namespace Watch.Domain;

/// <summary>
/// The watch's frozen identifiers (P14 plan §4), each a string literal in this one class and held by
/// <c>WatchInvariantsTests</c>. None of them fails at build time if it moves: the Data Layer delivers only between apps of
/// one package and one signature, a listener hears only the paths it names, the platform remembers a component by its
/// registered name and a preference by its key. A literal, never <c>nameof</c>: renaming a type must not rename a wire.
/// </summary>
public static class WatchIdentity
{
    // ---- packages (plan §2.2, PC1): each watch app carries its phone app's package; the face has its own ----

    /// <summary>Dash, Post's watch half.</summary>
    public const string DashPackage = "com.storyworthtelling.focusphone.communication";

    /// <summary>Wave, Score's watch half.</summary>
    public const string WavePackage = "com.storyworthtelling.focusphone.audio";

    /// <summary>Beat, Constitution's watch half.</summary>
    public const string BeatPackage = "com.storyworthtelling.constitution";

    /// <summary>The Point installer, Flyleaf's watch half (PC8): Flyleaf sends it every watch APK.</summary>
    public const string InstallerPackage = "com.storyworthtelling.focusphone.launcher";

    /// <summary>Point, the face: code-free, so it needs no phone partner and has a package of its own.</summary>
    public const string FacePackage = "com.storyworthtelling.watch.point";

    /// <summary>Every suite package that can be on the watch, in a fixed order.</summary>
    public static readonly IReadOnlyList<string> Packages = [DashPackage, WavePackage, BeatPackage, InstallerPackage, FacePackage];

    // ---- the Data Layer (plan §2.5) ----

    /// <summary>
    /// Flyleaf → installer, over <c>ChannelClient</c>: a channel opened on this path, then <c>/</c> and the transfer's own
    /// name (<c>UpdatePaths</c>), carries a versioned header and one APK.
    /// </summary>
    public const string UpdateApkPath = "/update/apk";

    /// <summary>Flyleaf ↔ installer, over <c>MessageClient</c>: the phone asks what the watch has, the watch reports it.</summary>
    public const string UpdateInstalledPath = "/update/installed";

    /// <summary>What the installer advertises (its <c>android_wear_capabilities</c>), so Flyleaf can find the watch.</summary>
    public const string InstallerCapability = "point-installer";

    // ---- Dash's contracts (plan §2.5, P14 W-4.1.1): Post on the phone, Dash on the watch ----

    /// <summary>Post → Dash: the correspondences waiting. Dash asks on the same path.</summary>
    public const string DashPeoplePath = "/dash/people";

    /// <summary>Post → Dash: the last messages of one correspondence. Dash asks on the same path.</summary>
    public const string DashThreadPath = "/dash/thread";

    /// <summary>Dash → Post: a reply or a new text; Post answers how it went on the same path.</summary>
    public const string DashSendPath = "/dash/send";

    /// <summary>Dash → Post: file a correspondence or some of its messages.</summary>
    public const string DashFilePath = "/dash/file";

    /// <summary>Dash → Post: delete a correspondence or some of its messages, undo-first.</summary>
    public const string DashDeletePath = "/dash/delete";

    /// <summary>Dash → Post: take back a file or a delete inside its window.</summary>
    public const string DashUndoPath = "/dash/undo";

    /// <summary>Dash → Post: a correspondence read on the watch is read on the phone (A14).</summary>
    public const string DashReadPath = "/dash/read";

    /// <summary>Dash → Post: the note dictated for a call (A13).</summary>
    public const string DashCallNotePath = "/dash/call-note";

    /// <summary>Post → Dash: people-only mail lines (A11). Dash asks on the same path.</summary>
    public const string DashMailPath = "/dash/mail";

    /// <summary>
    /// Dash → Post: one photo of a conversation, asked by its attachment id; Post answers on the same path with the picture
    /// shrunk on the phone to fit one message (P14 B5, W-5.1.3).
    /// </summary>
    public const string DashPhotoPath = "/dash/photo";

    /// <summary>
    /// Post → Dash: the phone's whole Rolodex, a page at a time, each contact its name and an id and never a number
    /// (P14 B6, W-5.1.2; PC6). Dash asks for each page on the same path.
    /// </summary>
    public const string DashRolodexPath = "/dash/rolodex";

    /// <summary>
    /// Post → Dash: a text just arrived that the phone itself alerts for, by its correspondence and whether its sender is
    /// starred in the phone's contacts, and nothing else (P14 B8): the wrist's two short taps (WD §7, A12). Told once, to a
    /// wrist in reach, and never queued; nothing answers it.
    /// </summary>
    public const string DashArrivedPath = "/dash/arrived";

    /// <summary>
    /// Dash → Post: a call back from a person's conversation, asked by its correspondence; Post answers on the same path with
    /// the number its own Call would ring, or none (Release 2, the owner's ruling: the LTE watch places the call itself). The
    /// one Dash answer that carries a number: held in memory for that one call, handed to the platform, never shown or kept.
    /// </summary>
    public const string DashDialPath = "/dash/dial";

    /// <summary>
    /// Dash → Post: a batch of the wrist's own log lines (Release 2, as Wave's and Beat's relays), written into Post's log for
    /// the weekly loop. Told to a nearby phone only, never answered, and kept out of <see cref="DashPaths"/>.
    /// </summary>
    public const string DashLogPath = "/dash/log";

    /// <summary>Every Dash path, in the plan's order, then the ones added after it.</summary>
    public static readonly IReadOnlyList<string> DashPaths =
    [
        DashPeoplePath, DashThreadPath, DashSendPath, DashFilePath, DashDeletePath, DashUndoPath, DashReadPath, DashCallNotePath, DashMailPath, DashPhotoPath,
        DashRolodexPath, DashArrivedPath, DashDialPath,
    ];

    // ---- the handed-over Google token (plan §2.4, §2.5, P14 W-4.1.2) ----

    /// <summary>
    /// A phone app ↔ its watch app (the Data Layer joins only one package to itself), over <c>MessageClient</c>: the watch
    /// app asks when it needs a token and the phone answers on the same path. Only a read-only Drive token crosses
    /// (<c>KeyCodec</c>), for Wave's streaming; Dash needs none, since Post relays the mail lines.
    /// </summary>
    public const string GoogleKeysPath = "/keys/google";

    // ---- Wave's contracts (plan §2.5, P14 E6; release C): Score on the phone, Wave on the watch ----

    /// <summary>
    /// Score → Wave: the whole library a page at a time, its tracks, its playlists and its podcast episodes (A17, A19), each
    /// by an opaque id and never by where it lives. Wave asks for each page on the same path.
    /// </summary>
    public const string WaveLibraryPath = "/wave/library";

    /// <summary>Score ↔ Wave: the one queue both devices hold, with each item's resume point (A18). Either side sends its edit; both merge.</summary>
    public const string WaveQueuePath = "/wave/queue";

    /// <summary>Score ↔ Wave: what is playing, on which device, where and how loud (A18, A20). The device playing says it; the other asks.</summary>
    public const string WavePositionPath = "/wave/position";

    /// <summary>Wave ↔ Score: play, pause, skip, seek, volume and move here (A19, A20, A62). Answered on the same path.</summary>
    public const string WaveRemotePath = "/wave/remote";

    /// <summary>Wave → Score: what the wrist heard, for the taste profile (A18). Score answers how many it kept.</summary>
    public const string WaveSignalsPath = "/wave/signals";

    /// <summary>Score → Wave: the phone's speed and skip-silence, per show, and its equalizer (A18). Wave asks on the same path.</summary>
    public const string WaveSettingsPath = "/wave/settings";

    /// <summary>Score → Wave: the small square of a track's or an episode's art (A55), asked by its id, shrunk on the phone.</summary>
    public const string WaveArtPath = "/wave/art";

    /// <summary>Every Wave path, in the plan's order, then the ones added after it.</summary>
    public static readonly IReadOnlyList<string> WavePaths =
        [WaveQueuePath, WavePositionPath, WaveRemotePath, WaveSignalsPath, WaveSettingsPath, WaveLibraryPath, WaveArtPath];

    /// <summary>
    /// Wave → Score, answered on the same path (P14 C2, W-6.1.2): where one owned track or one episode is to be fetched
    /// from, asked one at a time, so the watch can stream it with the phone off (A83). Kept apart from
    /// <see cref="WavePaths"/>, which drive the screens and name nothing of where a track lives (A73): this is the one path
    /// a track's whereabouts cross on, and never a streamed track's, which plays through the phone (A62).
    /// </summary>
    public const string WaveSourcePath = "/wave/source";

    /// <summary>
    /// Wave → Score, told and not answered (P14 C4, the owner's request): Wave's own log lines, batched, so the weekly log loop
    /// sees what happens on the watch (<c>WristLogCodec</c>). Kept apart from <see cref="WavePaths"/>: it carries diagnostics,
    /// not the library, and Score writes each line into its own log only after checking it again for anything payload-shaped.
    /// </summary>
    public const string WaveLogPath = "/wave/log";

    // ---- Score's half of Wave (P14 C1): the phone end of the same contracts, and of the handed-over token ----

    /// <summary>What Score advertises (its <c>android_wear_capabilities</c>), so Wave can find the phone that holds the library.</summary>
    public const string ScoreCapability = "score-player";

    /// <summary>What Wave advertises, so Score can find the wrist to tell it what is playing.</summary>
    public const string WaveCapability = "wave-wrist";

    /// <summary>
    /// Score's listener on the phone, registered by this name in Score's manifest: the handed-over token's ask
    /// (<see cref="GoogleKeysPath"/>, P14 C1), every Wave path and the sources path (C2).
    /// </summary>
    public const string WaveListenerName = "com.storyworthtelling.focusphone.audio.WaveListener";

    // ---- Wave's registered names (P14 C1) ----

    /// <summary>
    /// The sign-in check (A83): whether this watch's own Google account issues Wave a read-only Drive token, and whether a
    /// consent screen appeared, said on the screen and in logcat with no token. Started by adb only: it has no launcher entry.
    /// </summary>
    public const string WaveSignInCheckName = "com.storyworthtelling.focusphone.audio.wave.SignInCheckActivity";

    /// <summary>Now playing, Wave's home screen and its launcher entry (A19, P14 C3).</summary>
    public const string WaveNowPlayingName = "com.storyworthtelling.focusphone.audio.wave.NowPlayingActivity";

    /// <summary>
    /// Wave's player (P14 C3): a media session over the watch's own player, so headphones and the system's own controls reach
    /// it, registered by this name and found by the system as a media session service.
    /// </summary>
    public const string WavePlayerName = "com.storyworthtelling.focusphone.audio.wave.WavePlayerService";


    /// <summary>Browse (P14 C4, W-6.1.6): the library's lists, search by voice, and a song's or an episode's choices.</summary>
    public const string WaveBrowseName = "com.storyworthtelling.focusphone.audio.wave.BrowseActivity";

    /// <summary>Up next (P14 C4; mock: Podcasts): the queue after what plays, each item played or removed undo-first.</summary>
    public const string WaveUpNextName = "com.storyworthtelling.focusphone.audio.wave.UpNextActivity";

    /// <summary>The Now playing tile (P14 C5, W-6.1.7): the system binds it by this name.</summary>
    public const string WaveTileName = "com.storyworthtelling.focusphone.audio.wave.NowPlayingTileService";

    /// <summary>Match your steps, cadence tempo's screen (P14 C5, W-6.1.9).</summary>
    public const string WaveTempoName = "com.storyworthtelling.focusphone.audio.wave.TempoActivity";

    // ---- Beat's contracts (plan §2.5, P14 E7 and E8; release D): Constitution on the phone, Beat on the watch ----

    /// <summary>
    /// Constitution → Beat: today's session, its exercises, sets, reps, rests, tempo bands, length and zone, the zone limits as
    /// heart rates only (A26, A24), and what the morning changed (A25). Beat asks on the same path.
    /// </summary>
    public const string BeatTodayPath = "/beat/today";

    /// <summary>
    /// Beat → Constitution: the finished session, with its heart-rate and cadence series, distance and sets (A29), answered on
    /// the same path once Constitution has kept it; the watch lets a session go on that answer and no other. A Body path.
    /// </summary>
    public const string BeatSessionPath = "/beat/session";

    /// <summary>
    /// Beat asks, Constitution answers (release E fix round, W-9.1.3, A28): tonight's dinner hour, its length and whether the person
    /// is away for it, home, or the phone couldn't tell. Its own path so <see cref="BeatTodayPath"/> keeps release D's shape: a
    /// release-D watch refuses a today with a field it doesn't know, and would lose the workout with it. A phone on release D has no
    /// filter for this path, so the ask goes unanswered and the wrist's bounded wait ends with no card. Not a Body path.
    /// </summary>
    public const string BeatDinnerPath = "/beat/dinner";

    /// <summary>Every Beat path, in the plan's order (<c>beat/day</c> was dropped in chunk E1: the watch's day reaches Body through Health Connect).</summary>
    public static readonly IReadOnlyList<string> BeatPaths = [BeatTodayPath, BeatSessionPath, BeatDinnerPath];

    /// <summary>
    /// Beat → Constitution, told and not answered (release D fix round, part 2, Wave's pattern): Beat's own log lines, batched, so
    /// the weekly log loop sees what happens on the watch (<c>BeatLogCodec</c>). Kept apart from <see cref="BeatPaths"/>, which
    /// carry the plan and the Body record: this carries diagnostics, never a reading, and Constitution checks every line again.
    /// </summary>
    public const string BeatLogPath = "/beat/log";

    // ---- beat/tempo (P14 D4, PC3): Beat tells Wave the beat on the one watch, by broadcast, not the Data Layer ----

    /// <summary>The contract's name in the log.</summary>
    public const string BeatTempoContract = "beat/tempo";

    /// <summary>The signature permission both Beat and Wave declare and request; Wave's receiver is guarded by it.</summary>
    public const string BeatTempoPermission = "com.storyworthtelling.focusphone.audio.RECEIVE_BEAT_TEMPO";

    public const string BeatTempoAction = "com.storyworthtelling.focusphone.audio.action.BEAT_TEMPO";

    /// <summary>Wave's receiver, registered by this name in Wave's manifest; Beat names it explicitly.</summary>
    public const string BeatTempoReceiverName = "com.storyworthtelling.focusphone.audio.wave.BeatTempoReceiver";

    /// <summary>The integer contract version, as every suite broadcast carries.</summary>
    public const string BeatTempoVersionExtra = "v";

    /// <summary>The beat a minute, an integer.</summary>
    public const string BeatTempoBeatExtra = "beat";

    // ---- Constitution's half of Beat (P14 D2): the phone end of the same contracts ----

    /// <summary>What Constitution advertises (its <c>android_wear_capabilities</c>), so Beat can find the phone that holds the plan.</summary>
    public const string ConstitutionCapability = "constitution-beat";

    /// <summary>
    /// Constitution's listener on the phone, registered by this name in Constitution's manifest: today's ask
    /// (<see cref="BeatTodayPath"/>) and the finished session (<see cref="BeatSessionPath"/>).
    /// </summary>
    public const string BeatListenerName = "com.storyworthtelling.constitution.BeatListener";

    // ---- Beat's registered names on the watch (P14 D3): its screens, its ear and what it keeps ----

    /// <summary>Today's workout, Beat's first screen and its launcher entry (W-7.1.2, A25).</summary>
    public const string BeatTodayActivityName = "com.storyworthtelling.constitution.beat.TodayActivity";

    /// <summary>The session: a set, a rest and Done (W-7.1.3).</summary>
    public const string BeatSessionActivityName = "com.storyworthtelling.constitution.beat.SessionActivity";

    public static readonly IReadOnlyList<string> BeatComponents = [BeatTodayActivityName, BeatSessionActivityName];

    /// <summary>
    /// The session's foreground service of type health (release D fix round, part 2): it holds the live session's tick, its
    /// readings and its checkpoints while the screen comes and goes. Not a screen, so not among <see cref="BeatComponents"/>.
    /// </summary>
    public const string BeatSessionServiceName = "com.storyworthtelling.constitution.beat.SessionService";

    /// <summary>The notification channel of the session's ongoing notification.</summary>
    public const string BeatSessionChannel = "beat-session";

    /// <summary>The ongoing notification's own number, so each session's notification replaces the last.</summary>
    public const int BeatSessionNotificationId = 7401;

    /// <summary>
    /// The ending of a live session's checkpoint file, beside the finished sessions in <see cref="BeatPendingFolder"/>: sealed
    /// the same way, under the session's own id, and handed back as a stopped session when no live session is behind it.
    /// </summary>
    public const string BeatCheckpointSuffix = ".live";

    /// <summary>
    /// Beat's ear for Constitution's phone coming within reach (<see cref="ConstitutionCapability"/> changing), so a session
    /// still held is tried again (A29). Not a screen, so not among <see cref="BeatComponents"/>.
    /// </summary>
    public const string BeatPhoneNearListenerName = "com.storyworthtelling.constitution.beat.PhoneNearListener";

    /// <summary>The keystore alias of the key that seals a finished session while it waits for Constitution (A29).</summary>
    public const string BeatPendingSealAlias = "beat-pending-seal";

    /// <summary>The folder under the app's own files where those sealed sessions wait.</summary>
    public const string BeatPendingFolder = "beat-pending";

    /// <summary>Beat's preferences file: only whether Beat itself turned on Do Not Disturb for a set.</summary>
    public const string BeatQuietPreferences = "beatQuiet";

    public const string BeatQuietHeldKey = "held";

    // ---- the eating-out card (P14 E2, W-9.1.3, A28): one silent card at the dinner hour when away ----

    /// <summary>The receiver the dinner hour's alarm and the card's tap reach. Not a screen, so not among <see cref="BeatComponents"/>.</summary>
    public const string BeatDinnerReceiverName = "com.storyworthtelling.constitution.beat.DinnerCheckReceiver";

    /// <summary>
    /// The receiver that runs the dinner check again after a restart or an update (release E fix round): an alarm outlives
    /// neither. Exported only for the two protected broadcasts, which only the system sends.
    /// </summary>
    public const string BeatDinnerRearmReceiverName = "com.storyworthtelling.constitution.beat.DinnerRearmReceiver";

    /// <summary>The alarm at the dinner hour: ask the phone, then decide the card.</summary>
    public const string BeatDinnerCheckAction = "com.storyworthtelling.constitution.beat.action.DINNER_CHECK";

    /// <summary>The card tapped: it goes, and nothing opens (no route from the watch to the phone's screen without a new package).</summary>
    public const string BeatDinnerTapAction = "com.storyworthtelling.constitution.beat.action.DINNER_TAP";

    /// <summary>The card's channel: no sound, no buzz.</summary>
    public const string BeatDinnerChannel = "beat-dinner";

    public const int BeatDinnerNotificationId = 7402;

    /// <summary>Beat's second preferences file: only the day the card was last shown, so it comes once a day at most.</summary>
    public const string BeatDinnerPreferences = "beatDinner";

    public const string BeatDinnerShownKey = "shown";

    /// <summary>The alarm's extras: the last known dinner hour's start and length, in minutes, so a check with no answer can be retried.</summary>
    public const string BeatDinnerAtExtra = "at";

    public const string BeatDinnerLengthExtra = "length";

    // ---- Post's half of Dash (P14 B2): the phone end of the same contracts ----

    /// <summary>What Post advertises (its <c>android_wear_capabilities</c>), so Dash can find the phone that carries the texts.</summary>
    public const string PostCapability = "post-relay";

    /// <summary>What Dash advertises (its <c>android_wear_capabilities</c>), so Post can find the wrist to tell it a text arrived (P14 B8).</summary>
    public const string DashCapability = "dash-wrist";

    /// <summary>Post's listener for every Dash path, registered by this name in Post's manifest.</summary>
    public const string DashListenerName = "com.storyworthtelling.focusphone.communication.DashListener";

    /// <summary>Post's preferences file for the relay.</summary>
    public const string DashPreferences = "dashRelay";

    /// <summary>The book of the wrist's acts, so a duplicated act stays done once across a restart.</summary>
    public const string DashActsKey = "acts";

    // ---- Dash's registered names (P14 B4): the watch app's screens, opened by these names ----

    /// <summary>People waiting, Dash's first screen and its launcher entry (A14); the People waiting tile opens it too.</summary>
    public const string DashPeopleActivityName = "com.storyworthtelling.focusphone.communication.dash.PeopleActivity";

    /// <summary>One conversation.</summary>
    public const string DashConversationActivityName = "com.storyworthtelling.focusphone.communication.dash.ConversationActivity";

    /// <summary>A reply read back before it is sent.</summary>
    public const string DashReplyActivityName = "com.storyworthtelling.focusphone.communication.dash.ReplyActivity";

    /// <summary>Filing or deleting a correspondence, then its Undo ring (P14 B5, W-5.1.4).</summary>
    public const string DashActActivityName = "com.storyworthtelling.focusphone.communication.dash.ActActivity";

    /// <summary>A new text: the phone's Rolodex, searched by a name typed or said (P14 B6, W-5.1.2).</summary>
    public const string DashRolodexActivityName = "com.storyworthtelling.focusphone.communication.dash.RolodexActivity";

    /// <summary>After the call: the note offered once a call has ended, dictated on the wrist (P14 B7, W-5.1.5).</summary>
    public const string DashAfterCallActivityName = "com.storyworthtelling.focusphone.communication.dash.AfterCallActivity";

    /// <summary>The mail lines: subject and sender, people only, never a buzz (P14 B7, W-5.1.6).</summary>
    public const string DashMailActivityName = "com.storyworthtelling.focusphone.communication.dash.MailActivity";

    /// <summary>A photo seen whole, the crown zooming it (Release 2).</summary>
    public const string DashPhotoActivityName = "com.storyworthtelling.focusphone.communication.dash.PhotoActivity";

    /// <summary>A call back: the number asked of Post, then the call placed by the watch (Release 2).</summary>
    public const string DashDialActivityName = "com.storyworthtelling.focusphone.communication.dash.DialActivity";

    public static readonly IReadOnlyList<string> DashComponents =
    [
        DashPeopleActivityName, DashConversationActivityName, DashReplyActivityName, DashActActivityName, DashRolodexActivityName,
        DashAfterCallActivityName, DashMailActivityName, DashPhotoActivityName, DashDialActivityName,
    ];

    /// <summary>
    /// Dash's ear for the watch's own call state (P14 B7): the receiver the platform wakes with the phone-state broadcast,
    /// registered by this name. Not a screen, so not among <see cref="DashComponents"/>.
    /// </summary>
    public const string DashCallReceiverName = "com.storyworthtelling.focusphone.communication.dash.CallEndReceiver";

    /// <summary>Dash's ear for a text arriving (P14 B8): Play services wakes it for <see cref="DashArrivedPath"/> alone.</summary>
    public const string DashArrivalListenerName = "com.storyworthtelling.focusphone.communication.dash.ArrivalListener";

    /// <summary>Dash's own notices for a text (Phase 2, release 1): no sound, no buzz, since the wrist buzzes by the plan.</summary>
    public const string DashTextsChannel = "dash-texts";

    /// <summary>One id for every text notice, tagged by its correspondence, so the next text replaces the last.</summary>
    public const int DashTextNotificationId = 7501;

    /// <summary>The People waiting tile (P14 B8, W-5.1.7; mock: Tile: People waiting), bound by the system by this name.</summary>
    public const string DashTileName = "com.storyworthtelling.focusphone.communication.dash.PeopleTileService";

    /// <summary>
    /// Dash's call screening (P14 B8, W-5.1.9; A12): the platform binds it, by this name, for a call from a number not in
    /// the watch's contacts, and it lets the call ring only when the same caller rang within minutes.
    /// </summary>
    public const string DashCallScreenName = "com.storyworthtelling.focusphone.communication.dash.CallScreen";

    /// <summary>
    /// What the call screening keeps across a restart (P14 B8): the last few unknown callers, each a keyed digest and a
    /// moment, for the repeat-caller window and no longer. Never a number.
    /// </summary>
    public const string DashCallersPreferences = "dash-callers";

    public const string DashCallersKey = "heard";

    /// <summary>The platform keystore's name for the key that seals a caller; it never leaves the keystore.</summary>
    public const string DashCallerSealAlias = "dash-caller-seal";

    /// <summary>
    /// What Dash keeps of a call's end across a restart (the fix round): the last call state and moments, for the note's
    /// half hour. Never who: Post's answer, which names the caller, is held in memory only.
    /// </summary>
    public const string DashAfterCallPreferences = "dash-after-call";

    public const string DashAfterCallKey = "call";

    // ---- the installer's registered names ----

    public const string UpdateListenerName = "com.storyworthtelling.focusphone.launcher.point.UpdateListenerService";

    public const string InstallStatusReceiverName = "com.storyworthtelling.focusphone.launcher.point.InstallStatusReceiver";

    public const string ReplacedReceiverName = "com.storyworthtelling.focusphone.launcher.point.ReplacedReceiver";

    public static readonly IReadOnlyList<string> InstallerComponents = [UpdateListenerName, InstallStatusReceiverName, ReplacedReceiverName];

    // ---- what the installer keeps on the watch ----

    /// <summary>The installer's preferences file.</summary>
    public const string InstallerPreferences = "point-installer";

    /// <summary>The last outcome of each app's install, reported to the phone on <see cref="UpdateInstalledPath"/>.</summary>
    public const string ResultsKey = "results";

    /// <summary>The silent notification channel the wrist is asked through. Android keeps a channel by its id.</summary>
    public const string InstallChannel = "point-install";

    /// <summary>Each app's current install session and the sessions the installer abandoned itself (release A fix
    /// round, finding 5), so a status is judged by the session it is for.</summary>
    public const string SessionsKey = "sessions";

    // ---- the installer's status intent: its extras outlive the process that made it, and the installer's own update ----

    public const string StatusPackageExtra = "package";

    public const string StatusVersionCodeExtra = "versionCode";

    public const string StatusActionExtra = "action";

    public const string StatusSilenceExtra = "silence";

    /// <summary>The session the status is for.</summary>
    public const string StatusSessionExtra = "session";

    // ---- Flyleaf's half (W-3.1.3): the phone end of the same contract ----

    /// <summary>Flyleaf's listener for the watch's reports, registered by this name in Flyleaf's manifest.</summary>
    public const string PhoneReportListenerName = "com.storyworthtelling.focusphone.launcher.WatchReportListener";

    /// <summary>Flyleaf's preferences file for the watch half: what it sent, and the last run.</summary>
    public const string PhonePreferences = "watchUpdates";

    /// <summary>What the phone last sent the watch, one entry per app.</summary>
    public const string SentKey = "sent";

    /// <summary>The watch's last run, for Settings' quiet line.</summary>
    public const string LastRunKey = "lastRun";
}
