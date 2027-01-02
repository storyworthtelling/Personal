using Android.App;
using Android.Content;
using Android.OS;
using Android.Widget;
using Codex.Domain.Design;
using Codex.Domain.Diagnostics;
using Codex.Ui;
using Codex.Ui.Voice;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Voice.Health;

namespace Score;

/// <summary>
/// Setting up YouTube Music: its app, the two things Android asks a person to allow by hand, and the YouTube key Score
/// searches with, which a household that has Pulp's trailers already has. Only what is still missing takes any room.
/// </summary>
[Activity(Label = "YouTube Music", Theme = "@style/Theme.FocusPhone.Paper")]
public class YouTubeMusicActivity : Activity
{
    private LinearLayout body = null!;
    private Android.Views.View framed = null!;
    private string status = string.Empty;
    private string problem = string.Empty;
    private string typed = string.Empty;
    private bool working;

    // Google's page for making an export, with only YouTube on it.
    private const string TakeoutPage = "https://takeout.google.com/settings/takeout/custom/youtube"; // not copy: an address

    private string shelf = string.Empty;
    private string shelfProblem = string.Empty;
    private bool lookingAtShelf;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        TapWatch.Attach(this);
        PaperTransitions.Apply(this);
        var scroll = new ScrollView(this);
        body = new LinearLayout(this) { Orientation = Orientation.Vertical };
        scroll.AddView(body);
        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        framed = BinderFrame.Wrap(
            this, "YouTube Music", ScoreShellAreas.All[ScoreShellAreas.Settings].Hue, scroll,
            ScoreShellAreas.All, ScoreShellAreas.Settings, SwitchArea);
        root.AddView(framed, new LinearLayout.LayoutParams(
            Android.Views.ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });
        SetContentView(root);
        YouTubeMusicImportJob.Changed += Render;
        _ = LookInTheVaultAsync();
    }

    protected override void OnDestroy()
    {
        YouTubeMusicImportJob.Changed -= Render;
        base.OnDestroy();
    }

    // Back from Android's own settings, where two of the steps are done.
    protected override void OnResume()
    {
        base.OnResume();
        Render();
    }

    private static bool KeyRefused =>
        HeadCredentialHealth.Store().Load().Get(StreamingService.Current.CredentialId).Status == CredentialStatus.Failing;

    private void SwitchArea(int index)
    {
        ScoreActivity.PendingArea = index;
        StartActivity(new Intent(this, typeof(ScoreActivity)).AddFlags(ActivityFlags.ReorderToFront));
        Finish();
    }

    private void Render()
    {
        if (IsDestroyed)
        {
            return;
        }

        body.RemoveAllViews();
        if (status.Length > 0)
        {
            Add(PaperUi.StatusLine(this, status));
        }

        if (problem.Length > 0)
        {
            Add(PaperUi.ProblemLine(this, problem));
        }

        var setup = YouTubeMusicAccess.Setup(this);
        var needsKey = !working && (!setup.HasKey || KeyRefused);
        if (setup.IsReady && !needsKey)
        {
            Add(PaperUi.Body(this, "YouTube Music is ready."));
        }

        Add(PaperUi.Secondary(this,
            "YouTube Music’s own app plays the songs. It comes up for a moment when you start one, then Score comes back. " +
            "It has to be signed in to the Google account that has YouTube Premium."));

        if (!setup.Installed)
        {
            Step("Install YouTube Music", "It isn’t on this phone.", "Open the Play Store", () => Go(new Intent(
                Intent.ActionView, Android.Net.Uri.Parse("market://details?id=" + YouTubeMusicAccess.Package))));
        }
        else if (setup.Blocked)
        {
            Step("Unblock YouTube Music", "This phone’s rules have it blocked. Approve it in Flyleaf’s admin mode.", null, null);
        }

        if (!setup.SeesPlayback)
        {
            Step("Allow notification access", "It lets Score pause, skip and follow what YouTube Music plays. Score reads no notification.",
                "Open the setting", () => Go(new Intent(Android.Provider.Settings.ActionNotificationListenerSettings)));
        }

        if (!setup.ComesBack)
        {
            Step("Allow display over other apps", "It lets Score come back once a song has started, and start one from behind another app.",
                "Open the setting", () => Go(new Intent(
                    Android.Provider.Settings.ActionManageOverlayPermission, Android.Net.Uri.Parse("package:" + PackageName))));
        }

        if (needsKey)
        {
            Step("Add a YouTube key", KeyRefused
                ? "Google turned the key away. Check that YouTube Data API v3 is turned on for it."
                : "Score finds songs with it. It’s the key Pulp uses for trailers, and the vault didn’t have one.", null, null);
            var field = PaperUi.MonoField(this, "YouTube key");
            field.ContentDescription = "YouTube key";
            field.Text = typed;
            PaperUi.CommitsAsTyped(field, text => typed = text.Trim());
            Add(field);
            if (KeyConsoleLink.For(this, StreamingService.Current.CredentialId) is { } console)
            {
                Add(console);
            }
        }

        var close = PaperUi.QuietButton(this, "Close", Finish);
        var lead = needsKey ? PaperUi.PrimaryButton(this, "Check the key", () => _ = CheckKeyAsync())
            : setup.HasKey ? BuildImport() : null;
        if (setup.Installed && !setup.Blocked)
        {
            BuildShelfTest();
        }

        BinderFrame.SetBar(framed, lead is null ? PaperUi.BottomBar(this, close) : PaperUi.BottomBar(this, close, lead));
    }

    // Bringing the library over: found and counted first, added only when asked. Returns the bar's button, if there is one.
    private Android.Views.View? BuildImport()
    {
        Add(PaperUi.Heading(this, "Bring your library over"));
        var job = YouTubeMusicImportJob.Current;
        if (job.Working.Length > 0)
        {
            Add(PaperUi.StatusLine(this, job.Working));
            return null;
        }

        if (job.Problem.Length > 0)
        {
            Add(PaperUi.ProblemLine(this, job.Problem));
        }

        if (job.Added is { } added)
        {
            Add(PaperUi.StatusLine(this, added.Import.Done()));
            Add(PaperUi.SecondaryButton(this, "Undo", () => YouTubeMusicImportJob.Undo(this)));
            return null;
        }

        if (job.Found is { } found)
        {
            Add(PaperUi.StatusLine(this, found.Found()));
            if (!found.IsEmpty)
            {
                return PaperUi.PrimaryButton(this, "Add to Music", () => YouTubeMusicImportJob.Add(this));
            }
        }

        Add(PaperUi.Secondary(this,
            "Score reads the songs and playlists in your newest Google Takeout export from Drive. It can stay zipped. " +
            "You see the count before anything is added."));
        Add(PaperUi.SecondaryButton(this, "Find my export", () => YouTubeMusicImportJob.Find(this)));
        Add(PaperUi.Secondary(this,
            "No export yet? Make one with the account you use for YouTube Music. Choose music library songs and playlists, " +
            "and send it to Drive. A computer is easiest: takeout.google.com."));
        Add(PaperUi.SecondaryButton(this, "Open Google Takeout", () =>
        {
            if (!ScoreLinks.Open(this, TakeoutPage))
            {
                Say(string.Empty, "Nothing on this phone opened Google Takeout.");
            }
        }));
        return null;
    }

    // Whether the app itself would list the library, which would spare a person the export. It changes nothing.
    private void BuildShelfTest()
    {
        Add(PaperUi.Heading(this, "Test the app’s own library"));
        if (shelfProblem.Length > 0)
        {
            Add(PaperUi.ProblemLine(this, shelfProblem));
        }

        if (shelf.Length > 0)
        {
            Add(PaperUi.StatusLine(this, shelf));
        }

        if (lookingAtShelf)
        {
            return;
        }

        Add(PaperUi.Secondary(this,
            "See whether YouTube Music’s app shows Score your library, as it does a car. If it does, a later Score could bring " +
            "it over with no export. Nothing is added."));
        Add(PaperUi.SecondaryButton(this, "Test the library", () => _ = TestShelfAsync()));
    }

    private async Task TestShelfAsync()
    {
        var action = TapWatch.Action(ScoreKeyActions.YouTubeLibraryTest, TimeSpan.FromMinutes(3));
        (shelf, shelfProblem, lookingAtShelf) = ("Asking YouTube Music’s app…", string.Empty, true);
        Render();
        try
        {
            var (found, why) = await YouTubeMusicShelf.LookAsync(ApplicationContext!);
            (shelf, shelfProblem) = (found?.Words() ?? string.Empty, why);
            action.Succeeded();
        }
        catch (Exception e)
        {
            HeadLog.Quiet("YouTubeMusic", "YOUTUBE LIBRARY TEST failed", e); // not copy: a log line
            action.Failed(e.GetType().Name);
            (shelf, shelfProblem) = (string.Empty, "The test didn’t finish: " + PlainError.Describe(e, "YouTube Music"));
        }

        lookingAtShelf = false;
        Render();
    }

    private void Step(string title, string why, string? act, Action? onAct)
    {
        Add(PaperUi.Heading(this, title));
        Add(PaperUi.Secondary(this, why));
        if (act is not null && onAct is not null)
        {
            Add(PaperUi.SecondaryButton(this, act, onAct));
        }
    }

    private void Add(Android.Views.View view) => body.AddView(view, new LinearLayout.LayoutParams(
        Android.Views.ViewGroup.LayoutParams.MatchParent, Android.Views.ViewGroup.LayoutParams.WrapContent)
    {
        TopMargin = PaperTheme.Dp(this, DesignTokens.Space.X3),
    });

    private void Go(Intent intent)
    {
        try
        {
            StartActivity(intent);
        }
        catch (ActivityNotFoundException)
        {
            Say(string.Empty, "This phone didn’t open that screen.");
        }
    }

    private void Say(string status, string problem = "", bool working = false)
    {
        this.status = status;
        this.problem = problem;
        this.working = working;
        Render();
    }

    private async Task LookInTheVaultAsync()
    {
        if (YouTubeMusicAccess.Key(this) is not null)
        {
            return;
        }

        Say("Looking in the vault for a YouTube key…", working: true);
        try
        {
            await YouTubeMusicAccess.KeyFromVaultAsync(this, CancellationToken.None);
        }
        catch (Exception e)
        {
            HeadLog.Quiet("YouTubeMusic", "YOUTUBE MUSIC the vault wasn’t read", e); // not copy: a log line
        }

        Say(string.Empty);
    }

    private async Task CheckKeyAsync()
    {
        var key = typed.Length > 0 ? typed : YouTubeMusicAccess.Key(this) ?? string.Empty;
        if (key.Length == 0)
        {
            Say(string.Empty, "Paste the key first.");
            return;
        }

        var action = TapWatch.Action(ScoreKeyActions.YouTubeKey, TimeSpan.FromMinutes(2));
        Say("Asking Google…", working: true);
        try
        {
            if (await YouTubeMusicAccess.Catalog(key).CheckAsync(CancellationToken.None) is not true and var answer)
            {
                action.Failed(answer is null ? "not reached" : "refused"); // not copy: a log line
                Say(string.Empty, answer is null
                    ? "Couldn’t reach Google. Check you’re online, then try again."
                    : "Google turned that key away. Check it’s copied whole, and that YouTube Data API v3 is turned on for it.");
                return;
            }

            var kept = await YouTubeMusicAccess.KeepKeyAsync(this, key, CancellationToken.None);
            action.Succeeded();
            typed = string.Empty;
            Say(string.Empty, kept ? string.Empty : "The key works on this phone, but it isn’t in the vault. A reset would need it again.");
        }
        catch (Exception e)
        {
            // Its shape only: a message could quote the key.
            HeadLog.Quiet("YouTubeMusic", "YOUTUBE MUSIC key not kept", e); // not copy: a log line
            action.Failed(e.GetType().Name);
            Say(string.Empty, "Couldn’t keep the key: " + PlainError.Describe(e, "Google"));
        }
    }
}
