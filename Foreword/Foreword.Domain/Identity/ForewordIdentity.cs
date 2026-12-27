namespace Foreword.Domain.Identity;

/// <summary>
/// The identifiers that survive the rename, in one place.
///
/// <para>P9 renames DailyLoader to Foreword — folders, namespaces, projects, the on-device
/// label. None of that may move the identity of the <i>installed</i> app, because a phone
/// recognises an update only when the package name is unchanged, and the device-owner update
/// channel installs by package id. So these strings still say <c>dailyloader</c>, and always
/// will. They are the app's address, not a description of what it does.</para>
///
/// <para>They live in Domain because Domain has no dependencies and every layer can see it —
/// including the desktop test build, which is what lets the guards run without an Android
/// workload.</para>
/// </summary>
public static class ForewordIdentity
{
    /// <summary>
    /// Frozen forever. Renaming it would present the app to the update channel as something
    /// new, so the phone would keep the old one installed and never see another update.
    /// </summary>
    public const string ApplicationId = "com.storyworthtelling.dailyloader";

    /// <summary>Post's list of what it added: Post sends, <c>PostAddedReceiver</c> receives. Pinned equal to Post's own constants by RepoGuards.</summary>
    public const string PostAddedPermission = ApplicationId + ".RECEIVE_POST_ADDED";

    public const string PostAddedAction = ApplicationId + ".action.POST_ADDED";

    public const string PostAddedReceiver = ApplicationId + ".PostAddedReceiver";

    /// <summary>What Post found asked for in school mail and flyers: Post sends its whole list, <c>PostAsksReceiver</c> keeps it. Pinned equal to Post's own constants by RepoGuards.</summary>
    public const string PostAsksPermission = ApplicationId + ".RECEIVE_POST_ASKS";

    public const string PostAsksAction = ApplicationId + ".action.POST_ASKS";

    public const string PostAsksReceiver = ApplicationId + ".PostAsksReceiver";

    // not copy: the wire name of the one extra, a JSON list
    public const string PostAsksExtra = "asks";

    /// <summary>Post's newsletters for the morning brief: Post sends, <c>NewsletterReceiver</c> keeps and answers. Pinned equal to Post's own constants by RepoGuards.</summary>
    public const string NewsletterPermission = ApplicationId + ".RECEIVE_NEWSLETTERS";

    public const string NewsletterAction = ApplicationId + ".action.NEWSLETTER";

    public const string NewsletterReceiver = ApplicationId + ".NewsletterReceiver";

    /// <summary>A message Post turned into a task or a chore: Post sends, <c>PostWorkReceiver</c> keeps it and answers. Pinned equal to Post's own constants by RepoGuards.</summary>
    public const string PostWorkPermission = ApplicationId + ".RECEIVE_POST_WORK";

    public const string PostWorkAction = ApplicationId + ".action.POST_WORK";

    public const string PostWorkReceiver = ApplicationId + ".PostWorkReceiver";

    /// <summary>The name the owner sees on the phone.</summary>
    public const string DisplayName = "Foreword";
}

/// <summary>
/// Post's receiver for taking back what it added, which Foreword asks when a box on the morning page is marked. Post's own
/// frozen names, copied here; RepoGuards reads both files to prove they agree.
/// </summary>
public static class PostUndoContract
{
    public const string Package = "com.storyworthtelling.focusphone.communication";
    public const string Receiver = Package + ".PostUndoReceiver";
    public const string Action = Package + ".action.UNDO_CHANGES";
    public const string Permission = Package + ".RECEIVE_POST_UNDO";

    // not copy: the wire name of the string-array extra
    public const string IdsExtra = "ids";
}

/// <summary>
/// The nine SharedPreferences keys, as literals.
///
/// <para>They were <c>nameof(TheProperty)</c>, which looks tidy and is a trap: renaming a
/// property renames its key, and nothing reports the loss — the old value is simply not found,
/// and the app comes up as though it had never been configured. The vault passphrase is the
/// worst case, because it is the one secret the vault itself cannot restore.</para>
///
/// <para>The values are exactly the old property names, so every phone already storing them
/// keeps reading the same keys. That is the whole point: this change is invisible on device.</para>
/// </summary>
public static class PreferenceKeys
{
    public const string NytSessionCookie = "NytSessionCookie";
    public const string NytApiKey = "NytApiKey";
    public const string RemarkableDeviceToken = "RemarkableDeviceToken";
    public const string GoogleAccountEmail = "GoogleAccountEmail";
    public const string AnthropicApiKey = "AnthropicApiKey";
    public const string CalendarMappingJson = "CalendarMappingJson";
    public const string VaultPassphrase = "VaultPassphrase";
    public const string LastDeliveryOutcome = "LastDeliveryOutcome";
    public const string LastDeliveryAtUtc = "LastDeliveryAtUtc";

    // Added in P9. New keys are allowed; the nine above are what may never move, because a phone is
    // already storing values under them. A new key has nothing to lose — nobody has written to it.
    public const string WorkScheduleJson = "WorkScheduleJson";
    public const string SeenCalendarIds = "SeenCalendarIds";

    /// <summary>
    /// The time the periodic delivery work was actually scheduled for, so moving the delivery time
    /// in code can replace a schedule the phone is already holding. See
    /// <see cref="Foreword.Domain.Delivery.DeliverySchedule"/>.
    /// </summary>
    public const string ScheduledDeliveryTime = "ScheduledDeliveryTime";

    // Google Maps Platform: one key for routes, weather, pollen and air quality, and the house
    // every drive is measured from and every forecast is about.
    public const string MapsApiKey = "MapsApiKey";
    public const string HomeAddress = "HomeAddress";
    public const string HomeLatitude = "HomeLatitude";
    public const string HomeLongitude = "HomeLongitude";

    // Foreword's own tasks — the rules Google Tasks cannot express — and the away pause.
    public const string TasksJson = "TasksJson";
    public const string AwayJson = "AwayJson";

    // Whether Google Tasks has been read and brought across. It happens once, and then Foreword owns every task.
    public const string GoogleAbsorbed = "GoogleAbsorbed";

    // Where the brief comes from: the feed list, and how much of the paper it carries.
    public const string FeedsJson = "FeedsJson";
    public const string NewsCount = "NewsCount";
    public const string OpinionCount = "OpinionCount";

    // The highest xkcd number already printed. "Whatever you have not seen" needs a mark.
    public const string SeenComic = "SeenComic";

    // The reading taste profile's local copy. The canonical one is Drive JSON (D29).
    public const string TasteJson = "TasteJson";

    // The account that owns the household's shared vault, cached from the last vault read. Whose
    // phone this is is inferred from it rather than asked.
    public const string HouseholdAccount = "HouseholdAccount";

    // The calendars the last morning could not read, one name per line. Shown as a dog-ear until a morning
    // reads them all; cleared by a morning that reads everything.
    public const string UnreadableCalendars = "UnreadableCalendars";

    // What happened to the prayer document. Kept apart from LastDeliveryOutcome because prayer can
    // fail on its own — it reads a file the rest of the morning does not, behind a passphrase the
    // rest of the morning does not need — and folding it in would make one sentence say two things.
    public const string LastPrayerOutcome = "LastPrayerOutcome";

    // Which of the morning's documents reached the tablet today (MorningLedger), so a retry never sends one twice.
    public const string DeliveredToday = "DeliveredToday";

    // Which days of this month have something on the calendar, kept so Today's wall calendar draws its dots at once.
    public const string WallCalendarBusy = "WallCalendarBusy";

    // This month's picture: the month last painted, when it was last tried, and why a try did not paint.
    public const string MonthPicturePainted = "MonthPicturePainted";
    public const string MonthPictureTried = "MonthPictureTried";
    public const string MonthPictureProblem = "MonthPictureProblem";

    // The Bible reading plan: the API.Bible key for its words, and which sheet it is (or that it is off).
    public const string ApiBibleKey = "ApiBibleKey";
    public const string ReadingPlanJson = "ReadingPlanJson";

    /// <summary>Where the owner is in their own reading of the Bible, and which commentary is read on which day.</summary>
    public const string OwnReadingJson = "OwnReadingJson";

    /// <summary>
    /// The nine keys a phone was <b>already storing</b> before the rename. These are what may never
    /// move: the guard freezes this list exactly, in order.
    ///
    /// <para>Keys added afterwards are not here and do not need to be. A key nobody has ever
    /// written to has nothing to lose by changing — the freeze is about not orphaning a value that
    /// already exists on a device, not about never adding a setting.</para>
    /// </summary>
    public static IReadOnlyList<string> Frozen { get; } =
    [
        NytSessionCookie,
        NytApiKey,
        RemarkableDeviceToken,
        GoogleAccountEmail,
        AnthropicApiKey,
        CalendarMappingJson,
        VaultPassphrase,
        LastDeliveryOutcome,
        LastDeliveryAtUtc,
    ];

    /// <summary>Every key this app stores, frozen or not.</summary>
    public static IReadOnlyList<string> All { get; } =
        [
            .. Frozen, WorkScheduleJson, SeenCalendarIds, ScheduledDeliveryTime,
            MapsApiKey, HomeAddress, HomeLatitude, HomeLongitude, TasksJson, AwayJson,
            FeedsJson, NewsCount, OpinionCount, SeenComic, TasteJson, LastPrayerOutcome,
            HouseholdAccount, UnreadableCalendars, DeliveredToday, GoogleAbsorbed, WallCalendarBusy,
            MonthPicturePainted, MonthPictureTried, MonthPictureProblem,
            ApiBibleKey, ReadingPlanJson, OwnReadingJson,
        ];
}
