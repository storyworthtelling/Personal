using Foreword.Domain.Diagnostics;
using Storyworthtelling.Maui.Diagnostics;
using Foreword.Domain.Calendar;
using Microsoft.Extensions.DependencyInjection;
using Foreword.Infrastructure.Delivery;
using Storyworthtelling.Maui.State;
using Storyworthtelling.Maui.Views;
using Storyworthtelling.Voice;
using Storyworthtelling.Folds;

namespace Foreword.Android.Pages;

public partial class MainPage : BinderPage
{
    // The welcome line, from the suite's voice-line Call Sheet (audit W10.3).
    private static readonly Storyworthtelling.CallSheet.VoiceLine Welcome =
        Storyworthtelling.CallSheet.CallSheet.For("Foreword", "welcome");

    private static string CrashLogPath =>
        System.IO.Path.Combine(FileSystem.AppDataDirectory, "crash.log");

    private static string DeliveryLogPath =>
        System.IO.Path.Combine(FileSystem.AppDataDirectory, "delivery.log");

    private readonly SeatVoice voice;

    private readonly Button deliverNow = new() { Text = "Deliver now" };

    // The prayer lists, one tap from Today, quiet in the bar beside Deliver now (the approved mock-up).
    private readonly Button prayerLists = new() { Text = "Prayer lists", Style = Storyworthtelling.Maui.PaperResources.Token<Style>("QuietButton") };

    private readonly DogEarState dogEarState = new();
    private readonly DogEar dogEar;

    public MainPage(SeatVoice voice)
    {
        InitializeComponent();
        this.voice = voice;

        dogEar = new DogEar(dogEarState);
        dogEar.NoticesOpened += OnNoticesOpened;
        // In the frame's corner, beside the binder, like every page's (audit W8.3a: it sat inline, under the status line).
        SetCorner(dogEar, dogEarState);

        // Today is the app's root, so its tab is the one lit when nothing else is. The bar carries
        // the one thing this screen is for; Tasks and Settings used to sit here as quiet buttons,
        // and they are the binder's job now.
        Wrap(ForewordArea.Today, "Today");
        deliverNow.Clicked += OnDeliverNowClicked;
        prayerLists.Clicked += OnPrayerListsClicked;
        SetBar(prayerLists, deliverNow);
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        StatusLabel.Text = CredentialStore.LastDeliverySummary;
        ShowWallCalendar();
        RaiseUnreadableCalendarNotice();
        BuildFirstRun();
        DeliveryLogButton.IsVisible = System.IO.File.Exists(DeliveryLogPath) &&
                                      new System.IO.FileInfo(DeliveryLogPath).Length > 0;
        CrashLogButton.IsVisible = System.IO.File.Exists(CrashLogPath);

        var batteryOptimized = IsBatteryOptimized();
        BatteryWarningLabel.IsVisible = batteryOptimized;
        BatterySettingsButton.IsVisible = batteryOptimized;

        _ = ShowWelcomeAsync();
    }

    // The wall calendar: drawn at once from the days last read, then read again from Google in the
    // background so a day newly booked gets its dot. A calendar that will not read keeps the last dots.
    private void ShowWallCalendar()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        WallCalendar.Show(MonthSheet.For(today, CredentialStore.WallCalendarBusyDays(today)), MonthPictures.PictureFor(today));
        RaiseMonthPictureNotice(today);
        ConflictWatch.Raise(dogEarState, today);

        if (!CredentialStore.IsGoogleConfigured)
        {
            return;
        }

        _ = MainThread.InvokeOnMainThreadAsync(async () =>
        {
            try
            {
                var first = new DateOnly(today.Year, today.Month, 1);
                var calendar = IPlatformApplication.Current!.Services.GetRequiredService<Foreword.Domain.Interfaces.IGoogleCalendarClient>();
                var read = await calendar.GetEventsInRange(first, first.AddMonths(1).AddDays(-1));
                var busy = BusyDays.In(today, read.Events);
                CredentialStore.KeepWallCalendarBusyDays(today, busy);
                WallCalendar.Show(MonthSheet.For(today, busy), MonthPictures.PictureFor(today));

                // The month's own picture, painted the first time Today opens in it (or a morning ran first).
                if (await MonthPictures.RunIfDueAsync(IPlatformApplication.Current!.Services, today, CancellationToken.None))
                {
                    WallCalendar.Show(MonthSheet.For(today, busy), MonthPictures.PictureFor(today));
                }

                RaiseMonthPictureNotice(today);

                // The week's conflicts, checked at most every three hours, behind the same fold.
                if (await ConflictWatch.RunIfDueAsync(IPlatformApplication.Current!.Services, today, force: false))
                {
                    ConflictWatch.Raise(dogEarState, today);
                }
            }
            catch (Exception exception)
            {
                // Not a fold: the last dots stay, and the morning's own read is where a calendar's trouble is said.
                MauiLog.Current?.Write("Today", Microsoft.Extensions.Logging.LogLevel.Information, "The wall calendar kept its last dots: the month didn’t read", exception);
            }
        });
    }

    // A month whose picture could not be painted says why behind the fold; the season's picture stays up meanwhile.
    private void RaiseMonthPictureNotice(DateOnly today)
    {
        var why = MonthPictures.Problem(today);
        dogEarState.SetNotice(
            MonthPictures.NoticeKey,
            why is null ? null : new DogEarNotice("This month’s picture wasn’t painted", Sentence(why) + " The season’s picture stays up, and Foreword tries again later.", DogEarHue.Caution));
        dogEar.Refresh();
    }

    private static string Sentence(string words) =>
        words.Length == 0 ? "Something went wrong." : char.ToUpperInvariant(words[0]) + words[1..].TrimEnd('.') + ".";

    // The notice is the stored list of calendars the last morning skipped. It is raised from the store
    // every time the page appears, so a morning that reads everything clears it without any other step.
    private void RaiseUnreadableCalendarNotice()
    {
        var detail = UnreadableCalendarNotice.Detail(UnreadableCalendarNotice.Names(CredentialStore.UnreadableCalendars));
        dogEarState.SetNotice(
            UnreadableCalendarNotice.Key,
            detail is null ? null : new DogEarNotice("A calendar was skipped", detail, DogEarHue.Caution));
        // Google turned the background sign-in away: the calendar, Tasks and the vault are waiting (audit 11 §4).
        Storyworthtelling.Maui.Health.GoogleSignInHealth.Apply(dogEarState);
        dogEar.Refresh();
    }

    // Opening the dog-ear turns the page to the notices the kit collects; the same state the corner shows.
    private void OnNoticesOpened(IReadOnlyList<DogEarNotice> opened) =>
        _ = Navigation.PushAsync(new ForewordWaitingPage(ForewordArea.Today, dogEarState));

    // A greeting composed fresh in the owner's voice, shown only once a shared voice profile exists. Pulls
    // the Claude key from the shared Drive config first (RefreshAsync); everything degrades to a hidden
    // label when the profile, key, or Drive access isn't there — never blocks or crashes the page.
    private async Task ShowWelcomeAsync()
    {
        if (!CredentialStore.IsGoogleConfigured)
        {
            WelcomeLabel.IsVisible = false;
            return;
        }

        // The welcome on the suite's one rule (audit W10.3): written once a day and kept, not on every appearance.
        var message = await voice.ComposeAsync(Welcome, ["the owner is checking their morning brief"], CancellationToken.None);

        WelcomeLabel.Text = message;
        WelcomeLabel.IsVisible = !string.IsNullOrWhiteSpace(message);
    }

    private static bool IsBatteryOptimized()
    {
        var pm = global::Android.App.Application.Context
            .GetSystemService(global::Android.Content.Context.PowerService)
            as global::Android.OS.PowerManager;
        return pm != null &&
               !pm.IsIgnoringBatteryOptimizations(global::Android.App.Application.Context.PackageName);
    }

    private void OnBatterySettingsClicked(object sender, EventArgs e)
    {
        var packageName = global::Android.App.Application.Context.PackageName;
        var intent = new global::Android.Content.Intent(
            global::Android.Provider.Settings.ActionRequestIgnoreBatteryOptimizations);
        intent.SetData(global::Android.Net.Uri.Parse($"package:{packageName}"));
        Platform.CurrentActivity!.StartActivity(intent);
    }

    private async void OnDeliverNowClicked(object sender, EventArgs e)
    {
        if (!CredentialStore.IsConfigured)
        {
            // The first-run card on screen already says what is missing; keep quiet here.
            BuildFirstRun();
            return;
        }

        // The delivery log is no longer cleared here: it is the week's record the log loop uploads on Saturday.
        var delivering = MauiTapWatch.Action(ForewordKeyActions.DeliverNow, TimeSpan.FromMinutes(10));
        deliverNow.IsEnabled = false;
        // Loading is words (DESIGN.md §5).
        StatusLabel.Text = "Delivering — fetching today’s brief…";

        try
        {
            // The same run the morning makes: only what has not reached the tablet today is sent, so a second press
            // never puts a second brief on it (audit 11 §7).
            var outcome = await Task.Run(async () =>
            {
                using var scope = IPlatformApplication.Current!.Services.CreateScope();
                return await Morning.Deliver(scope.ServiceProvider, DateOnly.FromDateTime(DateTime.Today));
            });

            if (outcome.AnyFailed)
            {
                delivering.Failed(outcome.Summary());
                StatusLabel.Text = CredentialStore.LastDeliverySummary;
                DeliveryLogButton.IsVisible = true;
                return;
            }

            // Success is the state change: the status line is the record.
            delivering.Succeeded();
            StatusLabel.Text = CredentialStore.LastDeliverySummary;
            DeliveryLogButton.IsVisible = true;
        }
        catch (Exception ex)
        {
            delivering.Failed($"{ex.GetType().Name}: {ex.Message}");
            var fullMessage = FlattenException(ex);
            CredentialStore.LastDeliveryOutcome = $"Failed: {Storyworthtelling.Diagnostics.PlainError.Describe(ex)}";
            CredentialStore.LastDeliveryAtUtc = DateTime.UtcNow;
            StatusLabel.Text = CredentialStore.LastDeliverySummary;
            DeliveryLogButton.IsVisible = true;
            // The status line above already says it did not arrive and why (audit W8.2b: an alert repeated
            // it); the details still go to the clipboard for the record.
            await Clipboard.SetTextAsync(fullMessage);
            StatusLabel.Text = CredentialStore.LastDeliverySummary + " The details are copied.";
        }
        finally
        {
            deliverNow.IsEnabled = true;
        }
    }

    /// <summary>
    /// F1. What Foreword has, and what it is still waiting for.
    ///
    /// <para>There is no wizard and no blocking step, because the app is <b>useful part-way</b>:
    /// with Google alone it can already build the day from the calendar and tasks, an unpaired
    /// reMarkable does not stop the morning (the documents are built and held), and no New York
    /// Times key means a thinner brief rather than a failure. So this lists state and gets out
    /// of the way — it disappears entirely once there is nothing left to say.</para>
    /// </summary>
    private void BuildFirstRun()
    {
        var rows = new (bool Done, string Title, string Detail)[]
        {
            (CredentialStore.IsGoogleConfigured, "Google",
                CredentialStore.IsGoogleConfigured
                    ? CredentialStore.GoogleAccountEmail
                    : "Your calendar and tasks — the day can’t be built without it"),
            (!string.IsNullOrEmpty(CredentialStore.VaultPassphrase), "Vault",
                string.IsNullOrEmpty(CredentialStore.VaultPassphrase)
                    ? "One passphrase, and the rest of the keys restore themselves"
                    : "Restoring this phone’s keys from Drive"),
            (!string.IsNullOrEmpty(CredentialStore.RemarkableDeviceToken), "Your reMarkable",
                string.IsNullOrEmpty(CredentialStore.RemarkableDeviceToken)
                    ? "Not paired — documents are built and held until it is"
                    : "Paired"),
            (!string.IsNullOrEmpty(CredentialStore.NytSessionCookie), "The New York Times",
                string.IsNullOrEmpty(CredentialStore.NytSessionCookie)
                    ? "Needs your session cookie to read the articles in full"
                    : "Signed in"),
        };

        var done = rows.Count(r => r.Done);
        FirstRunSection.IsVisible = done < rows.Length;
        if (!FirstRunSection.IsVisible)
        {
            return;
        }

        FirstRunIntro.Text =
            "Foreword builds the morning and puts it on your reMarkable. It needs four things, "
            + "and keeps working as each one arrives.";

        FirstRunRows.Clear();
        var first = true;
        foreach (var (rowDone, title, detail) in rows)
        {
            if (!first)
            {
                FirstRunRows.Add(new BoxView { HeightRequest = 1, Color = LookupColor("Hairline") });
            }

            first = false;

            var row = new Grid
            {
                Padding = new Thickness(16, 12),
                ColumnDefinitions =
                {
                    new ColumnDefinition(new GridLength(24)),
                    new ColumnDefinition(GridLength.Star),
                },
            };

            // A tick or nothing. An unfinished row is not a failure and must not wear a cross:
            // three of these four are optional and the app runs without them.
            var mark = new Label
            {
                Text = rowDone ? "\u2713" : string.Empty,
                Style = LookupStyle("CardRowTitle"),
                TextColor = LookupColor("ActionMark"),
            };
            Grid.SetColumn(mark, 0);
            row.Add(mark);

            var text = new VerticalStackLayout
            {
                Children =
                {
                    new Label { Text = title, Style = LookupStyle("CardRowTitle") },
                    new Label { Text = detail, Style = LookupStyle("CardRowDescription") },
                },
            };
            Grid.SetColumn(text, 1);
            row.Add(text);

            FirstRunRows.Add(row);
        }

        FirstRunCaption.Text = $"{done} of {rows.Length}.";
    }

    private static Style? LookupStyle(string key) =>
        Application.Current?.Resources.TryGetValue(key, out var value) == true ? value as Style : null;

    private static Color LookupColor(string key) =>
        Application.Current?.Resources.TryGetValue(key, out var value) == true && value is Color color
            ? color
            : Colors.Transparent;

    private static string FlattenException(Exception ex)
    {
        var parts = new System.Text.StringBuilder();
        var current = ex;
        while (current != null)
        {
            parts.AppendLine(current.Message);
            if (!string.IsNullOrWhiteSpace(current.StackTrace))
                parts.AppendLine(current.StackTrace);
            current = current.InnerException;
            if (current != null) parts.AppendLine("Caused by:");
        }
        return parts.ToString().Trim();
    }

    private async void OnPrayerListsClicked(object sender, EventArgs e) =>
        await Navigation.PushAsync(
            IPlatformApplication.Current!.Services.GetRequiredService<RotationsPage>());

    private async void OnDeliveryLogClicked(object sender, EventArgs e)
    {
        var log = System.IO.File.Exists(DeliveryLogPath) ? System.IO.File.ReadAllText(DeliveryLogPath) : string.Empty;
        if (string.IsNullOrWhiteSpace(log))
        {
            StatusLabel.Text = "Nothing in the delivery log yet.";
            return;
        }

        // Read on a card, with what to do about it (audit W8.2b: an action sheet, then an alert).
        var action = await PaperCards.ShowText(this, "Delivery log", Tail(log), "Copy", "Share");
        if (action == "Copy")
        {
            await Clipboard.SetTextAsync(log);
            StatusLabel.Text = "Delivery log copied.";
        }
        else if (action == "Share")
        {
            await Share.RequestAsync(new ShareFileRequest { Title = "Foreword delivery log", File = new ShareFile(DeliveryLogPath) });
        }
    }

    private async void OnCrashLogClicked(object sender, EventArgs e)
    {
        var log = System.IO.File.Exists(CrashLogPath) ? System.IO.File.ReadAllText(CrashLogPath) : string.Empty;
        if (string.IsNullOrWhiteSpace(log))
        {
            CrashLogButton.IsVisible = false;
            return;
        }

        var action = await PaperCards.ShowText(this, "Crash log", Tail(log), "Clear", "Copy", "Share");
        if (action == "Copy")
        {
            await Clipboard.SetTextAsync(log);
            StatusLabel.Text = "Crash log copied.";
        }
        else if (action == "Share")
        {
            await Share.RequestAsync(new ShareFileRequest { Title = "Foreword crash log", File = new ShareFile(CrashLogPath) });
        }
        else if (action == "Clear")
        {
            // Undo-first (§7): the record is held for the fold's window and written back on undo.
            System.IO.File.Delete(CrashLogPath);
            CrashLogButton.IsVisible = false;
            dogEarState.BeginUndo("Cleared the crash log.", () =>
            {
                System.IO.File.WriteAllText(CrashLogPath, log);
                CrashLogButton.IsVisible = true;
            }, DateTimeOffset.Now, FoldTiming.UndoWindow);
            dogEar.Refresh();
        }
    }

    // The newest part of a long log; Share sends the whole of it.
    private static string Tail(string log) =>
        log.Length > 3000 ? "(the last part — Share sends the whole log)\n\n" + log[^3000..] : log;
}
