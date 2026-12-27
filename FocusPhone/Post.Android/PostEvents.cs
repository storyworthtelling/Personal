using Android.Content;
using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Codex.Infrastructure.Calendar;
using Codex.Ui.Voice;
using Storyworthtelling.Household;
using Storyworthtelling.People;
using Storyworthtelling.Voice;

namespace Post;

/// <summary>
/// The events a message proposes, put on the household's calendars during the sync. The household
/// (who the girls are, their calendars and keywords, the family calendar and zone) is Foreword's and is only read
/// here. <see cref="OpenAsync"/> answers null when there is nothing to write to: no sign-in, no household,
/// no calendar. The caller then falls back to offering the date on the correspondence, as before.
///
/// Nothing here throws. The change book is saved after every message, so a crash between two never
/// loses the record of what was written.
/// </summary>
internal enum EventsPlaced
{
    No,
    Asked,
    Settled,

    /// <summary>The calendar didn’t take one of them; what did land is not written twice when the message is read again.</summary>
    Failed,
}

internal sealed class PostEvents
{
    public const string CalendarScope = "https://www.googleapis.com/auth/calendar";

    private const string BookFileName = "post-change-book.json"; // not copy: a file on the phone

    internal static string BookPath(Context context) => Path.Combine(context.FilesDir!.AbsolutePath, BookFileName);
    private const string PeopleFolder = "household-people"; // not copy: a folder on the phone

    private readonly MailEventService service;
    private readonly PostChangeBookFile file;
    private readonly EventHousehold household;
    private PostChangeBook book;

    private PostEvents(MailEventService service, PostChangeBookFile file, PostChangeBook book, EventHousehold household)
    {
        this.service = service;
        this.file = file;
        this.book = book;
        this.household = household;
    }

    /// <summary>The zone events are read in, said to the model so a bare time means the household's.</summary>
    public string ZoneName => household.Zone.Id;

    public static async Task<PostEvents?> OpenAsync(Context context)
    {
        try
        {
            if (!VoiceGoogleAccount.IsSignedIn)
            {
                return null;
            }

            var household = await ReadHouseholdAsync(context);
            if (household is null)
            {
                return null;
            }

            var file = new PostChangeBookFile(BookPath(context));
            var book = file.Load(out var readable);
            if (!readable)
            {
                PostDiagnostics.LogWarning("Events", "The change book won’t read, so events are not written until it does");
                return null;
            }

            var account = new VoiceGoogleAccount(CalendarScope);
            var calendar = new GoogleEventCalendar(
                GoogleEventCalendar.ServiceFrom(() => VoiceGoogleAccount.IsSignedIn, _ => account.GetAccessToken(), "Post"));
            var mapsKey = await ReadMapsKeyAsync();
            var routes = new RoutesDriveTimes(Codex.Ui.Http.HeadHttp.Shared, () => mapsKey, () => DateTimeOffset.UtcNow);
            var service = new MailEventService(
                calendar, () => DateTimeOffset.UtcNow,
                (problem, line) =>
                {
                    if (problem)
                    {
                        PostDiagnostics.LogWarning("Events", line);
                    }
                    else
                    {
                        PostDiagnostics.LogInfo("Events", line);
                    }
                },
                new HouseholdClashSources(calendar, household.ParentCalendarIds, routes.MinutesAsync));
            return new PostEvents(service, file, book, household);
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Events", "Could not open the household calendars", e);
            return null;
        }
    }

    /// <summary>
    /// Applies one message's events. True when they were handled (written, unchanged, or already seen); false when Post
    /// could not place them, so the caller may offer the date instead.
    /// </summary>
    public async Task<EventsPlaced> ApplyAsync(TimelineItem item, MailReading reading)
    {
        try
        {
            var message = new IncomingMessage(item.SourceId, item.FromAddress ?? item.ContactKey, item.Subject, item.Body);
            return await ApplyAsync(message, reading.Events);
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Events", $"Could not place the events of {item.SourceId}", e);
            return EventsPlaced.No;
        }
    }

    /// <summary>
    /// Applies the occasions read off a flyer photo, under the id <c>flyer:&lt;id&gt;</c>. The words the girl is matched on are the
    /// occasions' own titles, places and who, since a photo has no sender or subject.
    /// </summary>
    public async Task<EventsPlaced> ApplyFlyerAsync(string sourceId, IReadOnlyList<ExtractedEvent> events)
    {
        try
        {
            var words = string.Join(" ", events.Select(item => $"{item.Title} {item.Location} {item.Who}"));
            // A flyer that didn't land is asked about, as one with nowhere to go is; it has no next sync to be read again in.
            var placed = await ApplyAsync(new IncomingMessage(sourceId, "flyer", null, words), events);
            return placed == EventsPlaced.Failed ? EventsPlaced.No : placed;
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Events", "Could not place the events of a flyer", e);
            return EventsPlaced.No;
        }
    }

    private async Task<EventsPlaced> ApplyAsync(IncomingMessage message, IReadOnlyList<ExtractedEvent> events)
    {
        try
        {
            var run = await service.ApplyAsync(book, message, events, household);
            book = run.Book;
            file.Save(book);
            if (run.Outcomes.Any(outcome => outcome.Result == EventResult.Failed))
            {
                return EventsPlaced.Failed;
            }

            if (run.Outcomes.Count == 0 || run.Outcomes.Any(outcome => outcome.Result == EventResult.NoCalendar))
            {
                return EventsPlaced.No;
            }

            return run.Outcomes.Any(outcome => outcome.Result == EventResult.NeedsConfirmation) ? EventsPlaced.Asked : EventsPlaced.Settled;
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Events", "Could not place a message's events", e);
            return EventsPlaced.No;
        }
    }

    /// <summary>What Post is waiting to be told about, read from the phone with no network.</summary>
    public static IReadOnlyList<PendingEvent> Asks(Context context)
    {
        try
        {
            return new PostChangeBookFile(BookPath(context)).Load(out _).Pending;
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Events", "Could not read what is waiting to be confirmed", e);
            return [];
        }
    }

    /// <summary>The owner said the ask is right. False when the write did not land, so the ask stays.</summary>
    public async Task<bool> ConfirmAsync(string pendingId)
    {
        try
        {
            var run = await service.ConfirmAsync(book, pendingId, household);
            book = run.Book;
            file.Save(book);
            return run.Outcomes.Count == 1 && run.Outcomes[0].Result is EventResult.Created or EventResult.Updated or EventResult.Unchanged;
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Events", "Could not confirm an event", e);
            return false;
        }
    }

    /// <summary>
    /// Takes back changes the owner marked on the morning page: a created event is deleted, a changed one put back as it was. Each
    /// is its own try, so one the calendar refuses does not hold the rest. Returns how many were taken back.
    /// </summary>
    public async Task<int> UndoAsync(IReadOnlyList<string> changeIds)
    {
        var undone = 0;
        foreach (var id in changeIds)
        {
            try
            {
                var after = await service.UndoAsync(book, id, household);
                if (after.Entries.Count(entry => entry.Undone) > book.Entries.Count(entry => entry.Undone))
                {
                    undone++;
                }

                book = after;
                file.Save(book);
            }
            catch (Exception e)
            {
                PostDiagnostics.LogWarning("Events", "Could not take back a change", e);
            }
        }

        return undone;
    }

    // The household's Maps key, which the vault holds for Foreword. Nothing is asked of Routes without one, and a missing
    // or unreadable vault is not an error: drive times are then simply not checked.
    private static async Task<string?> ReadMapsKeyAsync()
    {
        try
        {
            var vault = new Codex.Ui.Voice.SecretsVaultAccess(new VoiceGoogleAccount().GetAccessToken, "Post");
            var loaded = await vault.Service.LoadAsync(CancellationToken.None);
            return loaded.Vault.Maps.ApiKey;
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Events", "Could not read the Maps key, so drive times are not checked", e);
            return null;
        }
    }

    private static async Task<EventHousehold?> ReadHouseholdAsync(Context context)
    {
        var folder = Path.Combine(context.FilesDir!.AbsolutePath, PeopleFolder);
        var account = new VoiceGoogleAccount();
        var role = HouseholdFileRole.Unknown;
        var people = new HouseholdPeopleFile(
            new LocalHouseholdStore(folder, "people.json"),
            new DriveHouseholdStore(
                new DriveTextFile(
                    async _ => Storyworthtelling.Google.Android.GoogleDrive.Service(await account.GetAccessToken(), "Post"),
                    PeopleFile.FileName, SharedDriveFileIds.Store, readCache: DriveReadCache.Shared),
                PeopleFile.FileName,
                () => VaultPassphraseStore.Passphrase,
                () => HouseholdSync.MayCreateFile(role)),
            new PeopleInstallStore(folder),
            new PeopleFileSeams(() => VaultPassphraseStore.IsSet, () => VoiceGoogleAccount.IsSignedIn, () => role, () => DateTimeOffset.UtcNow),
            PeopleFileAccess.Reader);

        await people.ReadAsync(CancellationToken.None);
        await people.SyncAsync(CancellationToken.None);
        var household = people.People;
        var children = household.Children;
        var family = household.Rhythm.NoFamilyCalendar ? null : household.Rhythm.FamilyCalendarId;
        if (children.Count == 0 || (family is null && household.ChildrenCalendarIds.Count == 0))
        {
            return null;
        }

        TimeZoneInfo zone;
        try
        {
            zone = string.IsNullOrWhiteSpace(household.Rhythm.ZoneId) ? TimeZoneInfo.Local : TimeZoneInfo.FindSystemTimeZoneById(household.Rhythm.ZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            zone = TimeZoneInfo.Local;
        }

        return new EventHousehold(
            children.Select(child => new ChildCalendar(new ChildProfile(child.Name, child.Keywords), child.CalendarId)).ToList(),
            family, zone)
        {
            ParentCalendarIds = household.Adults.Select(adult => adult.CalendarId).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
        };
    }
}
