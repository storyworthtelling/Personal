using Foreword.Infrastructure.Vault;
using Foreword.Domain.Diagnostics;
using Storyworthtelling.Maui.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui;
using Foreword.Infrastructure.Calendar;
using Foreword.Infrastructure.Google;
using Foreword.Infrastructure.Maps;
using Foreword.Domain.Health;
using Storyworthtelling.Voice.Health;
using Storyworthtelling.Voice.Secrets;
using Storyworthtelling.Maui.Views;
using Foreword.Infrastructure.Reading;

namespace Foreword.Android.Pages;

/// <summary>
/// S1. Settings, on Flyleaf's group/card furniture.
///
/// <para>Two rules decide what is on it. <b>A working credential does not appear at all</b> —
/// not collapsed to a "Working" line, absent: the vault backs a key up and restores it, so a
/// healthy one has nothing to ask and nothing to show, and the row itself is the clutter. The
/// coloured <i>Needs you</i> group is built here rather than in XAML precisely because on a good
/// morning it has nothing in it and does not exist.</para>
///
/// <para><b>And there is no Save.</b> Every value commits as it changes, which is §5's inline
/// state change and the reason Score gives for its own vault field: leaving a screen never
/// blurs anything reliably, so a Save button is one that usually does nothing.</para>
/// </summary>
public partial class SetupPage : BinderPage
{
    public SetupPage()
    {
        InitializeComponent();
        Wrap(ForewordArea.Settings, "Settings");

        // The one shared formatter, so every app's foot line reads identically.
        BuildLineLabel.Text = Storyworthtelling.Updates.BuildLine.Format(
            "Foreword", Microsoft.Maui.ApplicationModel.AppInfo.Current.VersionString,
            Microsoft.Maui.ApplicationModel.AppInfo.Current.PackageName);
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        // A sign-in Google turned away says so on the button (audit 11 §4).
        GoogleSignInButton.Text = Storyworthtelling.Maui.Health.GoogleSignInHealth.ButtonLabel("Sign in");

        // Read from the worker's own constants, so the screen cannot state a delivery time the
        // schedule does not use.
        var scheduled = new DateTime(1, 1, 1, DeliveryWorker.DeliveryHour, DeliveryWorker.DeliveryMinute, 0);
        DeliveryTimeLabel.Text = Storyworthtelling.Time.TimeFormats.Clock12(scheduled);

        DestinationLabel.Text = string.IsNullOrEmpty(CredentialStore.GoogleAccountEmail)
            ? "Your reMarkable"
            : $"Your reMarkable · {CredentialStore.GoogleAccountEmail}";

        LastDeliveryCaption.Text = CredentialStore.LastDeliverySummary;

        // The pairing's health, not the token's presence: a revoked pairing used to read "Paired" (audit 11 §11).
        var pairing = Storyworthtelling.Remarkable.RemarkablePairingStatus.Describe(
            !string.IsNullOrEmpty(CredentialStore.RemarkableDeviceToken),
            Storyworthtelling.Maui.Health.MauiCredentialHealth.Store().Load().Get(Storyworthtelling.Remarkable.RemarkableCredentialId.Value),
            "Not paired — documents are built and held until it is");
        RemarkableStatusLabel.Text = pairing.Line;
        RemarkableReplaceButton.Text = pairing.Button;
        // A pairing that works needs nothing, so it is not on the screen (owner's ruling, audit W8.4b).
        RemarkableRow.IsVisible = pairing.NeedsPairing || RemarkableFields.IsVisible;
        RemarkableDivider.IsVisible = RemarkableRow.IsVisible;

        GoogleStatusLabel.Text = CredentialStore.IsGoogleConfigured
            ? CredentialStore.GoogleAccountEmail
            : "Not signed in";

        VaultPassphraseEntry.Text = CredentialStore.VaultPassphrase;

        var mapped = new CalendarSettings();
        mapped.Reload();
        var count = mapped.Mapping.CalendarColumns.Count
            + mapped.Mapping.SplitCalendars.Count
            + mapped.Mapping.EveryoneCalendars.Count
            + mapped.Mapping.NotPrintedCalendars.Count
            + (string.IsNullOrEmpty(mapped.Mapping.FamilyCalendarId) ? 0 : 1);
        CalendarSummaryLabel.Text = count == 0
            ? "None set up yet — nothing will print"
            : $"{count} set up";

        KeyConsoleLink.Fill(MapsConsoleLink, CredentialIds.Maps);
        KeyConsoleLink.Fill(RemarkableConsoleLink, Storyworthtelling.Remarkable.RemarkableCredentialId.Value);
        RenderMaps();
        _ = LocateHomeAsync();
        RenderSources();
        RenderInstall();
        RenderPrayer();
        RenderReading();
        BuildNeedsYou();
    }

    // ---- The brief =========================================================

    private void RenderSources()
    {
        var brief = new BriefSettings();
        brief.Reload();

        var feeds = brief.Feeds.Count;
        var refusing = brief.Feeds.Count(feed => feed.FailingSince is not null);

        SourcesSummaryLabel.Text = feeds == 0
            ? $"{brief.NewsCount + brief.OpinionCount} stories from the paper · no feeds yet"
            : refusing == 0
                ? $"{brief.NewsCount + brief.OpinionCount} from the paper · {feeds} feed{(feeds == 1 ? "" : "s")}"
                : $"{brief.NewsCount + brief.OpinionCount} from the paper · {feeds} feeds, {refusing} refusing";
    }

    private async void OnSourcesClicked(object sender, EventArgs e) =>
        await Navigation.PushAsync(new SourcesPage());

    // ---- This install ======================================================

    /// <summary>
    /// Whose phone this is — said, not asked.
    ///
    /// <para>Inferred from the signed-in account: an address entered on the calendar screen names the
    /// person outright, and otherwise the account that owns the shared vault is the account holder and
    /// any other account is their partner. A row that asked would be a question with an obvious answer
    /// put to everybody, which is the kind of setup step this app does not have.</para>
    /// </summary>
    private void RenderInstall()
    {
        var owner = IPlatformApplication.Current!.Services
            .GetRequiredService<CalendarColumnMapper>().Owner;
        var email = CredentialStore.GoogleAccountEmail;

        OwnerLabel.Text = $"{owner}’s";

        InstallCaption.Text = string.IsNullOrEmpty(email)
            ? "Sign in to Google and this fills itself in."
            : $"Worked out from {email}. A note with nobody named on it goes to {owner}.";
    }

    // ---- Prayer ============================================================

    /// <summary>
    /// What the prayer row says before it is opened.
    ///
    /// <para>Deliberately <b>not</b> a count of the lists, which would need the encrypted archive
    /// off Drive and would make this screen wait on a network call to draw a summary line. It says
    /// what last happened to the document instead — which is the question a settings screen can
    /// answer from the phone, and the more useful one.</para>
    /// </summary>
    private void RenderPrayer() =>
        PrayerSummaryLabel.Text = string.IsNullOrEmpty(CredentialStore.LastPrayerOutcome)
            ? "Not delivered yet"
            : CredentialStore.LastPrayerOutcome;

    private async void OnRotationsClicked(object sender, EventArgs e) =>
        await Navigation.PushAsync(
            IPlatformApplication.Current!.Services.GetRequiredService<RotationsPage>());

    // ---- Reading ===========================================================

    private const string NoPlan = "No reading plan";

    private static PlanChoice ReadingPlan => PlanChoice.Read(CredentialStore.ReadingPlanJson);

    /// <summary>Whether this phone has a reading plan or will look for one, so its key is only asked for where it is used.</summary>
    private static bool ReadsAPlan =>
        !ReadingPlan.Off && (ReadingPlan.Sheet is not null || ForewordHousehold.Role == Storyworthtelling.Household.HouseholdFileRole.Owner);

    private void RenderReading()
    {
        var plan = ReadingPlan;
        ReadingPlanLabel.Text = plan.Sheet?.Name.Replace('_', ' ')
            ?? (ReadsAPlan ? "Foreword looks in your Drive for a reading plan, a sheet or a PDF" : NoPlan);
        ReadingPlanButton.Text = plan.Sheet is null ? "Choose" : "Change";

        var own = CredentialStore.OwnReading;
        ReadingGroup.Meta = plan.Sheet is null && own.Reading is null ? null : "On";
        var choice = new PaperSegmented(["On", "Off"], own.Reading is null ? "Off" : "On");
        choice.Picked += OnOwnReadingPicked;
        OwnReadingSwitch.Content = choice;
    }

    // On with nowhere to start asks where; the row says On once a place is chosen.
    private async void OnOwnReadingPicked(string picked)
    {
        var own = IPlatformApplication.Current!.Services.GetRequiredService<Foreword.Infrastructure.Reading.OwnReadings>();
        if (picked == "On" && own.State.Place is null)
        {
            await Navigation.PushAsync(new ReadingPlacePage());
            return;
        }

        own.Change(state => state with { Off = picked == "Off" });
        ReadingGroup.Meta = ReadingPlan.Sheet is null && own.State.Reading is null ? null : "On";
    }

    private async void OnReadingPlanClicked(object sender, EventArgs e)
    {
        ReadingPlanLabel.Text = "Looking in your Drive…";
        try
        {
            var sheets = await IPlatformApplication.Current!.Services.GetRequiredService<IPlanSheets>().ListAsync(CancellationToken.None);
            var picked = await PaperCards.Choose(
                this, "Bible reading plan", "Sheets and PDFs in your Drive that look like a reading plan", [.. sheets.Select(sheet => sheet.Name).Distinct(), NoPlan]);
            var unread = false;
            if (picked == NoPlan)
            {
                CredentialStore.ReadingPlanJson = new PlanChoice(Off: true).Write();
            }
            else if (picked is not null)
            {
                ReadingPlanLabel.Text = "Reading the plan…";
                unread = !await IPlatformApplication.Current!.Services.GetRequiredService<ReadingPlans>()
                    .ChooseAsync(sheets.First(sheet => sheet.Name == picked), CancellationToken.None);
            }

            RenderReading();
            BuildNeedsYou();
            if (unread)
            {
                ReadingPlanLabel.Text = $"Foreword couldn’t find a day’s readings in {picked}.";
            }
        }
        catch (Exception ex)
        {
            ReadingPlanLabel.Text = Storyworthtelling.Diagnostics.PlainError.Describe(ex, "Google Drive");
        }
    }

    // ---- Weather & drives ==================================================

    /// <summary>
    /// The Maps key field follows the same rule as every other credential in the suite: it is shown
    /// only when it is missing or a live call with it was just rejected, and a working key collapses
    /// to a line and a Replace button. A key that works is a done state, not something to keep on
    /// screen — the vault backs it up, so it never has to be read back off this page.
    /// </summary>
    private void RenderMaps()
    {
        var state = CredentialFieldState.Decide(
            !string.IsNullOrEmpty(CredentialStore.MapsApiKey),
            CredentialHealth().Get(CredentialIds.Maps));

        // A working key is not on the screen at all (owner's ruling, audit W8.4b).
        MapsKeyBlock.IsVisible = state.Appears;

        if (MapsKeyBlock.IsVisible)
        {
            MapsKeyEntry.Text = CredentialStore.MapsApiKey;
        }

        RenderHome();
    }

    /// <summary>
    /// Committed as it is typed, like every other field on this screen — there is no Save, and a
    /// value the owner typed and then navigated away from is exactly the one they meant to set.
    /// </summary>
    private void OnMapsKeyChanged(object sender, TextChangedEventArgs e)
    {
        CredentialStore.MapsApiKey = (e.NewTextValue ?? string.Empty).Trim();
        MarkChanged(ForewordVaultSection.MapsKey);
    }

    /// <summary>Records a field the owner changed, so the next vault publish may replace the vault's copy.</summary>
    private static void MarkChanged(string field) =>
        IPlatformApplication.Current?.Services.GetService<VaultSync>()?.MarkChanged(field);

    // ---- Home: found, not asked ============================================

    /// <summary>The owner pressed Change: the address field opens over the found one.</summary>
    private bool changingHome;

    /// <summary>A lookup is running, so the row says so instead of asking.</summary>
    private bool lookingForHome;

    /// <summary>
    /// Once per visit to Settings. The lookup can put a consent screen in front of the owner, and
    /// asking again every time they come back from a sub-page would be nagging.
    /// </summary>
    private bool homeLookedUp;

    private static HomeLocation StoredHome() =>
        new(CredentialStore.HomeAddress, CredentialStore.HomeLatitude, CredentialStore.HomeLongitude);

    /// <summary>
    /// The home row. Found, it is one line and a Change button; the address field appears only once a
    /// lookup has come back empty (or the owner asked to change it), and the point field only when
    /// Google could not place the address. While a lookup runs the row says so — a status sentence,
    /// not a spinner.
    /// </summary>
    private void RenderHome()
    {
        var home = StoredHome();
        var settled = homeLookedUp && !lookingForHome;
        var askAddress = changingHome || (settled && !home.HasAddress);
        var askPoint = !changingHome && settled && home.HasAddress && !home.HasPoint;

        HomeSummaryLabel.Text = lookingForHome
            ? "Looking for home in your Google account…"
            : home.HasAddress
                ? home.Address
                : string.IsNullOrEmpty(CredentialStore.GoogleAccountEmail)
                    ? "Sign in to Google and this fills itself in, or type it below."
                    : "Not in your Google account — type it below.";

        HomeChangeButton.IsVisible = home.HasAddress && !changingHome && !lookingForHome;

        if (askAddress && !HomeAddressEntry.IsVisible)
        {
            HomeAddressEntry.Text = home.Address;
        }

        HomeAddressEntry.IsVisible = askAddress;

        if (askPoint && !HomePointEntry.IsVisible)
        {
            HomePointEntry.Text = string.Empty;
        }

        HomePointEntry.IsVisible = askPoint;
        HomePointHint.IsVisible = askPoint;
    }

    /// <summary>
    /// Fills in whatever of the house is missing: the address from the account's own home address,
    /// the point by geocoding it. Nothing already set is replaced. What is found is kept and backed
    /// up to the vault, beside the Maps key it belongs with.
    /// </summary>
    private async Task LocateHomeAsync()
    {
        var home = StoredHome();
        if (lookingForHome || homeLookedUp || (home.HasAddress && home.HasPoint))
        {
            homeLookedUp = homeLookedUp || (home.HasAddress && home.HasPoint);
            RenderHome();
            return;
        }

        lookingForHome = true;
        RenderHome();

        try
        {
            var services = IPlatformApplication.Current!.Services;
            var people = services.GetRequiredService<GooglePeopleClient>();

            var found = await services.GetRequiredService<HomeLocator>().Fill(home, async () =>
            {
                if (Platform.CurrentActivity is not { } activity
                    || await Foreword.Android.Google.DeviceAccountSignIn.TokenFor(
                        activity, GooglePeopleClient.Scope) is not { } token)
                {
                    return null;
                }

                return await people.HomeAddress(token);
            });

            if (found != home)
            {
                CredentialStore.HomeAddress = found.Address;
                CredentialStore.HomeLatitude = found.Latitude;
                CredentialStore.HomeLongitude = found.Longitude;
                await PublishToVaultAsync();
            }
        }
        catch (Exception)
        {
            // Nothing found is not a failure: the fields below simply ask.
        }
        finally
        {
            lookingForHome = false;
            homeLookedUp = true;
            RenderHome();
        }
    }

    private void OnChangeHome(object sender, EventArgs e)
    {
        changingHome = true;
        RenderHome();
        HomeAddressEntry.Focus();
    }

    private async void OnHomeAddressCompleted(object sender, EventArgs e) => await CommitHomeAddressAsync();

    private async void OnHomeAddressUnfocused(object sender, FocusEventArgs e) => await CommitHomeAddressAsync();

    /// <summary>
    /// A typed address is the owner's and wins over the account's. A new address makes the old point
    /// wrong, so it is cleared and the new one geocoded — the point field appears only if that fails.
    /// </summary>
    private async Task CommitHomeAddressAsync()
    {
        var typed = (HomeAddressEntry.Text ?? string.Empty).Trim();
        var wasChanging = changingHome;
        changingHome = false;

        if (typed.Length == 0 || typed == CredentialStore.HomeAddress)
        {
            if (wasChanging)
            {
                RenderHome();
            }

            return;
        }

        CredentialStore.HomeAddress = typed;
        CredentialStore.HomeLatitude = 0;
        CredentialStore.HomeLongitude = 0;
        MarkChanged(ForewordVaultSection.Home);

        homeLookedUp = false;
        await LocateHomeAsync();
    }

    /// <summary>
    /// "39.7817, -89.6501" — one field rather than two, because a point is one thing to copy out of
    /// a map and two fields is two chances to paste half of it. A value that is not a pair is
    /// ignored rather than half-applied: a latitude saved without its longitude would put the
    /// household's forecast on a meridian.
    /// </summary>
    private void OnHomePointChanged(object sender, TextChangedEventArgs e)
    {
        var parts = (e.NewTextValue ?? string.Empty).Split(',', StringSplitOptions.TrimEntries);

        if (parts.Length == 2
            && double.TryParse(parts[0], System.Globalization.CultureInfo.InvariantCulture, out var latitude)
            && double.TryParse(parts[1], System.Globalization.CultureInfo.InvariantCulture, out var longitude))
        {
            CredentialStore.HomeLatitude = latitude;
            CredentialStore.HomeLongitude = longitude;
            MarkChanged(ForewordVaultSection.Home);
        }
    }

    // ---- Needs you =========================================================

    /// <summary>
    /// One row per credential that is missing or was just rejected, and nothing at all when none
    /// is: a working key is not on the screen (owner's ruling, audit W8.4b).
    /// <see cref="CredentialFieldState.Decide"/> decides which.
    /// </summary>
    private void BuildNeedsYou()
    {
        NeedsYouRows.Clear();
        var report = CredentialHealth();

        var wanted = new (string Id, string Title, string Hint, Func<string> Read, Action<string> Write)[]
        {
            (CredentialIds.NytCookie, "New York Times — session cookie",
                "Sign in at nytimes.com in a computer’s browser, then copy the NYT-S cookie from the browser’s site settings.",
                () => CredentialStore.NytSessionCookie, v => { CredentialStore.NytSessionCookie = v; MarkChanged(ForewordVaultSection.NytCookie); }),
            // No Claude row: the key is the shared vault's, entered once in Folio, like every other app's.
        };
        if (ReadsAPlan)
        {
            wanted =
            [
                .. wanted,
                (CredentialIds.ApiBible, "API.Bible key",
                    "For the words of your Bible reading plan. A free plan is enough for personal use: choose the NLT when you sign up, then copy the key from your dashboard.",
                    () => CredentialStore.ApiBibleKey, v => { CredentialStore.ApiBibleKey = v; MarkChanged(ForewordVaultSection.BibleKey); }),
            ];
        }

        var shown = 0;
        foreach (var (id, title, hint, read, write) in wanted)
        {
            var state = CredentialFieldState.Decide(!string.IsNullOrEmpty(read()), report.Get(id));
            if (!state.Appears)
            {
                continue;
            }

            if (shown > 0)
            {
                NeedsYouRows.Add(new BoxView
                {
                    HeightRequest = 1,
                    Color = LookupColor("Hairline"),
                });
            }

            NeedsYouRows.Add(BuildNeedsYouRow(id, title, state.StatusText, hint, read(), write));
            shown++;
        }

        // The Connections line says how many keys need the owner; nothing on a good morning.
        ConnectionsGroup.Meta = shown switch { 0 => null, 1 => "1 needs you", _ => $"{shown} need you" };
        NeedsYouCard.IsVisible = shown > 0;
    }

    private View BuildNeedsYouRow(
        string id, string title, string status, string hint, string current, Action<string> write)
    {
        var entry = new Entry
        {
            Text = current,
            Placeholder = "Paste it here",
            Style = LookupStyle("MonoEntry"),
        };

        // Committed as it is typed. There is no Save on this screen, so anything waiting for
        // one would be lost by leaving — which, for a credential the owner has just pasted in,
        // is the worst possible moment to lose it.
        entry.TextChanged += (_, e) => write(e.NewTextValue?.Trim() ?? string.Empty);
        entry.Unfocused += async (_, _) => await PublishToVaultAsync();

        var row = new VerticalStackLayout
        {
            Padding = new Thickness(16, 12),
            Spacing = 8,
            Children =
            {
                new Label { Text = title, Style = LookupStyle("CardRowTitle"), TextColor = LookupColor("ActionMark") },
                new Label { Text = status, Style = LookupStyle("CardRowDescription") },
                entry,
                new Label { Text = hint, Style = LookupStyle("CardRowDescription") },
            },
        };
        // The session cookie is signed in to here, not made in a console.
        if (id == CredentialIds.NytCookie)
        {
            var signIn = new Button { Text = "Sign in on this phone", Style = LookupStyle("SecondaryButton") };
            signIn.Clicked += async (_, _) => await Navigation.PushAsync(new NytSignInPage());
            row.Children.Add(signIn);
        }

        // Where the key is made, when it is made in a provider's console (the session cookie is not).
        if (KeyConsoleLink.For(id) is { } link)
        {
            row.Children.Add(link);
        }

        return row;
    }

    private static CredentialHealthReport CredentialHealth() =>
        IPlatformApplication.Current!.Services.GetRequiredService<Storyworthtelling.Voice.Health.CredentialHealthStore>().Load();

    // Styles and colours live in the app-wide merged dictionaries, which a page's own Resources
    // indexer does not search; TryGetValue on the application resources walks them.
    private static Style? LookupStyle(string key) =>
        Application.Current?.Resources.TryGetValue(key, out var value) == true ? value as Style : null;

    private static Color LookupColor(string key) =>
        Application.Current?.Resources.TryGetValue(key, out var value) == true && value is Color color
            ? color
            : Colors.Transparent;

    // ---- Vault =============================================================

    private void OnVaultPassphraseChanged(object sender, TextChangedEventArgs e)
    {
        // Persisted as it is typed rather than on blur, exactly as Score does: leaving this
        // screen never reliably blurs the field, and the passphrase is the one secret the vault
        // cannot restore if it is lost.
        CredentialStore.VaultPassphrase = e.NewTextValue ?? string.Empty;
    }

    /// <summary>
    /// Publishes this app's section to the encrypted Drive vault, and speaks up only when a
    /// passphrase was set and the backup still did not land. A no-passphrase skip stays quiet:
    /// the app simply is not in the vault yet.
    /// </summary>
    private async Task PublishToVaultAsync()
    {
        SecretsVaultPublishResult result;
        try
        {
            var sync = IPlatformApplication.Current!.Services.GetService<VaultSync>();
            if (sync is null)
            {
                return;
            }

            result = await sync.PublishAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            result = SecretsVaultPublishResult.WriteFailed(ex.Message);
        }

        // Said under the passphrase, where the backup is set up, not in an alert (audit W8.2b).
        VaultProblemLabel.Text = result.NeedsAttention ? "The vault backup didn’t finish: " + result.Message : string.Empty;
        VaultProblemLabel.IsVisible = result.NeedsAttention;
    }

    // ---- Where it goes =====================================================

    private void OnReplaceRemarkableClicked(object sender, EventArgs e)
    {
        RemarkableFields.IsVisible = !RemarkableFields.IsVisible;
        if (RemarkableFields.IsVisible)
        {
            RemarkableTokenEntry.Focus();
        }
    }

    private async void OnRegisterRemarkableClicked(object sender, EventArgs e)
    {
        var code = RemarkableTokenEntry.Text?.Trim();
        if (string.IsNullOrWhiteSpace(code))
        {
            return;
        }

        var pairing = MauiTapWatch.Action(ForewordKeyActions.PairRemarkable, TimeSpan.FromMinutes(1));
        var pairingTrail = PairingTrail.Start();
        try
        {
            // Pair through the shared library rather than an inline POST.
            var registration = IPlatformApplication.Current!.Services
                .GetRequiredService<Storyworthtelling.Remarkable.IRemarkableRegistration>();
            var token = await registration.Register(code);
            pairing.Succeeded();
            PairingTrail.Paired(pairingTrail);

            CredentialStore.RemarkableDeviceToken = token;
            MarkChanged(ForewordVaultSection.Remarkable);
            // Back up the freshly paired token so a later reset does not force re-registration.
            await PublishToVaultAsync();

            // Success is the state change, not an alert: the row now says Paired.
            RemarkableFields.IsVisible = false;
            RemarkableTokenEntry.Text = string.Empty;
            RemarkableStatusLabel.Text = "Paired";
            RemarkableReplaceButton.Text = "Re-pair";
        }
        catch (HttpRequestException ex)
        {
            pairing.Failed($"HTTP {(int?)ex.StatusCode}");
            PairingTrail.Failed(pairingTrail, ex);
            RemarkableStatusLabel.Text =
                "The reMarkable didn’t accept that code. Get a fresh one and pair again.";
        }
        catch (Exception ex)
        {
            pairing.Failed(ex.GetType().Name);
            PairingTrail.Failed(pairingTrail, ex);
            RemarkableStatusLabel.Text = $"Pairing failed — {Storyworthtelling.Diagnostics.PlainError.Describe(ex, "reMarkable")}";
        }
    }

    private async void OnGoogleSignInClicked(object sender, EventArgs e)
    {
        var activity = Platform.CurrentActivity;
        if (activity is null)
        {
            GoogleStatusLabel.Text = "Couldn’t start sign-in — no active window.";
            return;
        }

        try
        {
            var email = await Foreword.Android.Google.DeviceAccountSignIn.SignIn(activity);
            GoogleStatusLabel.Text = email;
            DestinationLabel.Text = $"Your reMarkable · {email}";

            // A new account can answer both questions this screen used to ask.
            RenderInstall();
            homeLookedUp = false;
            await LocateHomeAsync();
        }
        catch (Exception ex)
        {
            var fullMessage = FlattenException(ex);
            GoogleStatusLabel.Text = "Sign-in failed — details copied to the clipboard.";
            await Clipboard.SetTextAsync(fullMessage);
        }
    }

    private static string FlattenException(Exception ex)
    {
        var parts = new System.Text.StringBuilder();
        var current = ex;
        while (current != null)
        {
            parts.AppendLine(current.Message);
            if (!string.IsNullOrWhiteSpace(current.StackTrace))
            {
                parts.AppendLine(current.StackTrace);
            }

            current = current.InnerException;
            if (current != null)
            {
                parts.AppendLine("Caused by:");
            }
        }

        return parts.ToString().Trim();
    }

    // ---- Advanced ==========================================================

    private async void OnSendTestPageClicked(object sender, EventArgs e)
    {
        // Exists for the on-device test plan: waiting until 6:30 tomorrow to find out whether
        // pairing worked is not a test, it is a wait.
        TestPageButton.Text = "Sending…";
        try
        {
            var delivery = IPlatformApplication.Current!.Services
                .GetRequiredService<Foreword.Infrastructure.Delivery.CrosswordDeliveryService>();
            var outcome = await delivery.DeliverDailyPuzzle(DateOnly.FromDateTime(DateTime.Today));
            TestPageButton.Text = "Send";
            LastDeliveryCaption.Text = outcome;
        }
        catch (Exception ex)
        {
            TestPageButton.Text = "Send";
            LastDeliveryCaption.Text = $"Test page failed — {Storyworthtelling.Diagnostics.PlainError.Describe(ex, "reMarkable")}";
        }
    }

    private async void OnChoreTimeClicked(object sender, EventArgs e) =>
        await Navigation.PushAsync(new ChoreCapsPage());

    private async void OnCalendarsClicked(object sender, EventArgs e) =>
        await Navigation.PushAsync(new CalendarsPage());

    private async void OnDiagnosticsClicked(object sender, EventArgs e) =>
        await Navigation.PushAsync(new DiagnosticsPage());
}
