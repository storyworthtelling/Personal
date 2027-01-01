using Storyworthtelling.Voice.Claude;
using Storyworthtelling.Diagnostics;
using Foreword.Domain.Diagnostics;
using Storyworthtelling.Maui.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Maui.Controls.Hosting;
using Microsoft.Maui.Hosting;
using Foreword.Domain.Health;
using Foreword.Domain.Interfaces;
using Foreword.Infrastructure.Brief;
using Foreword.Infrastructure.Calendar;
using Foreword.Infrastructure.Delivery;
using Foreword.Infrastructure.Google;
using Foreword.Infrastructure.Handwriting;
using Foreword.Infrastructure.Maps;
using Foreword.Infrastructure.Tasks;
using Foreword.Infrastructure.Nyt;
using Foreword.Infrastructure.Pdf;
using Foreword.Infrastructure.Install;
using Foreword.Infrastructure.Prayer;
using Foreword.Android.Google;
using Storyworthtelling.Handwriting;
using Storyworthtelling.Paper;
using Storyworthtelling.Remarkable;
using Storyworthtelling.Voice;
using Storyworthtelling.Voice.Health;
using Storyworthtelling.Voice.Secrets;
using VoiceGoogleCredential = global::Google.Apis.Auth.OAuth2.GoogleCredential;
using VoiceClientInitializer = global::Google.Apis.Services.BaseClientService.Initializer;
using VoiceDriveService = global::Google.Apis.Drive.v3.DriveService;

namespace Foreword.Android;

public static class MauiProgram
{

    public static MauiApp CreateMauiApp()
    {
        // The documents now render with SkiaSharp (embedded fonts via Storyworthtelling.Paper); PdfSharp is
        // only used to merge the external crossword PDF and draw image-only pages, so no font resolver is
        // registered anymore.
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>()
            // All eight faces, under the aliases the role table names. This head used to list six
            // of them itself; Serif Black and Italianno shipped inside the APK with no alias,
            // so Display could not draw in the face DESIGN.md §4 gives it and the owner's voice had
            // nowhere to live. An unregistered family is not an error in MAUI — the platform
            // substitutes the system face and says nothing.
            .ConfigureFonts(Storyworthtelling.Maui.PaperFonts.Register);

        builder.Services.AddSingleton<IOptions<NytOptions>>(
            _ => new LiveOptions<NytOptions>(() => new NytOptions { SessionCookie = CredentialStore.NytSessionCookie }));
        builder.Services.AddSingleton<IOptions<RemarkableOptions>>(
            _ => new LiveOptions<RemarkableOptions>(() => new RemarkableOptions { DeviceToken = CredentialStore.RemarkableDeviceToken }));

        // Credentials come from the device account via Play Services, so GoogleOptions only
        // carries the non-secret settings (time zone, target calendar, kid calendar names).
        builder.Services.AddSingleton<IOptions<GoogleOptions>>(
            _ => new LiveOptions<GoogleOptions>(() => new GoogleOptions()));
        builder.Services.AddSingleton<IOptions<MapsOptions>>(
            _ => new LiveOptions<MapsOptions>(() => new MapsOptions
            {
                ApiKey = CredentialStore.MapsApiKey,
                HomeAddress = CredentialStore.HomeAddress,
                HomeLatitude = CredentialStore.HomeLatitude,
                HomeLongitude = CredentialStore.HomeLongitude,
            }));
        // The shared vault's Claude key, read live (audit 01 §3): this was a separate Foreword-only key, so a key
        // rotated in Folio never reached the read-back. The old local key stands in only while the vault has none.
        builder.Services.AddSingleton<IOptions<AnthropicOptions>>(
            sp => new LiveOptions<AnthropicOptions>(() => new AnthropicOptions
            {
                ApiKey = ClaudeKeySource.Choose(sp.GetRequiredService<DriveVoiceOptions>().Value.ApiKey, CredentialStore.AnthropicApiKey),
            }));
        // The shared Storyworthtelling.Handwriting extractor owns its own options shape (it does
        // not know Foreword's AnthropicOptions, which is shared with the task reader and the two
        // Prayer composers) — same key, same source, just its own IOptions<T> registration.
        builder.Services.AddSingleton<IOptions<ClaudeVisionOptions>>(
            sp => new LiveOptions<ClaudeVisionOptions>(() => new ClaudeVisionOptions
            {
                ApiKey = ClaudeKeySource.Choose(sp.GetRequiredService<DriveVoiceOptions>().Value.ApiKey, CredentialStore.AnthropicApiKey),
            }));
        // Whose phone this is (Release I). Built fresh from this install's own settings and never
        // deserialised from a shared document. Inferred, never asked: the signed-in account against
        // the account that owns the shared vault (cached by VaultSync when it reads the vault).
        builder.Services.AddSingleton<IOptions<InstallOptions>>(
            _ => new LiveOptions<InstallOptions>(() => new InstallOptions
            {
                AccountEmail = CredentialStore.GoogleAccountEmail,
                HouseholdAccount = CredentialStore.HouseholdAccount,
            }));

        builder.Services.AddSingleton<IOptions<CalendarMappingOptions>>(
            _ => new LiveOptions<CalendarMappingOptions>(() =>
            {
                var settings = new CalendarSettings();
                settings.Reload();
                return settings.Mapping;
            }));
        // Read from the settings the calendar screen writes. It was `new WorkScheduleOptions()` —
        // hardcoded, with no screen at all, so changing a shift meant changing a default and
        // building the app.
        builder.Services.AddSingleton<IOptions<WorkScheduleOptions>>(
            _ => new LiveOptions<WorkScheduleOptions>(() =>
            {
                var settings = new CalendarSettings();
                settings.Reload();
                return settings.Work;
            }));

        // AndroidMessageHandler routes through Android's HttpsURLConnection (Java layer),
        // which is required for SELinux to permit network access. SocketsHttpHandler
        // (the .NET default) opens raw sockets that SELinux blocks in Android app processes.
        static Xamarin.Android.Net.AndroidMessageHandler AndroidHandler() => new();

        // Credential health: the NYT/reMarkable/Anthropic clients report Ok/Failing here (injected as
        // ICredentialHealthSink), and the Settings page reads it back to hide a working key's field.
        // Registered before the typed clients so ActivatorUtilities injects it into their optional parameter.
        builder.Services.AddSingleton(_ => Storyworthtelling.Maui.Health.MauiCredentialHealth.Store());
        builder.Services.AddSingleton<ICredentialHealthSink>(sp => sp.GetRequiredService<Storyworthtelling.Voice.Health.CredentialHealthStore>());

        builder.Services.AddHttpClient<INytCrosswordClient, NytCrosswordClient>()
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);
        // The day's story list: NYT's public feeds first, then the section front read through the same
        // logged-in page fetch the articles use. The Top Stories API is gone, so no key is involved.
        builder.Services.AddHttpClient<NytRssClient>()
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);
        builder.Services.AddSingleton<INytSessionReport, NytSessionNotifier>();
        builder.Services.AddSingleton<IArticlePageFetcher, WebViewPageFetcher>();
        builder.Services.AddTransient<NytFrontPageClient>();
        builder.Services.AddTransient<INytTopStoriesClient>(sp => new FallbackTopStoriesClient(
            sp.GetRequiredService<NytRssClient>(),
            sp.GetRequiredService<NytFrontPageClient>(),
            sp.GetRequiredService<ILogger<FallbackTopStoriesClient>>()));
        builder.Services.AddHttpClient<INytArticleClient, NytArticleClient>()
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);
        // The tablet: one client for the auth exchange and the storage calls, built by the shared factory with the
        // shared timeout, and every upload through the delivery seam (audit 01 §11).
        builder.Services.AddHttpClient(nameof(RemarkableConnection), client => client.Timeout = RemarkableLimits.Timeout)
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);
        builder.Services.AddSingleton<IRemarkableClient>(sp => RemarkableConnection.Create(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(RemarkableConnection)),
            sp.GetRequiredService<IOptions<RemarkableOptions>>(),
            sp.GetService<ICredentialHealthSink>(),
            MauiLog.Trail(LogSources.Remarkable)));
        builder.Services.AddSingleton<IPaperDelivery>(sp => new PaperDelivery(sp.GetRequiredService<IRemarkableClient>()));
        // The one-time device-code pairing, now via the shared library instead of an inline POST.
        builder.Services.AddHttpClient<IRemarkableRegistration, RemarkableRegistrationClient>()
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);

        builder.Services.AddTransient<IPdfComposer, PdfComposer>();

        // The brief's own sources. Both keyless (F14, F15) and both quiet on failure — a comic and
        // a factoid are the two most skippable things in the document.
        builder.Services.AddSingleton<IBriefPreferences, BriefSettings>();
        builder.Services.AddHttpClient<IComicClient, XkcdClient>()
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);
        builder.Services.AddHttpClient<IHistoryClient, WikipediaHistoryClient>()
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);

        builder.Services.AddTransient<CrosswordDeliveryService>();

        // Calendar + checklist feature. Tokens come from the device account via AccountManager;
        // Anthropic HTTP and the Google SDK transport go through AndroidMessageHandler for SELinux.
        builder.Services.AddSingleton<IGoogleAccessTokenProvider, DeviceAccountTokenProvider>();
        builder.Services.AddSingleton<IGoogleClientFactory>(sp =>
            new GoogleClientFactory(
                sp.GetRequiredService<IGoogleAccessTokenProvider>(),
                new Storyworthtelling.Google.Android.GoogleHttpClientFactory()));
        builder.Services.AddTransient<IGoogleCalendarClient, GoogleCalendarClient>();
        builder.Services.AddTransient<Foreword.Infrastructure.Chores.ITaskTimeCalendar, Foreword.Infrastructure.Google.GoogleTaskTimeCalendar>();
        builder.Services.AddSingleton<Foreword.Infrastructure.Chores.TaskTimeWriter>();
        builder.Services.AddSingleton<Foreword.Domain.Interfaces.ISharedChoreLines>(sp =>
            new Foreword.Infrastructure.Chores.ChoreLinesSource(
                sp.GetRequiredService<Foreword.Infrastructure.Chores.ChoreFile>(),
                () => ChoreMorning.MyPersonId(ForewordHousehold.FileFrom(sp).People)));
        builder.Services.AddSingleton<Foreword.Domain.Interfaces.IPostAddedLines>(_ =>
            new Foreword.Infrastructure.Post.PostAddedFile(
                Path.Combine(FileSystem.AppDataDirectory, Foreword.Android.Platforms.Android.PostAddedReceiver.FileName),
                () => DateTimeOffset.UtcNow));
        builder.Services.AddSingleton<Foreword.Domain.Interfaces.INewsletters>(_ =>
            new Foreword.Infrastructure.Post.NewsletterFile(
                Path.Combine(FileSystem.AppDataDirectory, Foreword.Android.Platforms.Android.NewsletterReceiver.FileName),
                () => DateTimeOffset.UtcNow));
        builder.Services.AddSingleton<Foreword.Domain.Interfaces.IPostUndoRequests, PostUndoSender>();
        builder.Services.AddHttpClient<Foreword.Domain.Interfaces.IUndoMarkReader, Foreword.Infrastructure.Post.ClaudeUndoMarkReader>()
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);
        // This month's picture for Today's wall calendar: Claude names the month's subjects, Gemini paints them.
        builder.Services.AddHttpClient<Foreword.Domain.Interfaces.IMonthSubjectReader, Foreword.Infrastructure.Calendar.ClaudeMonthSubjects>()
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);
        builder.Services.AddHttpClient(nameof(Foreword.Infrastructure.Calendar.GeminiMonthPainter), client => client.Timeout = TimeSpan.FromMinutes(3))
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);
        // The checklist's ticks: what the page printed, and the reader that says which boxes the pen marked.
        builder.Services.AddSingleton<Foreword.Domain.Interfaces.IChecklistShownBook>(_ =>
            new Foreword.Infrastructure.ReadBack.ChecklistShownFile(
                Path.Combine(FileSystem.AppDataDirectory, Foreword.Infrastructure.ReadBack.ChecklistShownFile.FileName)));
        builder.Services.AddHttpClient<Foreword.Domain.Interfaces.IChecklistTickReader, Foreword.Infrastructure.ReadBack.ClaudeChecklistTickReader>()
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);
        builder.Services.AddTransient<IGoogleTasksClient, GoogleTasksClient>();
        builder.Services.AddTransient<CalendarColumnMapper>();
        builder.Services.AddTransient<WorkScheduleAugmenter>();
        builder.Services.AddTransient<IOutlookSelector, OutlookSelector>();
        builder.Services.AddTransient<IDayPdfComposer, DayPdfComposer>();
        builder.Services.AddSingleton<ITaskStore, TaskStore>();
        builder.Services.AddTransient<TaskEditor>();
        builder.Services.AddTransient<GoogleTaskAbsorber>();
        builder.Services.AddHttpClient<ITaskReadingClient, ClaudeTaskReader>()
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);
        // Away days: the trips on the calendar, and which tasks need the owner at home.
        builder.Services.AddTransient<Foreword.Infrastructure.Calendar.TripLook>();
        builder.Services.AddHttpClient<IHomeNeedReader, ClaudeHomeNeedReader>()
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);
        builder.Services.AddTransient<HomeNeedGuesses>();
        // Coming up: birthdays, parties and school events, and the gifts to get.
        builder.Services.AddSingleton(_ => new Foreword.Infrastructure.ComingUp.ComingUpFile(
            Path.Combine(FileSystem.AppDataDirectory, Foreword.Infrastructure.ComingUp.ComingUpFile.FileName)));
        builder.Services.AddSingleton<IComingUpLines>(sp => sp.GetRequiredService<Foreword.Infrastructure.ComingUp.ComingUpFile>());
        builder.Services.AddHttpClient<ISchoolReader, Foreword.Infrastructure.ComingUp.ClaudeSchoolReader>()
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);
        builder.Services.AddTransient(sp => new Foreword.Infrastructure.ComingUp.ComingUpRun(
            sp.GetRequiredService<IGoogleCalendarClient>(),
            sp.GetRequiredService<CalendarColumnMapper>(),
            sp.GetRequiredService<ISchoolReader>(),
            sp.GetRequiredService<ITaskStore>(),
            sp.GetRequiredService<Foreword.Infrastructure.Chores.ChoreFile>(),
            sp.GetRequiredService<Foreword.Infrastructure.ComingUp.ComingUpFile>(),
            () => ForewordHousehold.FileFrom(sp).People,
            () => ChoreMorning.MyPersonId(ForewordHousehold.FileFrom(sp).People),
            ContactBirthdays.Read,
            new Foreword.Infrastructure.ComingUp.PostAsksFile(
                Path.Combine(FileSystem.AppDataDirectory, Foreword.Infrastructure.ComingUp.PostAsksFile.FileName)).Asks));
        // Storyworthtelling.Handwriting (Index-P11 Release F): Foreword supplies its own exact
        // instruction wording and the shared Claude
        // credential id as constructor arguments, which is why this is a factory registration
        // rather than the bare AddHttpClient<TClient, TImplementation>() every other typed client
        // here uses — ActivatorUtilities cannot resolve a plain string constructor parameter.
        builder.Services.AddHttpClient<IHandwritingExtractor, ClaudeVisionHandwritingExtractor>(
            (httpClient, sp) => new ClaudeVisionHandwritingExtractor(
                HandwritingInstruction.Text,
                CredentialIds.Claude,
                httpClient,
                sp.GetRequiredService<IOptions<ClaudeVisionOptions>>(),
                sp.GetRequiredService<ILogger<ClaudeVisionHandwritingExtractor>>(),
                sp.GetService<ICredentialHealthSink>(),
                // The account's own column names ride beside each page (read live, so a column
                // added on the Columns screen is on the next read), never in the cached instruction.
                () => HandwritingInstruction.Message(
                    sp.GetRequiredService<IOptions<CalendarMappingOptions>>().Value.Layout().Printed)))
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);
        // Maps Platform: the drives on the calendar page and everything on the weather page. Both
        // degrade to nothing without a key, so the morning still goes out before one is entered.
        builder.Services.AddHttpClient<IWeatherClient, GoogleWeatherClient>()
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);
        builder.Services.AddHttpClient<IRouteClient, GoogleRoutesClient>()
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);
        // Home, found rather than asked: the account's own home address (People API) and its point
        // (Geocoding, on the same Maps key). Settings shows the fields only when these come back empty.
        builder.Services.AddHttpClient<GooglePeopleClient>()
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);
        builder.Services.AddHttpClient<GoogleGeocodingClient>()
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);
        builder.Services.AddTransient<HomeLocator>();
        builder.Services.AddSingleton<IDayShapeSource>(sp => new OwnDayShape(sp));
        // A task put off three mornings gets a time on this phone's own adult's calendar (Release 2).
        builder.Services.AddTransient(sp => new Foreword.Infrastructure.Tasks.PutOffBlocks(
            sp.GetRequiredService<Foreword.Domain.Interfaces.ITaskStore>(),
            sp.GetRequiredService<Foreword.Infrastructure.Chores.ITaskTimeCalendar>(),
            () =>
            {
                var household = ForewordHousehold.FileFrom(sp).People;
                return ChoreMorning.MyPersonId(household) is { } me && household.Find(me) is { } person
                    ? person.CalendarId ?? person.GoogleAddress
                    : null;
            },
            async date =>
            {
                var calendar = sp.GetRequiredService<IGoogleCalendarClient>();
                var mapper = sp.GetRequiredService<Foreword.Infrastructure.Calendar.CalendarColumnMapper>();
                var work = sp.GetRequiredService<Foreword.Infrastructure.Calendar.WorkScheduleAugmenter>();
                var read = await calendar.GetEventsForDay(date);
                var day = work.Augment(mapper.Assign(read.Events.Where(e => !mapper.IsNotPrinted(e.SourceCalendarId))), date);
                return [.. day.Where(e => e.Columns.Contains(mapper.Owner))];
            },
            () => DateTime.Now,
            () => ForewordHousehold.FileFrom(sp).People.Rhythm.Bedtime));
        builder.Services.AddTransient<DailyDeliveryService>();

        // Prayer (P9 Release H): the third document. Its own composer and its own two Claude calls,
        // so the journal is structurally unable to reach the other three — see PrayerText and
        // PrayerIsolationTests. The archive is registered AFTER the Drive seam below, so it is
        // resolved there rather than here.
        builder.Services.AddTransient<IPrayerPdfComposer, PrayerPages>();
        builder.Services.AddHttpClient<IJournalTranscriber, ClaudeJournalTranscriber>()
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);
        builder.Services.AddHttpClient<IPastoralComposer, ClaudePastoralComposer>()
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);

        // Owner's voice: greet on the delivery screen, reading the shared profile + Claude key from Drive
        // via the existing device account (drive.readonly is now in the token scope). No local key — the key
        // is published once by Storyboarder and read from Drive here. Degrades to neutral when unavailable.
        static Func<CancellationToken, Task<VoiceDriveService>> VoiceDriveFactory(IServiceProvider sp)
        {
            var tokens = sp.GetRequiredService<IGoogleAccessTokenProvider>();
            return async _ =>
            {
                var token = await tokens.GetAccessToken();
                return Storyworthtelling.Google.Android.GoogleDrive.Service(token, "Foreword");
            };
        }
        // Drive-by-ID (#13): shared, vault-seeded cache of well-known-file-name -> stable Drive id so a
        // renamed/moved file is still found by id. VaultSync seeds it on restore, snapshots it on publish.
        // Persist captured Drive ids to local Preferences on change (not only on the next vault publish),
        // seeding from there at startup, so a renamed file survives a restart instead of duplicating.
        builder.Services.AddSingleton<InMemoryDriveFileIdStore>(_ =>
        {
            var seed = DriveFileIdMapCodec.Decode(
                Microsoft.Maui.Storage.Preferences.Default.Get("driveFileIds", string.Empty));
            return new InMemoryDriveFileIdStore(seed, map =>
                Microsoft.Maui.Storage.Preferences.Default.Set("driveFileIds", DriveFileIdMapCodec.Encode(map)));
        });
        builder.Services.AddSingleton<IVoiceProfileStore>(sp =>
            DriveVoiceProfileStore.Sealed(
                name => new DriveTextFile(VoiceDriveFactory(sp), name, sp.GetRequiredService<InMemoryDriveFileIdStore>(), readCache: DriveReadCache.Shared),
                () => CredentialStore.VaultPassphrase));
        // The prayer line reads the voice through the read half only (audit W10.2): nothing it is handed can write it.
        builder.Services.AddSingleton<IVoiceProfileSource>(sp => sp.GetRequiredService<IVoiceProfileStore>());

        // The cross-app encrypted secrets vault — ONE Drive file holding every app's keys, encrypted with
        // the owner's passphrase (CredentialStore.VaultPassphrase). Foreword publishes its own credentials
        // to it (VaultSync) and sources the shared Claude voice key from it, so secrets live in one place
        // (in place of the old plaintext voice config).
        builder.Services.AddSingleton<ISecretsVaultStore>(sp =>
            new DriveSecretsVaultStore(new DriveTextFile(
                VoiceDriveFactory(sp), DriveSecretsVaultStore.FileName, sp.GetRequiredService<InMemoryDriveFileIdStore>(), readCache: DriveReadCache.Shared)));
        builder.Services.AddSingleton(sp =>
            new SecretsVaultService(sp.GetRequiredService<ISecretsVaultStore>(), () => CredentialStore.VaultPassphrase, MauiLog.Trail(LogSources.Vault)));
        // This account's own vault, in its own Drive: the calendar choices live here because they
        // differ between the household's installs, where the shared vault holds what they have in common.
        builder.Services.AddSingleton(sp =>
            new PersonalVaultAccess(
                new DrivePersonalVaultStore(new DriveTextFile(
                    VoiceDriveFactory(sp), DrivePersonalVaultStore.FileName, sp.GetRequiredService<InMemoryDriveFileIdStore>(), readCache: DriveReadCache.Shared)),
                () => CredentialStore.VaultPassphrase,
                MauiLog.Trail(LogSources.Vault)));
        builder.Services.AddSingleton<VaultSync>();

        // The household Foreword owns (Storyworthtelling.People): one encrypted, merge-safe file every app reads. This phone's copy
        // lives in its own folder; only the owner's account creates the Drive file.
        builder.Services.AddSingleton(sp =>
        {
            var role = () => ForewordHousehold.Role;
            return new Storyworthtelling.People.HouseholdPeopleFile(
                new Storyworthtelling.Household.LocalHouseholdStore(ForewordHousehold.Folder, "people.json"),
                new Storyworthtelling.Household.DriveHouseholdStore(
                    new DriveTextFile(VoiceDriveFactory(sp), Storyworthtelling.People.PeopleFile.FileName, sp.GetRequiredService<InMemoryDriveFileIdStore>(), readCache: DriveReadCache.Shared),
                    Storyworthtelling.People.PeopleFile.FileName,
                    () => CredentialStore.VaultPassphrase,
                    () => Storyworthtelling.Household.HouseholdSync.MayCreateFile(role())),
                new Storyworthtelling.People.PeopleInstallStore(ForewordHousehold.Folder),
                new Storyworthtelling.People.PeopleFileSeams(
                    () => CredentialStore.VaultPassphrase.Length > 0,
                    () => CredentialStore.GoogleAccountEmail.Length > 0,
                    role,
                    () => DateTimeOffset.UtcNow),
                Storyworthtelling.People.PeopleFileAccess.Owner);
        });

        // The household's shared chores: one encrypted merge-safe Drive file that both phones read and write. Its own folder,
        // so its install id and clock are not the household's.
        builder.Services.AddSingleton(sp =>
        {
            var role = () => ForewordHousehold.Role;
            var folder = Path.Combine(ForewordHousehold.Folder, "chores");
            return new Foreword.Infrastructure.Chores.ChoreFile(
                new Storyworthtelling.Household.LocalHouseholdStore(folder, Foreword.Infrastructure.Chores.ChoreFile.FileName),
                new Storyworthtelling.Household.DriveHouseholdStore(
                    new DriveTextFile(VoiceDriveFactory(sp), Foreword.Infrastructure.Chores.ChoreFile.FileName, sp.GetRequiredService<InMemoryDriveFileIdStore>(), readCache: DriveReadCache.Shared),
                    Foreword.Infrastructure.Chores.ChoreFile.FileName,
                    () => CredentialStore.VaultPassphrase,
                    () => Storyworthtelling.Household.HouseholdSync.MayCreateFile(role())),
                new Storyworthtelling.People.PeopleInstallStore(folder),
                new Foreword.Infrastructure.Chores.ChoreFileSeams(
                    () => CredentialStore.VaultPassphrase.Length > 0,
                    () => CredentialStore.GoogleAccountEmail.Length > 0,
                    () => DateTimeOffset.UtcNow));
        });

        // The private prayer archive: its own Drive file, encrypted with the same passphrase the
        // vault uses. A separate file rather than a section of the vault, because the vault is read
        // by every app in the suite and this is read by one.
        builder.Services.AddSingleton<IPrayerArchive>(sp =>
            new DrivePrayerArchive(new DriveTextFile(
                VoiceDriveFactory(sp), DrivePrayerArchive.FileName,
                sp.GetRequiredService<InMemoryDriveFileIdStore>(), readCache: DriveReadCache.Shared)));
        // The Bible reading plan: its sheet or PDF in Drive, the passages' words from API.Bible, and both put together for the page.
        builder.Services.AddSingleton<Foreword.Infrastructure.Reading.IPlanSheets>(sp =>
            new Foreword.Infrastructure.Reading.DrivePlanSheets(VoiceDriveFactory(sp)));
        // One instance, so The Day and the prayer document read one morning's plan once. Only the owner's phone looks for a plan.
        builder.Services.AddSingleton(sp => new Foreword.Infrastructure.Reading.ReadingPlans(
            sp.GetRequiredService<Foreword.Infrastructure.Reading.IPlanSheets>(),
            () => Foreword.Infrastructure.Reading.PlanChoice.Read(CredentialStore.ReadingPlanJson),
            choice => CredentialStore.ReadingPlanJson = choice.Write(),
            () => ForewordHousehold.Role == Storyworthtelling.Household.HouseholdFileRole.Owner,
            Path.Combine(FileSystem.AppDataDirectory, Foreword.Infrastructure.Reading.ReadingPlans.FileName),
            sp.GetRequiredService<ILogger<Foreword.Infrastructure.Reading.ReadingPlans>>()));
        builder.Services.AddSingleton<IReadingPlan>(sp => sp.GetRequiredService<Foreword.Infrastructure.Reading.ReadingPlans>());
        builder.Services.AddHttpClient(nameof(Foreword.Infrastructure.Reading.ApiBibleClient), client => client.Timeout = TimeSpan.FromSeconds(40))
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);
        builder.Services.AddTransient<IScriptureText>(sp => new Foreword.Infrastructure.Reading.ApiBibleClient(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(Foreword.Infrastructure.Reading.ApiBibleClient)),
            () => CredentialStore.ApiBibleKey,
            Path.Combine(FileSystem.AppDataDirectory, Foreword.Infrastructure.Reading.ApiBibleClient.CacheFileName),
            () => DateTimeOffset.UtcNow,
            sp.GetRequiredService<ILogger<Foreword.Infrastructure.Reading.ApiBibleClient>>(),
            sp.GetService<ICredentialHealthSink>()));
        builder.Services.AddTransient<IMorningReadings, Foreword.Infrastructure.Reading.MorningReadings>();

        // The Bible in its own languages, which the owner translates once Revelation is read. Its files are some 20 MB each.
        builder.Services.AddHttpClient(nameof(Foreword.Infrastructure.Reading.InterlinearTexts), client => client.Timeout = TimeSpan.FromMinutes(5))
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);
        static string OriginalsFolder() => Path.Combine(FileSystem.AppDataDirectory, "originals"); // not copy: a folder on the phone
        builder.Services.AddSingleton(sp => new Foreword.Infrastructure.Reading.Septuagint(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(Foreword.Infrastructure.Reading.InterlinearTexts)),
            OriginalsFolder(),
            new DriveTextFile(VoiceDriveFactory(sp), Foreword.Infrastructure.Reading.Septuagint.FileName,
                sp.GetRequiredService<InMemoryDriveFileIdStore>(), readCache: DriveReadCache.Shared),
            sp.GetRequiredService<ILogger<Foreword.Infrastructure.Reading.Septuagint>>()));
        builder.Services.AddSingleton<IInterlinearTexts>(sp => new Foreword.Infrastructure.Reading.InterlinearTexts(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(Foreword.Infrastructure.Reading.InterlinearTexts)),
            OriginalsFolder(),
            sp.GetRequiredService<Foreword.Infrastructure.Reading.Septuagint>(),
            sp.GetRequiredService<ILogger<Foreword.Infrastructure.Reading.InterlinearTexts>>()));
        builder.Services.AddSingleton<ITranslations>(sp => new Foreword.Infrastructure.Reading.DriveTranslations(
            book => new DriveTextFile(VoiceDriveFactory(sp), Foreword.Infrastructure.Reading.DriveTranslations.FileName(book),
                sp.GetRequiredService<InMemoryDriveFileIdStore>(), readCache: DriveReadCache.Shared),
            () => CredentialStore.VaultPassphrase));
        // Its handwriting read into text. One instance, so the morning and the screen never pay for the same verse twice.
        builder.Services.AddHttpClient(nameof(Foreword.Infrastructure.Reading.ClaudeTranslationReader), client => client.Timeout = TimeSpan.FromMinutes(5))
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);
        builder.Services.AddSingleton<ITranslationReader>(sp => new Foreword.Infrastructure.Reading.ClaudeTranslationReader(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(Foreword.Infrastructure.Reading.ClaudeTranslationReader)),
            sp.GetRequiredService<IOptions<AnthropicOptions>>(), sp.GetService<ICredentialHealthSink>()));
        builder.Services.AddSingleton<Foreword.Infrastructure.Reading.TranslationTyping>();

        // The owner's own chapter and its commentaries, out of the Library Plate fills in Drive. One instance of each, so The
        // Day's checklist, the prayer document and the Reading screen set a chapter once.
        builder.Services.AddSingleton(sp => new Foreword.Infrastructure.Reading.StudyLibrary(
            new Foreword.Infrastructure.Reading.DriveLibraryBooks(VoiceDriveFactory(sp)),
            () => CredentialStore.OwnReading,
            Path.Combine(FileSystem.AppDataDirectory, "library"), // not copy: a folder on the phone
            sp.GetRequiredService<ILogger<Foreword.Infrastructure.Reading.StudyLibrary>>()));
        builder.Services.AddSingleton(sp => new Foreword.Infrastructure.Reading.OwnReadings(
            sp.GetRequiredService<Foreword.Infrastructure.Reading.StudyLibrary>(),
            () => CredentialStore.OwnReading,
            state =>
            {
                CredentialStore.OwnReading = state;
                // The place outlives the phone, in this account's own vault. Best effort, like the calendar choices beside it.
                _ = sp.GetRequiredService<VaultSync>().PublishReadingAsync(CancellationToken.None);
            },
            sp.GetRequiredService<ILogger<Foreword.Infrastructure.Reading.OwnReadings>>(),
            sp.GetRequiredService<IInterlinearTexts>(),
            sp.GetRequiredService<ITranslations>()));
        builder.Services.AddSingleton<IOwnReadings>(sp => sp.GetRequiredService<Foreword.Infrastructure.Reading.OwnReadings>());
        // What the pen left on the reading pages: a sealed Drive file of its own, and where yesterday's pages were printed.
        builder.Services.AddSingleton<IPenNotes>(sp => new Foreword.Infrastructure.Reading.DrivePenNotes(
            new DriveTextFile(VoiceDriveFactory(sp), Foreword.Infrastructure.Reading.DrivePenNotes.FileName,
                sp.GetRequiredService<InMemoryDriveFileIdStore>(), readCache: DriveReadCache.Shared),
            () => CredentialStore.VaultPassphrase));
        builder.Services.AddSingleton<IPrintedReadings>(_ => new Foreword.Infrastructure.Reading.PrintedReadingFile(
            Path.Combine(FileSystem.AppDataDirectory, Foreword.Infrastructure.Reading.PrintedReadingFile.FileName)));
        builder.Services.AddTransient<Foreword.Infrastructure.Reading.ReadingPen>();
        builder.Services.AddTransient<PrayerSettings>();
        builder.Services.AddTransient<PrayerDeliveryService>(sp => new PrayerDeliveryService(
            sp.GetRequiredService<IPrayerArchive>(),
            sp.GetRequiredService<IJournalTranscriber>(),
            sp.GetRequiredService<IPastoralComposer>(),
            sp.GetRequiredService<IPrayerPdfComposer>(),
            sp.GetRequiredService<IRemarkableClient>(),
            sp.GetRequiredService<IPaperDelivery>(),
            () => CredentialStore.VaultPassphrase,
            sp.GetRequiredService<ILogger<PrayerDeliveryService>>(),
            sp.GetRequiredService<IMorningReadings>(),
            sp.GetRequiredService<IOwnReadings>(),
            sp.GetRequiredService<Foreword.Infrastructure.Reading.ReadingPen>()));
        builder.Services.AddSingleton<IVoiceConfigStore>(sp =>
            new VaultVoiceConfigStore(sp.GetRequiredService<ISecretsVaultStore>(), () => CredentialStore.VaultPassphrase));
        builder.Services.AddSingleton<DriveVoiceOptions>();
        builder.Services.AddSingleton<IOptions<VoiceOptions>>(sp => sp.GetRequiredService<DriveVoiceOptions>());
        builder.Services.AddHttpClient<IVoiceClient, VoiceClient>()
            .ConfigureHttpClient(client => client.Timeout = TimeSpan.FromMinutes(2))
            .ConfigurePrimaryHttpMessageHandler(AndroidHandler);
        builder.Services.AddTransient<VoicedMessenger>();
        // The suite's one rule for the welcome and the morning's three printed lines (audit W10.3, W10.4): each seat
        // on the Call Sheet written once per facts and day, kept across a restart in the seat memory file.
        builder.Services.AddSingleton(_ => new Storyworthtelling.CallSheet.SeatMemoryFile(
            Path.Combine(FileSystem.AppDataDirectory, "voice-seats.json")));
        builder.Services.AddSingleton(sp => new SeatVoice(
            sp.GetRequiredService<VoicedMessenger>(),
            cancellationToken => sp.GetRequiredService<DriveVoiceOptions>().RefreshAsync(cancellationToken),
            sp.GetRequiredService<Storyworthtelling.CallSheet.SeatMemoryFile>()));
        builder.Services.AddSingleton<Foreword.Infrastructure.Delivery.IMorningVoice, Foreword.Infrastructure.Delivery.SeatMorningVoice>();

        builder.Services.AddTransient<Pages.MainPage>();
        builder.Services.AddTransient<Pages.SetupPage>();
        builder.Services.AddTransient<Pages.RotationsPage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif
        // The delivery log (LOG-LOOP-PLAN.md §4.4), now with the cap it never had and sealed into the log loop's
        // outbox when full. The prayer categories keep only templates, levels and exception types (A2). Only Foreword's
        // own categories are kept from Information, as Index and Folio do: every category at Information let
        // HttpClientFactory write four lines a request across ten clients, burying the delivery lines and filling the
        // file, with request URLs whose query carries keys and the home's coordinates (audit 08 §32). Everything else,
        // System.Net.Http included, is kept from Warning.
        builder.Logging.AddProvider(MauiLog.Install(new FileLoggerOptions(
            FileSystem.AppDataDirectory, "delivery.log", 1_000_000,
            category => category.StartsWith("Foreword", StringComparison.Ordinal), PrayerLogCategories.Quiet)));

        // The log loop (LOG-LOOP-PLAN.md §3, §4): the tap watch, then — once the services exist — the launch line,
        // exit reasons and the Drive upload the head's worker runs inside the Saturday window.
        MauiTapWatch.Install(MauiLogLoop.Tap);
        var app = builder.Build();
        MauiLogLoop.Install(new MauiLoopSetup(
            "foreword", "Foreword", ForewordKeyActions.SendLogsNow,
            VoiceDriveFactory(app.Services),
            () => CredentialStore.VaultPassphrase,
            MauiLogLoop.PhoneFromVault(() => app.Services.GetRequiredService<SecretsVaultService>())));
        return app;
    }
}
