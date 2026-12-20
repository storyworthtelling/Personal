using System.Text.RegularExpressions;
using Storyworthtelling.Updates;
using Watch.Domain;

namespace Watch.Tests.Guard;

/// <summary>
/// Plan §4: the watch's frozen surface. Nothing fails at build time if one of these moves, and nothing fails loudly at
/// run time either: the Data Layer delivers only between apps of one package and one signature, a listener hears only
/// the paths it names, the platform remembers a component by its registered name, and a stored preference is found by
/// its key. Move any of them and the phone's update simply never reaches the watch. These tests fail instead.
///
/// <para>The expected values are typed out as literals on purpose: the guard exists to notice a value moving, so it
/// carries its own record of what the value was. Adding a path, a component or a key is a deliberate edit here.</para>
/// </summary>
public class WatchInvariantsTests
{
    private static readonly string[] ExpectedPackages =
    [
        "com.storyworthtelling.focusphone.communication",
        "com.storyworthtelling.focusphone.audio",
        "com.storyworthtelling.constitution",
        "com.storyworthtelling.focusphone.launcher",
        "com.storyworthtelling.watch.point",
    ];

    private static readonly string[] ExpectedDashPaths =
    [
        "/dash/people", "/dash/thread", "/dash/send", "/dash/file", "/dash/delete", "/dash/undo", "/dash/read", "/dash/call-note", "/dash/mail",
        "/dash/photo", "/dash/rolodex", "/dash/arrived", "/dash/dial",
    ];

    private static readonly string[] ExpectedInstallerComponents =
    [
        "com.storyworthtelling.focusphone.launcher.point.UpdateListenerService",
        "com.storyworthtelling.focusphone.launcher.point.InstallStatusReceiver",
        "com.storyworthtelling.focusphone.launcher.point.ReplacedReceiver",
    ];

    private static readonly string[] ExpectedInstallerPermissions =
    [
        "android.permission.REQUEST_INSTALL_PACKAGES",
        "android.permission.UPDATE_PACKAGES_WITHOUT_USER_ACTION",
        "android.permission.POST_NOTIFICATIONS",
    ];

    private static string Installer(params string[] parts) =>
        Path.Combine([WatchFiles.RepoRoot(), "Watch", "Point.Installer", .. parts]);

    private static string Text(string path)
    {
        Assert.True(File.Exists(path), $"{Path.GetRelativePath(WatchFiles.RepoRoot(), path)} isn’t there.");
        return File.ReadAllText(path);
    }

    // A source without its comments.
    private static string Code(string path) => Regex.Replace(Text(path), @"///.*|//.*", string.Empty);

    private static IEnumerable<string> InstallerSources() =>
        Directory.Exists(Installer())
            ? Directory.EnumerateFiles(Installer(), "*.cs", SearchOption.AllDirectories).Where(path => !WatchFiles.IsBuildOutput(path))
            : [];

    // ---- the packages (plan §2.2, PC1) ----

    [Fact]
    public void PackagesAreFrozen()
    {
        Assert.Equal("com.storyworthtelling.focusphone.communication", WatchIdentity.DashPackage);
        Assert.Equal("com.storyworthtelling.focusphone.audio", WatchIdentity.WavePackage);
        Assert.Equal("com.storyworthtelling.constitution", WatchIdentity.BeatPackage);
        Assert.Equal("com.storyworthtelling.focusphone.launcher", WatchIdentity.InstallerPackage);
        Assert.Equal("com.storyworthtelling.watch.point", WatchIdentity.FacePackage);
        Assert.Equal(ExpectedPackages, WatchIdentity.Packages);
    }

    [Fact]
    public void EveryPackageIsTheSuites()
    {
        Assert.NotEmpty(WatchIdentity.Packages);
        Assert.All(WatchIdentity.Packages, package => Assert.True(SuiteApps.IsOwnApp(package), package));
    }

    [Fact]
    public void TheInstallerIsFlyleafsPackage()
    {
        // PC8: the Data Layer needs Flyleaf's package at both ends.
        var project = Text(Installer("Point.Installer.csproj"));
        Assert.Contains($"<ApplicationId>{WatchIdentity.InstallerPackage}</ApplicationId>", project, StringComparison.Ordinal);

        var manifest = Text(Installer("Properties", "AndroidManifest.xml"));
        Assert.Matches($"<manifest\\b[^>]*\\spackage=\"{Regex.Escape(WatchIdentity.InstallerPackage)}\"", manifest);
    }

    [Fact]
    public void TheFaceHasItsOwnPackage()
    {
        var manifest = Text(Path.Combine(WatchFiles.RepoRoot(), "Watch", "Point.Face", "AndroidManifest.xml"));

        Assert.Matches($"<manifest\\b[^>]*\\spackage=\"{Regex.Escape(WatchIdentity.FacePackage)}\"", manifest);
    }

    // ---- the Data Layer (plan §2.5) ----

    [Fact]
    public void PathsAreFrozen()
    {
        Assert.Equal("/update/apk", WatchIdentity.UpdateApkPath);
        Assert.Equal("/update/installed", WatchIdentity.UpdateInstalledPath);
    }

    [Fact]
    public void DashPathsAreFrozen()
    {
        // Post's listener and Dash's will each hear only the paths they name (P14 W-4.1.1).
        Assert.Equal("/dash/people", WatchIdentity.DashPeoplePath);
        Assert.Equal("/dash/thread", WatchIdentity.DashThreadPath);
        Assert.Equal("/dash/send", WatchIdentity.DashSendPath);
        Assert.Equal("/dash/file", WatchIdentity.DashFilePath);
        Assert.Equal("/dash/delete", WatchIdentity.DashDeletePath);
        Assert.Equal("/dash/undo", WatchIdentity.DashUndoPath);
        Assert.Equal("/dash/read", WatchIdentity.DashReadPath);
        Assert.Equal("/dash/call-note", WatchIdentity.DashCallNotePath);
        Assert.Equal("/dash/mail", WatchIdentity.DashMailPath);
        // B5: one photo of a conversation, asked by its id and answered shrunk to fit (W-5.1.3).
        Assert.Equal("/dash/photo", WatchIdentity.DashPhotoPath);
        // B6: the phone's whole Rolodex, a page at a time, names and ids only (W-5.1.2).
        Assert.Equal("/dash/rolodex", WatchIdentity.DashRolodexPath);
        // B8: a text arrived, told to the wrist so it can buzz (WD §7, A12).
        Assert.Equal("/dash/arrived", WatchIdentity.DashArrivedPath);
        // Release 2: a call back's number, asked by correspondence; and the wrist's log, kept out of DashPaths.
        Assert.Equal("/dash/dial", WatchIdentity.DashDialPath);
        Assert.Equal("/dash/log", WatchIdentity.DashLogPath);
        Assert.DoesNotContain(WatchIdentity.DashLogPath, WatchIdentity.DashPaths);
        Assert.Equal(ExpectedDashPaths, WatchIdentity.DashPaths);
    }

    [Fact]
    public void EveryDashPathIsItsOwn()
    {
        Assert.Equal(WatchIdentity.DashPaths.Count, WatchIdentity.DashPaths.Distinct(StringComparer.Ordinal).Count());
        Assert.All(WatchIdentity.DashPaths, path => Assert.StartsWith("/dash/", path, StringComparison.Ordinal));
        Assert.DoesNotContain(WatchIdentity.DashPaths, path => path == WatchIdentity.UpdateApkPath || path == WatchIdentity.UpdateInstalledPath);
    }

    [Fact]
    public void KeysPathIsFrozen()
    {
        // The handed-over token's one path (P14 W-4.1.2): a phone app and its watch app each hear it by this name.
        Assert.Equal("/keys/google", WatchIdentity.GoogleKeysPath);
        Assert.DoesNotContain(WatchIdentity.GoogleKeysPath, WatchIdentity.DashPaths);
        Assert.NotEqual(WatchIdentity.UpdateApkPath, WatchIdentity.GoogleKeysPath);
        Assert.NotEqual(WatchIdentity.UpdateInstalledPath, WatchIdentity.GoogleKeysPath);
    }

    [Fact]
    public void TheCapabilityIsFrozen()
    {
        Assert.Equal("point-installer", WatchIdentity.InstallerCapability);
    }

    [Fact]
    public void PostsHalfIsFrozen()
    {
        // Post's listener for Dash (P14 B2): Play services delivers to it by its registered name, Dash finds the phone by
        // the capability, and the book of the wrist's acts is kept on the phone under these names.
        Assert.Equal("com.storyworthtelling.focusphone.communication.DashListener", WatchIdentity.DashListenerName);
        Assert.StartsWith(WatchIdentity.DashPackage + ".", WatchIdentity.DashListenerName, StringComparison.Ordinal);
        Assert.Equal("post-relay", WatchIdentity.PostCapability);
        Assert.NotEqual(WatchIdentity.InstallerCapability, WatchIdentity.PostCapability);
        Assert.Equal("dashRelay", WatchIdentity.DashPreferences);
        Assert.Equal("acts", WatchIdentity.DashActsKey);
    }

    private static readonly string[] ExpectedDashComponents =
    [
        "com.storyworthtelling.focusphone.communication.dash.PeopleActivity",
        "com.storyworthtelling.focusphone.communication.dash.ConversationActivity",
        "com.storyworthtelling.focusphone.communication.dash.ReplyActivity",
        "com.storyworthtelling.focusphone.communication.dash.ActActivity",
        "com.storyworthtelling.focusphone.communication.dash.RolodexActivity",
        "com.storyworthtelling.focusphone.communication.dash.AfterCallActivity",
        "com.storyworthtelling.focusphone.communication.dash.MailActivity",
        "com.storyworthtelling.focusphone.communication.dash.PhotoActivity",
        "com.storyworthtelling.focusphone.communication.dash.DialActivity",
    ];

    [Fact]
    public void DashsNamesAreFrozen()
    {
        // Dash on the watch (P14 B4): the launcher, and later the People waiting tile (W-5.1.7), open a screen by its
        // registered name, so a moved class opens nothing.
        Assert.Equal("com.storyworthtelling.focusphone.communication.dash.PeopleActivity", WatchIdentity.DashPeopleActivityName);
        Assert.Equal("com.storyworthtelling.focusphone.communication.dash.ConversationActivity", WatchIdentity.DashConversationActivityName);
        Assert.Equal("com.storyworthtelling.focusphone.communication.dash.ReplyActivity", WatchIdentity.DashReplyActivityName);
        // B5: filing or deleting a correspondence, and its Undo ring (W-5.1.4).
        Assert.Equal("com.storyworthtelling.focusphone.communication.dash.ActActivity", WatchIdentity.DashActActivityName);
        // B6: a new text, from the Rolodex (W-5.1.2).
        Assert.Equal("com.storyworthtelling.focusphone.communication.dash.RolodexActivity", WatchIdentity.DashRolodexActivityName);
        // B7: the call note after a system call (W-5.1.5), its ear for the call's end, and the mail lines (W-5.1.6).
        Assert.Equal("com.storyworthtelling.focusphone.communication.dash.AfterCallActivity", WatchIdentity.DashAfterCallActivityName);
        Assert.Equal("com.storyworthtelling.focusphone.communication.dash.MailActivity", WatchIdentity.DashMailActivityName);
        Assert.Equal("com.storyworthtelling.focusphone.communication.dash.CallEndReceiver", WatchIdentity.DashCallReceiverName);
        Assert.DoesNotContain(WatchIdentity.DashCallReceiverName, WatchIdentity.DashComponents);
        Assert.Equal(ExpectedDashComponents, WatchIdentity.DashComponents);
        Assert.All(WatchIdentity.DashComponents, name => Assert.StartsWith(WatchIdentity.DashPackage + ".dash.", name, StringComparison.Ordinal));
        Assert.DoesNotContain(WatchIdentity.DashListenerName, WatchIdentity.DashComponents);
    }

    [Fact]
    public void DashsServicesAreFrozen()
    {
        // B8: the ear for a text arriving, the People waiting tile (W-5.1.7) and the call screening (W-5.1.9), each bound by
        // the platform or Play services by its registered name, and the capability Post finds the wrist by. None is a screen.
        Assert.Equal("com.storyworthtelling.focusphone.communication.dash.ArrivalListener", WatchIdentity.DashArrivalListenerName);
        Assert.Equal("com.storyworthtelling.focusphone.communication.dash.PeopleTileService", WatchIdentity.DashTileName);
        Assert.Equal("com.storyworthtelling.focusphone.communication.dash.CallScreen", WatchIdentity.DashCallScreenName);
        Assert.Equal("dash-wrist", WatchIdentity.DashCapability);
        Assert.NotEqual(WatchIdentity.PostCapability, WatchIdentity.DashCapability);
        Assert.NotEqual(WatchIdentity.InstallerCapability, WatchIdentity.DashCapability);
        // What the call screening keeps across a restart, and the keystore key that seals it: renamed, it starts afresh.
        Assert.Equal("dash-callers", WatchIdentity.DashCallersPreferences);
        Assert.Equal("heard", WatchIdentity.DashCallersKey);
        Assert.Equal("dash-caller-seal", WatchIdentity.DashCallerSealAlias);
        foreach (var name in new[] { WatchIdentity.DashArrivalListenerName, WatchIdentity.DashTileName, WatchIdentity.DashCallScreenName })
        {
            Assert.DoesNotContain(name, WatchIdentity.DashComponents);
            Assert.StartsWith(WatchIdentity.DashPackage + ".dash.", name, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheInstallerAdvertisesItsCapability()
    {
        var wear = Text(Installer("Resources", "values", "wear.xml"));

        Assert.Matches(@"<string-array\s+name=""android_wear_capabilities""", wear);
        Assert.Contains($"<item>{WatchIdentity.InstallerCapability}</item>", wear, StringComparison.Ordinal);
    }

    [Fact]
    public void TheListenerHearsBothPaths()
    {
        var listener = InstallerSources().Select(File.ReadAllText).SingleOrDefault(source => source.Contains("class UpdateListenerService", StringComparison.Ordinal));
        Assert.True(listener is not null, "The installer has no UpdateListenerService.");

        Assert.Contains("DataPathPrefix = WatchIdentity.UpdateApkPath", listener, StringComparison.Ordinal);
        Assert.Contains("DataPath = WatchIdentity.UpdateInstalledPath", listener, StringComparison.Ordinal);
    }

    // ---- the installer's registered names, and what it keeps ----

    [Fact]
    public void ComponentsAreFrozen()
    {
        Assert.Equal("com.storyworthtelling.focusphone.launcher.point.UpdateListenerService", WatchIdentity.UpdateListenerName);
        Assert.Equal("com.storyworthtelling.focusphone.launcher.point.InstallStatusReceiver", WatchIdentity.InstallStatusReceiverName);
        Assert.Equal("com.storyworthtelling.focusphone.launcher.point.ReplacedReceiver", WatchIdentity.ReplacedReceiverName);
        Assert.Equal(ExpectedInstallerComponents, WatchIdentity.InstallerComponents);
    }

    [Theory]
    [InlineData("UpdateListenerName")]
    [InlineData("InstallStatusReceiverName")]
    [InlineData("ReplacedReceiverName")]
    public void EachComponentIsRegisteredByItsName(string constant)
    {
        var registered = InstallerSources().Count(path => File.ReadAllText(path).Contains($"Name = WatchIdentity.{constant}", StringComparison.Ordinal));

        Assert.Equal(1, registered);
    }

    [Fact]
    public void StoredNamesAreFrozen()
    {
        Assert.Equal("point-installer", WatchIdentity.InstallerPreferences);
        Assert.Equal("results", WatchIdentity.ResultsKey);
        Assert.Equal("point-install", WatchIdentity.InstallChannel);
        Assert.Equal("sessions", WatchIdentity.SessionsKey);
    }

    [Fact]
    public void StatusExtrasAreFrozen()
    {
        // A session's status intent is made by one installer and can be read by the next (its own update), so its extras
        // are wire names (release A fix round, finding 5).
        Assert.Equal("package", WatchIdentity.StatusPackageExtra);
        Assert.Equal("versionCode", WatchIdentity.StatusVersionCodeExtra);
        Assert.Equal("action", WatchIdentity.StatusActionExtra);
        Assert.Equal("silence", WatchIdentity.StatusSilenceExtra);
        Assert.Equal("session", WatchIdentity.StatusSessionExtra);
    }

    [Fact]
    public void EachStatusIsJudgedByItsSession()
    {
        var receiver = Code(Installer("InstallStatusReceiver.cs"));
        var installer = Code(Installer("WatchInstaller.cs"));

        // The status intent carries its session and the action's frozen word, never an enum's name.
        Assert.Contains("WatchIdentity.StatusSessionExtra", receiver, StringComparison.Ordinal);
        Assert.Contains("WatchUpdateActions.Word(decision.Action)", receiver, StringComparison.Ordinal);
        Assert.Contains("WatchUpdateActions.FromWord(", receiver, StringComparison.Ordinal);
        Assert.DoesNotContain("Action.ToString()", receiver, StringComparison.Ordinal);
        Assert.DoesNotContain("Enum.TryParse", receiver, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"const string \w+Extra = """, receiver);
        Assert.Contains("InstallSessions.Judge(", receiver, StringComparison.Ordinal);

        // A session is recorded as abandoned before it is abandoned, and as begun before it is committed, so its status
        // always finds it.
        var abandoning = installer.IndexOf("SessionStore.Abandoning(", StringComparison.Ordinal);
        var abandon = installer.IndexOf("AbandonSession(", StringComparison.Ordinal);
        Assert.True(abandoning >= 0 && abandon > abandoning, "The installer abandons a session it hasn't recorded as abandoned.");
        var began = installer.IndexOf("SessionStore.Began(", StringComparison.Ordinal);
        var commit = installer.IndexOf(".Commit(", StringComparison.Ordinal);
        Assert.True(began >= 0 && commit > began, "The installer commits a session it hasn't recorded as begun.");

        // The store keeps the record with the domain's own rules, under the results' preferences file.
        var store = Code(Installer("Outcomes.cs"));
        Assert.Contains("InstallSessions.Abandoning(", store, StringComparison.Ordinal);
        Assert.Contains("InstallSessions.Began(", store, StringComparison.Ordinal);
        Assert.Contains("WatchIdentity.SessionsKey", store, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryWatchAppCarries32BitArm()
    {
        // .NET for Android builds 64-bit ARM and x64 unless told otherwise, and a watch whose system runs 32-bit userspace
        // will not install an APK with no armeabi-v7a code (release A fix round, finding 2). A library's code goes into the
        // app's APK, so the apps are what say it.
        var apps = Directory.EnumerateFiles(Path.Combine(WatchFiles.RepoRoot(), "Watch"), "*.csproj", SearchOption.AllDirectories)
            .Where(path => !WatchFiles.IsBuildOutput(path) && File.ReadAllText(path).Contains("<ApplicationId>", StringComparison.Ordinal))
            .ToList();
        Assert.NotEmpty(apps);

        foreach (var app in apps)
        {
            var identifiers = Regex.Match(File.ReadAllText(app), @"<RuntimeIdentifiers>([^<]*)</RuntimeIdentifiers>");
            var named = identifiers.Success ? identifiers.Groups[1].Value.Split(';', StringSplitOptions.TrimEntries) : [];
            Assert.True(named.Contains("android-arm") && named.Contains("android-arm64"),
                $"{Path.GetRelativePath(WatchFiles.RepoRoot(), app)} doesn't build for android-arm and android-arm64.");
        }
    }

    [Fact]
    public void TheWatchWorkflowRunsWhenAnythingTheWatchTestsReadChanges()
    {
        // Every path outside Watch/ that a watch test names from the repository's root must wake build-watch.yml, or a
        // change there alone (Flyleaf's half of the update channel, say) runs none of the guards that read it (release A
        // fix round, finding 6).
        var workflow = Text(Path.Combine(WatchFiles.RepoRoot(), ".github", "workflows", "build-watch.yml"));
        var filters = Regex.Matches(workflow, @"(?m)^\s+- '([^'!][^']*)'\s*$").Select(match => match.Groups[1].Value).ToList();
        var tests = Directory.EnumerateFiles(Path.Combine(WatchFiles.RepoRoot(), "Watch", "Watch.Tests"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !WatchFiles.IsBuildOutput(path));

        var read = tests
            .SelectMany(path => Regex.Matches(File.ReadAllText(path), @"RepoRoot\(\)\s*,\s*(""[^""]+""(?:\s*,\s*""[^""]+"")*)"))
            .Select(match => string.Join('/', Regex.Matches(match.Groups[1].Value, @"""([^""]+)""").Select(part => part.Groups[1].Value)))
            .Where(path => !path.StartsWith("Watch/", StringComparison.Ordinal) && path != "Watch")
            .Distinct(StringComparer.Ordinal)
            .ToList();
        Assert.Contains("FocusPhone/Flyleaf.Android", read);

        var missed = read
            .Where(path => !filters.Any(filter => filter == path
                || (filter.EndsWith("/**", StringComparison.Ordinal) && (path + "/").StartsWith(filter[..^2], StringComparison.Ordinal))))
            .ToList();
        Assert.True(missed.Count == 0, "build-watch.yml doesn't run when these change, though the watch tests read them:\n" + string.Join("\n", missed));
    }

    [Fact]
    public void TheIdentityIsLiterals()
    {
        var identity = Text(Path.Combine(WatchFiles.RepoRoot(), "Watch", "Watch.Domain", "WatchIdentity.cs"));
        var code = Regex.Replace(identity, @"///.*|//.*", string.Empty);

        Assert.DoesNotContain("nameof(", code, StringComparison.Ordinal);
        Assert.All(Regex.Matches(code, @"public const string (\w+) = ([^;]+);").Select(match => match.Groups[2].Value.Trim()),
            value => Assert.Matches(@"^""[^""]*""$", value));
    }

    [Fact]
    public void TheIdsAreNotCopiedIntoTheInstaller()
    {
        Assert.NotEmpty(InstallerSources());
        var copied = InstallerSources()
            .Where(path => Regex.IsMatch(File.ReadAllText(path), @"""(com\.storyworthtelling\.[\w.]+|/update/[\w/]*)"""))
            .Select(path => Path.GetRelativePath(WatchFiles.RepoRoot(), path))
            .ToList();

        Assert.True(copied.Count == 0, "Use WatchIdentity rather than a copy:\n" + string.Join("\n", copied));
    }

    // ---- Dash on the watch (P14 B4): Post's package, so the Data Layer joins the two by package and signature ----

    private static string Dash(params string[] parts) =>
        Path.Combine([WatchFiles.RepoRoot(), "Watch", "Dash.Wear", .. parts]);

    private static IEnumerable<string> DashSources() =>
        Directory.Exists(Dash())
            ? Directory.EnumerateFiles(Dash(), "*.cs", SearchOption.AllDirectories).Where(path => !WatchFiles.IsBuildOutput(path))
            : [];

    // Every Dash source, without its comments, as one text.
    private static string DashCode()
    {
        var sources = DashSources().ToList();
        Assert.True(sources.Count > 0, "Watch/Dash.Wear has no sources.");
        return string.Join("\n", sources.Select(Code));
    }

    [Fact]
    public void DashIsPostsPackage()
    {
        // PC1: the Data Layer delivers only between apps of one package and one signature.
        var project = Text(Dash("Dash.Wear.csproj"));
        Assert.Contains($"<ApplicationId>{WatchIdentity.DashPackage}</ApplicationId>", project, StringComparison.Ordinal);

        var manifest = Text(Dash("Properties", "AndroidManifest.xml"));
        Assert.Matches($"<manifest\\b[^>]*\\spackage=\"{Regex.Escape(WatchIdentity.DashPackage)}\"", manifest);
    }

    [Fact]
    public void DashIsAWatchApp()
    {
        var manifest = Text(Dash("Properties", "AndroidManifest.xml"));

        Assert.Matches(@"<uses-feature\s+android:name=""android\.hardware\.type\.watch""", manifest);
        // Not standalone: it is nothing without Post on the phone (A67).
        Assert.Matches(@"<meta-data\s+android:name=""com\.google\.android\.wearable\.standalone""\s+android:value=""false""", manifest);
    }

    [Fact]
    public void DashAsksOnlyToHearACallEndToBuzzAndToNotify()
    {
        // The Data Layer needs none, and the system's own dictation and keyboard ask for what they need themselves. B7's:
        // the platform tells an app the watch's call state went idle only if it holds READ_PHONE_STATE. B8's: the wrist's
        // two short taps for a text need VIBRATE, a permission granted at install. Phase 2's: Dash's own notice for a text
        // needs POST_NOTIFICATIONS, asked as People waiting opens. Release 2's: a call back is placed by the watch, so
        // CALL_PHONE, asked on the first Call tap. The call screening role is a role, not a permission.
        // Nothing that reads a number (the call log, the phone's own number, the contacts).
        var manifest = Text(Dash("Properties", "AndroidManifest.xml"));
        var attributes = DashSources().Count(path => Regex.IsMatch(File.ReadAllText(path), @"\[assembly:\s*UsesPermission"));
        var asked = Regex.Matches(manifest, @"<uses-permission\s+android:name=""(?<name>[^""]+)""").Select(match => match.Groups["name"].Value);

        Assert.Equal(["android.permission.READ_PHONE_STATE", "android.permission.VIBRATE", "android.permission.POST_NOTIFICATIONS", "android.permission.CALL_PHONE"], asked);
        Assert.Equal(0, attributes);
    }

    [Fact]
    public void DashHearsACallEndAndNothingElse()
    {
        // W-5.1.5 (A13): the watch's own Phone app carries the call; Dash's receiver hears its state and keeps the end, and
        // does no work of its own: it asks nothing, tells nothing and opens nothing (Android refuses a screen from the
        // background), so the offer waits for Dash to be opened.
        var receiver = Code(Dash("CallEndReceiver.cs"));

        Assert.Contains("[BroadcastReceiver(Name = WatchIdentity.DashCallReceiverName, Exported = true)]", receiver, StringComparison.Ordinal);
        Assert.Contains("TelephonyManager.ActionPhoneStateChanged", receiver, StringComparison.Ordinal);
        Assert.Contains("TelephonyManager.ExtraState", receiver, StringComparison.Ordinal);
        Assert.Contains("AfterCallStore.Heard(", receiver, StringComparison.Ordinal);
        foreach (var work in new[] { "AskAsync", "TellAsync", "StartActivity", "GoAsync", "Task.Run" })
        {
            Assert.DoesNotContain(work, receiver, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheWatchReadsNoNumberOfItsOwn()
    {
        // The watch must never log or show a raw number it didn't get from Post, and Post sends none: so the wrist reads
        // none from the call state's extras, the call log, the phone's own line or the contacts. The one number the platform
        // hands it is an unknown caller's, to the call screening (B8, W-5.1.9), which turns it at once into a keyed digest
        // with a secret that never leaves memory, and keeps, logs and shows nothing else of it.
        var code = DashCode();
        foreach (var reading in new[] { "ExtraIncomingNumber", "CallLog", "Line1Number", "ReadCallLog", "PhoneNumberUtils", "incoming_number", "ContactsContract" })
        {
            Assert.DoesNotContain(reading, code, StringComparison.Ordinal);
        }

        var screen = Code(Dash("CallScreen.cs"));
        var elsewhere = DashSources().Where(path => Path.GetFileName(path) != "CallScreen.cs").Select(Code);
        Assert.DoesNotContain(elsewhere, source => source.Contains("GetHandle(", StringComparison.Ordinal));
        Assert.Single(Regex.Matches(screen, @"GetHandle\("));
        Assert.Contains("CallerKey.Of(details.GetHandle()?.SchemeSpecificPart, CallerSeal.Digest)", screen, StringComparison.Ordinal);
        var seal = Code(Dash("CallerSeal.cs"));
        foreach (var keystore in new[] { "\"AndroidKeyStore\"", "KeyProperties.KeyAlgorithmHmacSha256", "KeyStorePurpose.Sign", "WatchIdentity.DashCallerSealAlias", "Mac.GetInstance(" })
        {
            Assert.Contains(keystore, seal, StringComparison.Ordinal);
        }
        Assert.DoesNotContain("GetEncoded", seal, StringComparison.Ordinal);
    }

    [Fact]
    public void DashOffersTheNoteAfterACall()
    {
        // W-5.1.5 (mock: After the call): People waiting asks once for READ_PHONE_STATE, and on coming back after a call
        // asks Post which call it was, on the pool, and opens After the call once, for a call Post named.
        var people = Code(Dash("PeopleActivity.cs"));
        var after = Code(Dash("AfterCallActivity.cs"));

        foreach (var call in new[] { "AfterCallStore.Due(", "CallCarrier.AskAsync(", "AfterCallActivity.For(", "AfterCallStore.Settle(", "RequestPermissions(", "Manifest.Permission.ReadPhoneState" })
        {
            Assert.Contains(call, people, StringComparison.Ordinal);
        }
        Assert.Contains("new DashCallAsk(end.Ended) { Began = end.Began }", Code(Dash("CallCarrier.cs")), StringComparison.Ordinal);
        foreach (var call in new[]
        {
            "DashWords.AddANote", "DashWords.NotNow", "DashWords.CallWith(", "DashWords.CallLine(", "AfterCall.LengthOf(", "WhenWords.Relative(",
            "DashWords.NoteOnThisCall", "DashWords.Keep", "DashWords.Keeping", "CallNoteAttempt.Keep(", "SystemInput.Dictation(this, DashWords.NoteOnThisCall)",
            "SystemInput.Keyboard(this, DashWords.NoteOnThisCall)", "Task.Run(() => PostLink.Shared.TellAsync(", "DashLayout.AfterCallTitleCentre",
            "DashLayout.AfterCallLineCentre", "DashLayout.AfterCallPillCentre", "DashLayout.AfterCallPillWidth", "DashLayout.AfterCallChoiceCentre",
        })
        {
            Assert.Contains(call, after, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void DashShowsMailAsTheMockupDrawsIt()
    {
        // W-5.1.6 (mock: Mail): asked of Post each time the screen comes back, drawn as subject over who and when, newest
        // first, at the mockup's places.
        var mail = Code(Dash("MailActivity.cs"));
        var row = Code(Dash("MailRowView.cs"));

        foreach (var call in new[] { "new DashMailAsk()", "MailLines.Rows(", "DashWords.Mail", "DashWords.FindingMail", "DashWords.NoMail", "DashLayout.TitleCentre", "DashLayout.MailFirst", "DashLayout.MailPitch" })
        {
            Assert.Contains(call, mail, StringComparison.Ordinal);
        }
        foreach (var call in new[] { "DashLayout.MailWidth", "DashLayout.MailSubjectRise", "DashLayout.MailSenderDrop", "DashWords.MailLine(", "DashWords.Caption(" })
        {
            Assert.Contains(call, row, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void MailIsSilentAndUnmarked()
    {
        // A11: never a buzz; WD §1 and the owner's ruling: no unread mark. The one buzz is a text's (B8), and the one
        // notification is a text's own notice (Phase 2, release 1: ArrivalNotices, posted only from the text's ear); a mail
        // line draws no mark in Dash's colour and is only read, never opened.
        var code = DashCode();
        // A channel that turns vibration off is no buzz; only the vibrator itself is.
        foreach (var buzz in new[] { "Vibrator", "VibrationEffect", "Vibrate(", "HapticFeedback" })
        {
            Assert.DoesNotContain(buzz, code, StringComparison.Ordinal);
        }
        var notifying = DashSources()
            .Where(path => Regex.IsMatch(Code(path), @"Notification\.Builder|NotificationCompat|new NotificationChannel|\.Notify\("))
            .Select(Path.GetFileName)
            .ToList();
        Assert.Equal(["ArrivalNotices.cs"], notifying);
        var showing = DashSources().Where(path => Code(path).Contains("ArrivalNotices.Show(", StringComparison.Ordinal)).Select(Path.GetFileName).ToList();
        Assert.Equal(["ArrivalListener.cs"], showing);
        foreach (var mail in new[] { "MailActivity.cs", "MailRowView.cs" })
        {
            Assert.DoesNotContain("WatchBuzz", Code(Dash(mail)), StringComparison.Ordinal);
        }

        var row = Code(Dash("MailRowView.cs"));
        foreach (var mark in new[] { "WatchApp.Dash", "DrawRect(", "DrawRoundRect(", "Clickable = true" })
        {
            Assert.DoesNotContain(mark, row, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void PeopleWaitingShowsMailWhereTheMockupDrawsIt()
    {
        // mock: People waiting draws Mail at its foot; New text (B6), which no mockup draws, follows under it.
        var people = Code(Dash("PeopleActivity.cs"));
        var mail = people.IndexOf("Screens.Choice(this, DashWords.Mail)", StringComparison.Ordinal);
        var newText = people.IndexOf("Screens.Choice(this, DashWords.NewText)", StringComparison.Ordinal);

        Assert.True(mail >= 0 && newText > mail, "Mail is not drawn above New text at People waiting’s foot.");
        Assert.Contains("MailActivity.For(", people, StringComparison.Ordinal);
    }

    [Fact]
    public void DashCanSeeTheSystemsInput()
    {
        // Android 11+ resolves another app's activity only for an intent the app names (W-5.1.2).
        var manifest = Text(Dash("Properties", "AndroidManifest.xml"));

        Assert.Matches(@"<intent>\s*<action\s+android:name=""android\.speech\.action\.RECOGNIZE_SPEECH""\s*/>\s*</intent>", manifest);
        Assert.Matches(@"<intent>\s*<action\s+android:name=""android\.support\.wearable\.input\.action\.REMOTE_INPUT""\s*/>\s*</intent>", manifest);
    }

    [Theory]
    [InlineData("DashPeopleActivityName")]
    [InlineData("DashConversationActivityName")]
    [InlineData("DashReplyActivityName")]
    [InlineData("DashActActivityName")]
    [InlineData("DashRolodexActivityName")]
    [InlineData("DashAfterCallActivityName")]
    [InlineData("DashMailActivityName")]
    [InlineData("DashCallReceiverName")]
    [InlineData("DashArrivalListenerName")]
    [InlineData("DashTileName")]
    [InlineData("DashCallScreenName")]
    public void EachDashScreenIsRegisteredByItsName(string constant)
    {
        var registered = DashSources().Count(path => File.ReadAllText(path).Contains($"Name = WatchIdentity.{constant}", StringComparison.Ordinal));

        Assert.Equal(1, registered);
    }

    [Fact]
    public void PeopleWaitingIsTheOneWayIn()
    {
        // A14: Dash opens on People waiting, and it is the app's one launcher entry.
        var launchers = DashSources().Select(File.ReadAllText).Where(source => source.Contains("MainLauncher = true", StringComparison.Ordinal)).ToList();

        var people = Assert.Single(launchers);
        Assert.Contains("Name = WatchIdentity.DashPeopleActivityName", people, StringComparison.Ordinal);
    }

    [Fact]
    public void DashFindsThePhoneByItsCapability()
    {
        var code = DashCode();

        Assert.Contains("WatchIdentity.PostCapability", code, StringComparison.Ordinal);
        Assert.Contains("CapabilityClient.FilterReachable", code, StringComparison.Ordinal);
        Assert.Contains("RelayNodes.Choose(", code, StringComparison.Ordinal);
    }

    [Fact]
    public void DashReadsTheSameCodec()
    {
        // One message layout for both ends: Dash references Watch.Domain, as Post does, rather than a copy of it.
        var project = Text(Dash("Dash.Wear.csproj"));
        var code = DashCode();

        Assert.Contains(@"..\Watch.Domain\Watch.Domain.csproj", project, StringComparison.Ordinal);
        Assert.Contains(@"..\Watch.Ui.Wear\Watch.Ui.Wear.csproj", project, StringComparison.Ordinal);
        Assert.Contains("<PackageReference Include=\"Xamarin.GooglePlayServices.Wearable\" />", project, StringComparison.Ordinal);
        Assert.Contains("DashCodec.Decode(", code, StringComparison.Ordinal);
        Assert.Contains("DashCodec.Encode(", code, StringComparison.Ordinal);
        Assert.DoesNotContain("JsonSerializer", code, StringComparison.Ordinal);
        Assert.DoesNotContain("Utf8JsonWriter", code, StringComparison.Ordinal);
    }

    [Fact]
    public void DashHearsOnlyItsOwnPaths()
    {
        // Post answers on the path it was asked on (B2); anything else reaching the wrist's ear is left alone. Two ears:
        // the live one while an ask waits (PostLink), and the one Play services wakes for a text arriving (B8).
        var ears = DashSources().Select(path => (Name: Path.GetFileName(path), Code: Code(path)))
            .Where(source => source.Code.Contains("DashCodec.Decode(", StringComparison.Ordinal)).ToList();
        Assert.Equal(["ArrivalListener.cs", "PostLink.cs"], ears.Select(ear => ear.Name).Order(StringComparer.Ordinal));

        foreach (var (name, ear) in ears)
        {
            var check = name == "PostLink.cs"
                ? ear.IndexOf("WatchIdentity.DashPaths.Contains(", StringComparison.Ordinal)
                : ear.IndexOf("WatchIdentity.DashArrivedPath", StringComparison.Ordinal);
            var decode = ear.IndexOf("DashCodec.Decode(", StringComparison.Ordinal);
            Assert.True(check >= 0 && decode > check, $"{name} decodes a message before checking the path it came on.");
            Assert.Contains("DashLogLines.Receipt(", ear, StringComparison.Ordinal);
            Assert.Contains("DashEnd.Dash", ear, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void DashMatchesEachAnswerToItsAsk()
    {
        var link = Assert.Single(DashSources().Select(Code), source => source.Contains("SendMessageAsync(", StringComparison.Ordinal));

        Assert.Contains("DashExchange.Awaits(", link, StringComparison.Ordinal);
        Assert.Contains("DashExchange.Answers(", link, StringComparison.Ordinal);
        Assert.Contains("DashExchange.WaitFor(", link, StringComparison.Ordinal);
        // An ask is waited for before it is sent, so an answer that comes back at once still finds it.
        var waiting = link.IndexOf("DashExchange.Awaits(", StringComparison.Ordinal);
        var sending = link.IndexOf("SendMessageAsync(", StringComparison.Ordinal);
        Assert.True(waiting >= 0 && sending > waiting, "Dash sends an ask before it waits for the answer.");
        // And its ear is in place, waited for within a bound, before the ask goes.
        Assert.Contains("AddListenerAsync(", link, StringComparison.Ordinal);
        Assert.Contains("BoundedAsync(registering, DashWaits.Find)", link, StringComparison.Ordinal);
    }

    [Fact]
    public void PeopleWaitingDrawsNoUnreadMark()
    {
        // Owner's ruling (27 Nov 2026): WD §1's "no unread marks" wins over the mockup's rule down a row's edge. A row
        // draws nothing in Dash's colour, and the layout places no rule.
        Assert.DoesNotContain(typeof(Watch.Domain.Dash.DashLayout).GetFields(), field => field.Name.Contains("Unread", StringComparison.Ordinal));

        var row = Code(Dash("PersonRowView.cs"));
        Assert.DoesNotContain("WatchApp.Dash", row, StringComparison.Ordinal);
        Assert.DoesNotContain("DrawRect(", row, StringComparison.Ordinal);
    }

    [Fact]
    public void TheMockupDrawsNoUnreadMark()
    {
        // The mockups are the specification, so the ruling is drawn there too: People waiting's row has no rule.
        var mockup = Text(Path.Combine(WatchFiles.RepoRoot(), "Watch", "design", "screens-r1.html"));
        var row = Regex.Match(mockup, @"function row\([^)]*\)\s*\{(?<body>[\s\S]*?)\n\}");

        Assert.True(row.Success, "The mockup has no row.");
        Assert.DoesNotContain("fillRect(", row.Groups["body"].Value, StringComparison.Ordinal);
        Assert.DoesNotContain("marks the unread", mockup, StringComparison.Ordinal);
    }

    [Fact]
    public void TheIdsAreNotCopiedIntoDash()
    {
        var copied = DashSources()
            .Where(path => Regex.IsMatch(File.ReadAllText(path), @"""(com\.storyworthtelling\.[\w.]+|/dash/[\w/-]*|post-relay)"""))
            .Select(path => Path.GetRelativePath(WatchFiles.RepoRoot(), path))
            .ToList();

        Assert.NotEmpty(DashSources());
        Assert.True(copied.Count == 0, "Use WatchIdentity rather than a copy:\n" + string.Join("\n", copied));
    }

    [Fact]
    public void EveryDashDataLayerWaitIsBounded()
    {
        // A Data Layer call that never answers must not hold a screen for good (as release A learned on the phone).
        string[] calls = ["GetCapabilityAsync(", "SendMessageAsync("];
        var lines = DashSources().SelectMany(path => Code(path).Split('\n').Select((line, index) => (Path: Path.GetFileName(path), Line: line, Number: index + 1))).ToList();

        var waits = lines.Where(entry => calls.Any(call => entry.Line.Contains(call, StringComparison.Ordinal))).ToList();
        var unbounded = waits.Where(entry => !entry.Line.Contains("BoundedAsync(", StringComparison.Ordinal)).Select(entry => $"{entry.Path}:{entry.Number}: {entry.Line.Trim()}").ToList();

        Assert.Equal(calls.Length, calls.Count(call => waits.Any(entry => entry.Line.Contains(call, StringComparison.Ordinal))));
        Assert.True(unbounded.Count == 0, "A Data Layer call waited for with no bound:\n" + string.Join("\n", unbounded));
        Assert.Contains(".WaitAsync(", DashCode(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheWristsEarIsChangedOneStepAtATime()
    {
        // The fix round (finding 12): the ear is added and removed through OneEar, each change after the one before, and
        // the removal is awaited and bounded rather than fired and forgotten.
        var link = Code(Dash("PostLink.cs"));

        Assert.Contains("new OneEar(", link, StringComparison.Ordinal);
        Assert.Contains("AddListenerAsync(this)", link, StringComparison.Ordinal);
        Assert.Matches(@"BoundedAsync\([^\n]*RemoveListenerAsync\(this\)", link);
        Assert.DoesNotContain(".RemoveListener(this)", link, StringComparison.Ordinal);
    }

    [Fact]
    public void DashWaitsOffTheMainThread()
    {
        // Every ask and tell a screen makes runs on the pool, and only its answer comes back to the screen.
        var screens = DashSources().Where(path => Path.GetFileName(path).EndsWith("Activity.cs", StringComparison.Ordinal)).ToList();
        Assert.Equal(9, screens.Count);

        var calls = screens.SelectMany(path => Code(path).Split('\n').Where(line => Regex.IsMatch(line, @"\.(AskAsync|TellAsync)\(")).Select(line => (Path: Path.GetFileName(path), Line: line))).ToList();
        Assert.NotEmpty(calls);
        var onTheScreen = calls.Where(call => !call.Line.Contains("Task.Run(", StringComparison.Ordinal)).Select(call => $"{call.Path}: {call.Line.Trim()}").ToList();
        Assert.True(onTheScreen.Count == 0, "A Data Layer wait started on the main thread:\n" + string.Join("\n", onTheScreen));
    }

    [Fact]
    public void DashRepliesThroughTheSystemsInput()
    {
        // W-5.1.2: dictation or the keyboard, both the system's own.
        var code = DashCode();

        Assert.Contains("RecognizerIntent.ActionRecognizeSpeech", code, StringComparison.Ordinal);
        Assert.Contains("RemoteInput.GetResultsFromIntent(", code, StringComparison.Ordinal);
        Assert.Contains("SendAttempt.Reply(", code, StringComparison.Ordinal);
        Assert.Contains(".Again(", code, StringComparison.Ordinal);
        Assert.Contains("DashWords.For(", code, StringComparison.Ordinal);
    }

    [Fact]
    public void DashFilesAndDeletesUndoFirst()
    {
        // W-5.1.4 (A14, WD §9, O5): a row's long press opens the choice; the act goes at once, with no confirmation, under
        // the watch's own name and carrying the window the ring shows; a tap on the ring takes it back.
        var people = Code(Dash("PeopleActivity.cs"));
        var act = Code(Dash("ActActivity.cs"));

        Assert.Contains(".LongClick +=", people, StringComparison.Ordinal);
        Assert.Contains("ActActivity.For(", people, StringComparison.Ordinal);
        Assert.Contains("WristAct.File(", act, StringComparison.Ordinal);
        Assert.Contains("WristAct.Delete(", act, StringComparison.Ordinal);
        Assert.Contains("UndoRingView.WindowFor(", act, StringComparison.Ordinal);
        Assert.Contains(".Open(act.Window,", act, StringComparison.Ordinal);
        Assert.Contains(".Undo(", act, StringComparison.Ordinal);
        Assert.Contains(".Closed()", act, StringComparison.Ordinal);
        Assert.Contains("DashLayout.UndoGlyphCentre", act, StringComparison.Ordinal);
        Assert.Contains("DashWords.TapToUndo", Code(Path.Combine(WatchFiles.RepoRoot(), "Watch", "Watch.Domain", "Dash", "WristAct.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void AnUndoIsToldEvenWhenTheScreenHasGone()
    {
        // The act and its undo are told on the pool whether or not the screen is still there: only drawing waits for it.
        var act = Code(Dash("ActActivity.cs"));
        var carrier = Code(Dash("ActCarrier.cs"));

        Assert.Contains("Task.Run(() => ActCarrier.ActAsync(", act, StringComparison.Ordinal);
        Assert.Contains("Task.Run(() => ActCarrier.UndoAsync(", act, StringComparison.Ordinal);
        Assert.Contains(".Told(await PostLink.Shared.TellAsync(", carrier, StringComparison.Ordinal);
        Assert.Contains(".UndoAnswered(", carrier, StringComparison.Ordinal);
        Assert.Contains("PostLink.Shared.AskAsync(context, undo)", carrier, StringComparison.Ordinal);
        Assert.DoesNotContain("Activity", carrier, StringComparison.Ordinal);
        Assert.DoesNotContain("IsFinishing", carrier, StringComparison.Ordinal);
    }

    [Fact]
    public void ARowNamesItsLongPress()
    {
        // TalkBack reaches the choice too (WD §12): the row's long press says what it does.
        var row = Code(Dash("PersonRowView.cs"));

        Assert.Contains("ActionLongClick", row, StringComparison.Ordinal);
        Assert.Contains("DashWords.FileOrDelete", row, StringComparison.Ordinal);
        Assert.Contains("LongClickable = true", row, StringComparison.Ordinal);
    }

    [Fact]
    public void TheUndoRingOpensForTheActsWindow()
    {
        // The act carries the window the ring shows (B1's dash/file and dash/delete), so the kit says it before it opens.
        var ring = Code(Path.Combine(WatchFiles.RepoRoot(), "Watch", "Watch.Ui.Wear", "UndoRingView.cs"));

        Assert.Contains("public static TimeSpan WindowFor(Context", ring, StringComparison.Ordinal);
        Assert.Contains("public void Open(TimeSpan window, Action onUndo, Action onFinal)", ring, StringComparison.Ordinal);
        Assert.Contains("GlyphCentre", ring, StringComparison.Ordinal);
    }

    [Fact]
    public void DashShowsPhotosAsTheMockupDrawsThem()
    {
        // W-5.1.3 (mock: A group text with a photo): each photo asked for on its own, newest first, held for the process,
        // drawn in the mockup's picture with who and when under it, and decoded off the main thread.
        var conversation = Code(Dash("ConversationActivity.cs"));
        var photo = Code(Dash("PhotoView.cs"));

        Assert.Contains("new DashPhotoAsk(", conversation, StringComparison.Ordinal);
        Assert.Contains("Conversation.PhotosToAsk(", conversation, StringComparison.Ordinal);
        Assert.Contains("HeldPhotos", DashCode(), StringComparison.Ordinal);
        Assert.Contains("DashWords.Caption(", conversation, StringComparison.Ordinal);
        Assert.Contains("DashLayout.ReplyToAllCentre", conversation, StringComparison.Ordinal);
        foreach (var figure in new[] { "DashLayout.PhotoWidth", "DashLayout.PhotoHeight", "DashLayout.CaptionCentre" })
        {
            Assert.Contains(figure, conversation, StringComparison.Ordinal);
        }
        Assert.Contains("DashLayout.PhotoCorner", photo, StringComparison.Ordinal);
        Assert.Contains("DashWords.Photo(", photo, StringComparison.Ordinal);

        var decoding = Regex.Match(photo, @"Task\.Run\((?<body>[\s\S]*?)\);");
        Assert.True(decoding.Success && decoding.Groups["body"].Value.Contains("BitmapFactory.DecodeByteArray(", StringComparison.Ordinal),
            "A photo is decoded on the main thread.");
    }

    [Fact]
    public void DashStartsNewTextsFromTheRolodex()
    {
        // W-5.1.2, B6: New text sits at People waiting's foot where the mockup draws Mail; the Rolodex is gathered from the
        // phone a page at a time on the pool, held for the session, searched by a name typed or said through the system's
        // input, or scrolled; a contact picked goes to the reply screen, which sends a new text to the contact's id.
        var people = Code(Dash("PeopleActivity.cs"));
        var rolodex = Code(Dash("RolodexActivity.cs"));
        var carrier = Code(Dash("RolodexCarrier.cs"));
        var reply = Code(Dash("ReplyActivity.cs"));

        Assert.Contains("DashWords.NewText", people, StringComparison.Ordinal);
        Assert.Contains("RolodexActivity.For(", people, StringComparison.Ordinal);
        Assert.Contains("DashLayout.EntryGap", people, StringComparison.Ordinal);

        Assert.Contains("Task.Run(() => RolodexCarrier.FetchAsync(", rolodex, StringComparison.Ordinal);
        Assert.Contains("RolodexBook.Held", rolodex, StringComparison.Ordinal);
        Assert.Contains(".Find(query)", rolodex, StringComparison.Ordinal);
        Assert.Contains("SystemInput.Dictation(this, DashWords.WhoTo)", rolodex, StringComparison.Ordinal);
        Assert.Contains("SystemInput.Keyboard(this, DashWords.WhoTo)", rolodex, StringComparison.Ordinal);
        Assert.Contains("ReplyActivity.For(this, contact.Id, contact.Name)", rolodex, StringComparison.Ordinal);
        foreach (var words in new[] { "DashWords.OpeningContacts", "DashWords.NoContacts", "DashWords.NoOneByThatName", "DashWords.SayAName", "DashWords.Everyone" })
        {
            Assert.Contains(words, rolodex, StringComparison.Ordinal);
        }

        Assert.Contains("RolodexGathering.GatherAsync(", carrier, StringComparison.Ordinal);
        Assert.Contains("PostLink.Shared.AskAsync(", carrier, StringComparison.Ordinal);
        Assert.DoesNotContain("Activity", carrier, StringComparison.Ordinal);

        Assert.Contains("SendAttempt.NewText(", reply, StringComparison.Ordinal);
        Assert.Contains("DashIds.IsContact(", reply, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWristHoldsTheRolodexInMemoryOnly()
    {
        // The brief: the watch holds the Rolodex in memory only for the session. Nothing in Dash writes anything down, and
        // a Rolodex screen rebuilt keeps only the owner's own search, never a contact.
        var code = string.Join("\n", DashSources().Where(path => Path.GetFileName(path) is not ("CallScreen.cs" or "AfterCallStore.cs")).Select(Code));
        foreach (var store in new[] { "GetSharedPreferences", "OpenFileOutput", "FilesDir", "CacheDir", "File.Write", "Sqlite", "PersistableBundle" })
        {
            Assert.DoesNotContain(store, code, StringComparison.Ordinal);
        }

        // The one thing written down (B8): the call screening's last few callers, sealed digests and moments, for the
        // repeat-caller window, since the process can die between two calls minutes apart.
        var screen = Code(Dash("CallScreen.cs"));
        Assert.Single(Regex.Matches(screen, @"GetSharedPreferences\("));
        Assert.Contains("GetSharedPreferences(WatchIdentity.DashCallersPreferences, FileCreationMode.Private)", screen, StringComparison.Ordinal);
        Assert.Contains("RepeatCallers.From(", screen, StringComparison.Ordinal);
        Assert.Contains(".Record(", screen, StringComparison.Ordinal);
        foreach (var store in new[] { "OpenFileOutput", "FilesDir", "CacheDir", "File.Write", "Sqlite", "PersistableBundle" })
        {
            Assert.DoesNotContain(store, screen, StringComparison.Ordinal);
        }

        var rolodex = Code(Dash("RolodexActivity.cs"));
        var saving = Regex.Match(rolodex, @"protected override void OnSaveInstanceState\(Bundle outState\)\s*\{(?<body>[\s\S]*?)\n    \}");
        Assert.True(saving.Success, "The Rolodex screen keeps nothing across a rebuild.");
        Assert.Equal(["DashExtras.Query"], Regex.Matches(saving.Groups["body"].Value, @"DashExtras\.\w+").Select(match => match.Value));
    }

    [Fact]
    public void TheCallsEndIsKeptForItsHalfHour()
    {
        // The fix round (finding 4): the receiver's process can die before Dash is next opened, so the call's end is kept
        // across a restart: the second thing Dash writes down, a state word and moments, never who. Post's answer, which
        // names the caller, is held in memory only, and an answer that lands while People waiting is away waits for it.
        Assert.Equal("dash-after-call", WatchIdentity.DashAfterCallPreferences);
        Assert.Equal("call", WatchIdentity.DashAfterCallKey);

        var store = Code(Dash("AfterCallStore.cs"));
        Assert.Single(Regex.Matches(store, @"GetSharedPreferences\("));
        foreach (var call in new[]
        {
            "GetSharedPreferences(WatchIdentity.DashAfterCallPreferences, FileCreationMode.Private)", "AfterCall.From(", ".Record(", ".Commit()",
        })
        {
            Assert.Contains(call, store, StringComparison.Ordinal);
        }
        foreach (var store2 in new[] { "OpenFileOutput", "FilesDir", "CacheDir", "File.Write", "Sqlite", "PersistableBundle", ".Apply()" })
        {
            Assert.DoesNotContain(store2, store, StringComparison.Ordinal);
        }

        var people = Code(Dash("PeopleActivity.cs"));
        foreach (var call in new[] { "AfterCallStore.AnswerFor(", "if (!resumed)" })
        {
            Assert.Contains(call, people, StringComparison.Ordinal);
        }
        Assert.Contains("AfterCallStore.Answered(", Code(Dash("CallCarrier.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void ACallBacksNumberGoesStraightToTheCall()
    {
        // Release 2 (the owner's ruling: the LTE watch places the call itself): Post's answer on dash/dial is the one number
        // the wrist is handed. Only the call back screen reads it, from one local straight into Telecom's PlaceCall; it is
        // never a field, never logged and never put on a screen.
        var dial = Code(Dash("DialActivity.cs"));
        var elsewhere = DashSources().Where(path => Path.GetFileName(path) != "DialActivity.cs").Select(Code);

        Assert.DoesNotContain(elsewhere, source => source.Contains("DashDial ", StringComparison.Ordinal) || source.Contains(".Number", StringComparison.Ordinal));
        Assert.Contains("dial.Number is not { } number", dial, StringComparison.Ordinal);
        Assert.Contains("telecom.PlaceCall(Android.Net.Uri.FromParts(TelScheme, number, null)", dial, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"(?:Info|Warn|Quiet|Say|Label|Sentence|Body|PutExtra)\([^\n]*\bnumber\b", dial);
        Assert.DoesNotMatch(@"private[^\n(]*\bnumber\b\s*[;=]", dial);
    }

    [Fact]
    public void TheWristNeverSendsANumber()
    {
        // The owner's ruling (B6): the wrist is handed no number, so it sends none; every text from it is a SendAttempt,
        // a reply into a correspondence or a new text to a contact's id.
        var code = DashCode();

        Assert.DoesNotContain("new DashSend(", code, StringComparison.Ordinal);
        Assert.DoesNotContain("new DashCallNote(", code, StringComparison.Ordinal);
        Assert.Contains("attempt.Message", code, StringComparison.Ordinal);
        // B7: a note goes on a call Post named, by its id (CallNoteAttempt), never on a number.
        Assert.Contains("CallNoteAttempt.Keep(", code, StringComparison.Ordinal);
    }

    [Fact]
    public void DashTellsThePhoneWhatItRead()
    {
        // A14: read on the watch is read on the phone, through what the wrist drew.
        Assert.Contains("Conversation.ReadFor(", DashCode(), StringComparison.Ordinal);
    }

    [Fact]
    public void DashNeverConfirmsOrToasts()
    {
        // WD §6, §9: success is silent and an error a quiet line; there are no dialogs and no toasts.
        var code = DashCode();

        Assert.DoesNotContain("AlertDialog", code, StringComparison.Ordinal);
        Assert.DoesNotContain("Toast", code, StringComparison.Ordinal);
        Assert.DoesNotContain("Vibrator", code, StringComparison.Ordinal);
    }

    [Fact]
    public void DashCarriesPlexMono()
    {
        // WD §5: the watch's one family. The kit reads it from the app's assets; an app that draws words carries it.
        var project = Text(Dash("Dash.Wear.csproj"));
        foreach (var weight in new[] { "Regular", "Medium", "SemiBold" })
        {
            Assert.Matches($@"<AndroidAsset\s+Include=""\.\.\\Fonts\\IBMPlexMono-{weight}\.ttf""\s+Link=""Assets\\fonts\\IBMPlexMono-{weight}\.ttf""\s*/>", project);
        }

        var kit = Directory.EnumerateFiles(Path.Combine(WatchFiles.RepoRoot(), "Watch", "Watch.Ui.Wear"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !WatchFiles.IsBuildOutput(path)).Select(Code);
        Assert.Contains(kit, source => source.Contains("Typeface.CreateFromAsset(", StringComparison.Ordinal));
    }

    [Fact]
    public void DashCarriesItsIcon()
    {
        // The glyph on a round black icon (WD §3), generated by FaceStudio from the kit's own geometry.
        foreach (var density in new[] { "mdpi", "hdpi", "xhdpi", "xxhdpi", "xxxhdpi" })
        {
            Assert.True(File.Exists(Dash("Resources", $"mipmap-{density}", "ic_launcher.png")), $"Dash has no {density} icon.");
        }
        Assert.Contains("Icon = \"@mipmap/ic_launcher\"", DashCode(), StringComparison.Ordinal);
    }

    // ---- the form words (A4's, held on the watch's side too) ----

    [Fact]
    public void FormWordsAreFrozen()
    {
        Assert.Equal("form", ApkForms.Field);
        Assert.Equal("phone", ApkForms.PhoneWord);
        Assert.Equal("watch", ApkForms.WatchWord);
        Assert.Equal("android.hardware.type.watch", ApkForms.WatchFeature);
        Assert.Equal(".watch.apk", ApkForms.WatchAssetSuffix);
    }

    // ---- the installer's manifest ----

    [Fact]
    public void TheInstallerIsAWatchApp()
    {
        var manifest = Text(Installer("Properties", "AndroidManifest.xml"));

        Assert.Matches(@"<uses-feature\s+android:name=""android\.hardware\.type\.watch""", manifest);
        Assert.Matches(@"<meta-data\s+android:name=""com\.google\.android\.wearable\.standalone""\s+android:value=""false""", manifest);
    }

    [Fact]
    public void TheInstallerAsksForThreePermissions()
    {
        var manifest = Text(Installer("Properties", "AndroidManifest.xml"));
        var asked = Regex.Matches(manifest, @"<uses-permission\s+android:name=""([^""]+)""").Select(match => match.Groups[1].Value);
        var attributes = InstallerSources().SelectMany(path => Regex.Matches(File.ReadAllText(path), @"\[assembly:\s*UsesPermission").Cast<Match>()).ToList();

        Assert.Equal(ExpectedInstallerPermissions.Order(), asked.Order());
        Assert.Empty(attributes);
    }

    [Fact]
    public void TheInstallerSeesTheWatchApps()
    {
        // Android 11+ shows an app only the packages it names; the installer compares versions with what it can see.
        var manifest = Text(Installer("Properties", "AndroidManifest.xml"));
        var queried = Regex.Matches(manifest, @"<package\s+android:name=""([^""]+)""").Select(match => match.Groups[1].Value);

        Assert.Equal(WatchIdentity.Packages.Where(package => package != WatchIdentity.InstallerPackage).Order(), queried.Order());
    }

    [Fact]
    public void TheInstallerHasNoScreen()
    {
        // WD §11: Point has no screens besides the face; the installer shows only the system's own prompt.
        var sources = InstallerSources().Select(File.ReadAllText).ToList();
        var manifest = Text(Installer("Properties", "AndroidManifest.xml"));

        Assert.NotEmpty(sources);
        Assert.DoesNotContain(sources, source => source.Contains("[Activity", StringComparison.Ordinal));
        Assert.DoesNotContain("<activity", manifest, StringComparison.Ordinal);
        Assert.DoesNotContain("android.intent.category.LAUNCHER", manifest, StringComparison.Ordinal);
    }

    [Fact]
    public void TheInstallerNeverBuzzes()
    {
        // WD §7: four patterns, each with one meaning; asking to install is not one of them.
        var sources = string.Join("\n", InstallerSources().Select(File.ReadAllText));

        Assert.Contains("EnableVibration(false)", sources, StringComparison.Ordinal);
        Assert.Contains("NotificationImportance.Low", sources, StringComparison.Ordinal);
        Assert.DoesNotContain("Vibrator", sources, StringComparison.Ordinal);
    }

    [Fact]
    public void FrozenSetsAreNotEmpty()
    {
        Assert.NotEmpty(ExpectedPackages);
        Assert.NotEmpty(ExpectedInstallerComponents);
        Assert.NotEmpty(ExpectedInstallerPermissions);
        Assert.NotEmpty(ExpectedDashPaths);
        Assert.NotEmpty(WatchIdentity.DashPaths);
        Assert.NotEmpty(WatchIdentity.Packages);
        Assert.NotEmpty(WatchIdentity.InstallerComponents);
    }

    // ---- Flyleaf's half (W-3.1.3): the phone end of the same contract ----

    private static string Flyleaf(params string[] parts) =>
        Path.Combine([WatchFiles.RepoRoot(), "FocusPhone", "Flyleaf.Android", .. parts]);

    private static IEnumerable<string> FlyleafSources() =>
        Directory.EnumerateFiles(Flyleaf(), "*.cs", SearchOption.AllDirectories).Where(path => !WatchFiles.IsBuildOutput(path));

    [Fact]
    public void ThePhonesNamesAreFrozen()
    {
        Assert.Equal("com.storyworthtelling.focusphone.launcher.WatchReportListener", WatchIdentity.PhoneReportListenerName);
        Assert.Equal("watchUpdates", WatchIdentity.PhonePreferences);
        Assert.Equal("sent", WatchIdentity.SentKey);
        Assert.Equal("lastRun", WatchIdentity.LastRunKey);
    }

    [Fact]
    public void FlyleafRegistersItsListenerByName()
    {
        var listener = FlyleafSources().Select(File.ReadAllText)
            .Where(source => source.Contains($"Name = WatchIdentity.{nameof(WatchIdentity.PhoneReportListenerName)}", StringComparison.Ordinal))
            .ToList();

        var source = Assert.Single(listener);
        Assert.Contains(": WearableListenerService", source, StringComparison.Ordinal);
        Assert.Contains("MessageClient.ActionMessageReceived", source, StringComparison.Ordinal);
        Assert.Contains("DataPath = WatchIdentity.UpdateInstalledPath", source, StringComparison.Ordinal);
    }

    [Fact]
    public void FlyleafAsksForTheInstallerByItsCapability()
    {
        var sources = string.Join("\n", FlyleafSources().Select(File.ReadAllText));

        Assert.Contains("WatchIdentity.InstallerCapability", sources, StringComparison.Ordinal);
        Assert.Contains("UpdatePaths.ApkPathFor", sources, StringComparison.Ordinal);
        Assert.Contains("UpdateApkFrame.Header", sources, StringComparison.Ordinal);
        Assert.Contains("InstalledCodec.Encode(new InstalledAsk())", sources, StringComparison.Ordinal);
    }

    [Fact]
    public void TheIdsAreNotCopiedIntoFlyleaf()
    {
        // Flyleaf names the watch's paths, capability and stores only through WatchIdentity, so the two ends cannot drift.
        string[] watchWords =
        [
            WatchIdentity.UpdateApkPath, WatchIdentity.UpdateInstalledPath, WatchIdentity.InstallerCapability,
            WatchIdentity.PhoneReportListenerName, WatchIdentity.PhonePreferences,
        ];
        Assert.All(watchWords, word => Assert.False(string.IsNullOrEmpty(word)));

        var copied = FlyleafSources()
            .Where(path => watchWords.Any(word => File.ReadAllText(path).Contains($"\"{word}", StringComparison.Ordinal)))
            .Select(path => Path.GetRelativePath(WatchFiles.RepoRoot(), path))
            .ToList();

        Assert.True(copied.Count == 0, "Use WatchIdentity rather than a copy:\n" + string.Join("\n", copied));
    }

    [Fact]
    public void FlyleafReadsTheSameCodec()
    {
        // One frame and one message layout for both ends: Flyleaf references Watch.Domain rather than a copy of it.
        var project = Text(Flyleaf("Flyleaf.Android.csproj"));

        Assert.Contains(@"..\..\Watch\Watch.Domain\Watch.Domain.csproj", project, StringComparison.Ordinal);
        Assert.Contains("<PackageReference Include=\"Xamarin.GooglePlayServices.Wearable\" />", project, StringComparison.Ordinal);
        Assert.DoesNotContain(FlyleafSources(), path => File.ReadAllText(path).Contains("BinaryPrimitives", StringComparison.Ordinal));
    }

    [Fact]
    public void TheWatchHalfRunsOffTheMainThread()
    {
        // "Install from GitHub now" awaits the watch half from the settings screen; hashing and sending a 10–60 MB APK
        // there froze it (release A fix round, finding 3).
        var service = Code(Flyleaf("UpdateService.cs"));
        var send = Regex.Match(service, @"public static Task SendToWatchAsync\([^)]*\)\s*=>(?<body>[^;]+;)", RegexOptions.Singleline);
        Assert.True(send.Success, "UpdateService has no SendToWatchAsync.");
        Assert.Contains("Task.Run(", send.Groups["body"].Value, StringComparison.Ordinal);

        var half = Code(Flyleaf("WatchUpdates.cs"));
        Assert.Contains("UpdateApkFrame.DescribeAsync(", half, StringComparison.Ordinal);
        Assert.DoesNotContain("UpdateApkFrame.Describe(", half, StringComparison.Ordinal);
        Assert.Contains(".ReadAsync(", half, StringComparison.Ordinal);
        Assert.Contains(".WriteAsync(", half, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"\bapk\.Read\(", half);
    }

    [Fact]
    public void EveryDataLayerWaitIsBounded()
    {
        // A Data Layer call that never answers held the watch's gate for good (release A fix round, finding 4): every one
        // is waited for at most its own wait, cut to what is left of the run.
        var half = Code(Flyleaf("WatchUpdates.cs"));
        string[] calls = ["GetCapabilityAsync(", "SendMessageAsync(", "OpenChannelAsync(", "GetOutputStreamAsync(", "CloseAsync("];

        var lines = half.Split('\n');
        var unbounded = lines
            .Select((line, index) => (Line: line, Number: index + 1))
            .Where(entry => calls.Any(call => entry.Line.Contains(call, StringComparison.Ordinal)))
            .Where(entry => !entry.Line.Contains("BoundedAsync(", StringComparison.Ordinal))
            .Select(entry => $"WatchUpdates.cs:{entry.Number}: {entry.Line.Trim()}")
            .ToList();

        Assert.NotEmpty(lines.Where(line => calls.Any(call => line.Contains(call, StringComparison.Ordinal))));
        Assert.True(unbounded.Count == 0, "A Data Layer call waited for with no bound:\n" + string.Join("\n", unbounded));
        Assert.Contains("WatchReports.WaitAsync(ticket, deadline.Cut(", half, StringComparison.Ordinal);
        Assert.Contains("WatchReports.WaitForAsync(", half, StringComparison.Ordinal);
        Assert.Contains("deadline.Cut(DateTimeOffset.UtcNow, WatchSendPlan.ReportWait)", half, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWorkerHandsItsDeadlineDown()
    {
        // One deadline, from the start of DoWork, reaches the watch half; the owner's tap takes one from the tap.
        var service = Code(Flyleaf("UpdateService.cs"));
        var settings = Code(Flyleaf("LauncherSettingsActivity.cs"));
        var half = Code(Flyleaf("WatchUpdates.cs"));

        Assert.Matches(@"public override Result DoWork\(\)\s*=>\s*HeadDiagnostics\.Worker\(nameof\(UpdateWorker\),\s*\(\)\s*=>\s*Check\(RunDeadline\.From\(DateTimeOffset\.UtcNow\)\)\);", service);
        Assert.Contains("SendToWatchAsync(ApplicationContext, force: false, deadline)", service, StringComparison.Ordinal);
        Assert.Contains("WatchGate.TryRunAsync(", service, StringComparison.Ordinal);
        Assert.Matches(@"var deadline = RunDeadline\.From\(DateTimeOffset\.UtcNow\);[\s\S]*SendToWatchAsync\(this, force: true, deadline\)", settings);
        Assert.Contains("deadline.Allows(DateTimeOffset.UtcNow, WatchSendPlan.SendNeeds)", half, StringComparison.Ordinal);
        Assert.DoesNotContain("SendBudget", half, StringComparison.Ordinal);
        Assert.DoesNotContain("Stopwatch", half.Split("class WatchReports")[0], StringComparison.Ordinal);
    }

    [Fact]
    public void FlyleafsBuildWatchesTheWatchsContracts()
    {
        // build-flyleaf.yml publishes the head by folder name, so CiHygieneTests' closure (which follows .csproj paths
        // named in a workflow) cannot see that Flyleaf now builds Watch.Domain. A codec change must still rebuild Flyleaf,
        // or the phone sends a frame the installer no longer reads.
        var workflow = Text(Path.Combine(WatchFiles.RepoRoot(), ".github", "workflows", "build-flyleaf.yml"));

        Assert.Contains("- 'Watch/Watch.Domain/**'", workflow, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWatchWorkflowChecksEveryFrozenPackage()
    {
        // build-watch.yml's APP ID CHECK reads each APK's package back against its line of the table (P14 W-3.2.1). The
        // workflow types the packages out, so it is held to the frozen ids here, from the watch's side.
        var workflow = Text(Path.Combine(WatchFiles.RepoRoot(), ".github", "workflows", "build-watch.yml"));

        Assert.Matches($@"(?m)^\s+Watch/Point\.Installer/Point\.Installer\.csproj {Regex.Escape(WatchIdentity.InstallerPackage)}\s*$", workflow);
        Assert.Matches($@"(?m)^\s+Watch/Dash\.Wear/Dash\.Wear\.csproj {Regex.Escape(WatchIdentity.DashPackage)}\s*$", workflow);
        Assert.Matches($@"(?m)^\s+Watch/Dash\.Wear/Dash\.Wear\.csproj {Regex.Escape(WatchIdentity.DashPackage)}\s*$", workflow);
        Assert.Matches($@"(?m)^\s+Watch/Wave\.Wear/Wave\.Wear\.csproj {Regex.Escape(WatchIdentity.WavePackage)}\s*$", workflow);
        Assert.Matches($@"(?m)^\s+Watch/Beat\.Wear/Beat\.Wear\.csproj {Regex.Escape(WatchIdentity.BeatPackage)}\s*$", workflow);
        Assert.Contains($"FACE_PACKAGE: {WatchIdentity.FacePackage}", workflow, StringComparison.Ordinal);
    }

    // ---- B8: the text's buzz, the People waiting tile (W-5.1.7) and unknown callers (W-5.1.9) ----

    [Fact]
    public void DashBuzzesOnlyForAText()
    {
        // WD §7: four patterns, one meaning each; Dash's one is a text arriving (A12), two short taps, by the haptic plan,
        // overnight a favourite's only, and only once for each. Played through the kit, never the vibrator by hand.
        var buzzing = DashSources().Where(path => Code(path).Contains("WatchBuzz.Play(", StringComparison.Ordinal)).Select(Path.GetFileName).ToList();
        Assert.Equal(["ArrivalListener.cs"], buzzing);

        var ear = Code(Dash("ArrivalListener.cs"));
        foreach (var call in new[]
        {
            "TextArrivals.Shared.Heard(", "Overnight.During(", "CurrentInterruptionFilter", "HapticAction.Buzz", "buzz.Decision.Pattern", "buzz.Usage",
            "DashOutcome.Buzzed", "DashOutcome.Quiet", "PeopleTileService.Refresh(", "WristSense.Read(", "ArrivalNotices.Show(",
        })
        {
            Assert.Contains(call, ear, StringComparison.Ordinal);
        }
        Assert.DoesNotContain("WatchTokens.Haptics", ear, StringComparison.Ordinal);
    }

    [Fact]
    public void TheArrivalEarHearsOneThingAndAsksNothing()
    {
        // Play services wakes it for dash/arrived alone (Post's answers go to the live ear, PostLink), and it does no Data
        // Layer work of its own: it buzzes, hands the notice to ArrivalNotices (which asks People waiting for the name), and
        // asks the tile to be drawn again.
        var ear = Code(Dash("ArrivalListener.cs"));

        Assert.Contains("[Service(Name = WatchIdentity.DashArrivalListenerName, Exported = true)]", ear, StringComparison.Ordinal);
        Assert.Contains(": WearableListenerService", ear, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(ear, @"DataPath = WatchIdentity\.\w+"));
        Assert.Contains("DataPath = WatchIdentity.DashArrivedPath", ear, StringComparison.Ordinal);
        foreach (var work in new[] { "AskAsync", "TellAsync", "SendMessageAsync", "StartActivity" })
        {
            Assert.DoesNotContain(work, ear, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheWristIsReadByItsOffBodySensorBoundedAndUnregistered()
    {
        // Phase 2, release 1: the watch buzzes only while it's worn. The platform's off-body sensor is read once, waited for
        // briefly, and let go of whatever it said; no answer is an unknown wrist, which still buzzes.
        var sense = Code(Dash("WristSense.cs"));
        foreach (var call in new[] { "SensorType.LowLatencyOffbodyDetect", "RegisterListener(", "UnregisterListener(", "WristReading.From(", "Wait" })
        {
            Assert.Contains(call, sense, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void DashPostsItsOwnNoticeForAText()
    {
        // Phase 2, release 1: Dash owns an actionable notification, not Post's mirrored one. It asks People waiting for the
        // name (bounded, off the main thread), posts on its own silent channel (the buzz is the wrist's own, by the plan),
        // under the correspondence as its tag so the next text replaces it, opens the conversation, and offers Reply.
        var notices = Code(Dash("ArrivalNotices.cs"));
        foreach (var call in new[]
        {
            "PostLink.Shared.AskAsync(", "new DashPeopleAsk()", "ArrivalNotice.For(", "WatchIdentity.DashTextsChannel", "SetSound(null, null)",
            "EnableVibration(false)", "SetOnlyAlertOnce(true)", "ConversationActivity.For(", "ReplyActivity.For(", "notice.ReplyLabel",
            "PendingIntentFlags.Immutable", "WatchIdentity.DashTextNotificationId", "Notify(notice.Key,", "AreNotificationsEnabled",
        })
        {
            Assert.Contains(call, notices, StringComparison.Ordinal);
        }

        // Opening the conversation clears its notice.
        Assert.Contains("ArrivalNotices.Clear(this, key)", Code(Dash("ConversationActivity.cs")), StringComparison.Ordinal);
        // People waiting asks for the notices' permission once, as it opens.
        Assert.Contains("Manifest.Permission.PostNotifications", Code(Dash("PeopleActivity.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void TheKitBuzzesOnlyTheFourShapes()
    {
        // The kit plays a pattern from the tokens, its timings and strengths as they are, and nothing of its own.
        var buzz = Code(Path.Combine(WatchFiles.RepoRoot(), "Watch", "Watch.Ui.Wear", "WatchBuzz.cs"));

        Assert.Contains("public static bool Play(Context context, HapticPattern pattern, BuzzUsage usage)", buzz, StringComparison.Ordinal);
        foreach (var call in new[] { "VibrationEffect.CreateWaveform(", "pattern.Timings", "pattern.Strengths", "pattern.Repeats", "VibrationAttributes", "BuzzUsage.CommunicationRequest" })
        {
            Assert.Contains(call, buzz, StringComparison.Ordinal);
        }
        Assert.DoesNotMatch(@"CreateWaveform\([^)]*\d{2,}", buzz);
    }

    [Fact]
    public void ThePeopleWaitingTileIsTheMockups()
    {
        // W-5.1.7 (A72; mock: Tile: People waiting, Tile: nobody waiting): a Wear OS tile bound by its registered name, which
        // asks Post as People waiting does, on the pool, and draws the dash and the names in the watch's own font at the
        // mockup's places; a tap opens People waiting.
        var tile = Code(Dash("PeopleTileService.cs"));
        foreach (var call in new[]
        {
            "[Service(Name = WatchIdentity.DashTileName, Exported = true, Permission = \"com.google.android.wearable.permission.BIND_TILE_PROVIDER\"",
            "TileService.ActionBindTileProvider", "\"androidx.wear.tiles.PREVIEW\"", ": TileService", "Task.Run(() => PostLink.Shared.AskAsync(",
            "new DashPeopleAsk()", "PeopleTile.Of(", "PeopleTile.Unreached(", "PeopleTile.Freshness", "PeopleTile.Version(", "CallbackToFutureAdapter.GetFuture(",
            "WatchIdentity.DashPackage", "WatchIdentity.DashPeopleActivityName", "SetContentDescription(", "TilePicture.Draw(", "DashWords.PeopleWaiting",
        })
        {
            Assert.Contains(call, tile, StringComparison.Ordinal);
        }

        var picture = Code(Dash("TilePicture.cs"));
        foreach (var call in new[]
        {
            "DashLayout.TileGlyphSide", "DashLayout.TileGlyphCentre", "DashLayout.TileNobodyCentre", "DashLayout.TileNameCentre(", "DashLayout.TileNameWidth",
            "DashLayout.TileQuietCentre", "PeopleTile.AlphaOf(", "PeopleTile.GlyphAlpha(", "GlyphPainter.Dash(", "WatchPaints.Glass(WatchApp.Dash",
            "WatchType.Glance", "WatchType.Line", "WatchType.Small", "WatchWeight.SemiBold", "WatchTokens.Neutral.Ink", "WatchTokens.Neutral.Soft",
            "WatchTokens.Ground", "Bitmap.CompressFormat.Png",
        })
        {
            Assert.Contains(call, picture, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheTileCountsNothingAndKeepsNothing()
    {
        // A72: no count; WD §1: nothing anxious. The tile draws names and the dash, never a number of people, a time or a
        // line of anyone's words, and writes nothing down: the picture is held in memory for the system to read once.
        var tile = Code(Dash("PeopleTileService.cs")) + Code(Dash("TilePicture.cs"));

        foreach (var count in new[] { "Names.Count}", ".Count.ToString(", "WhenWords", "WatchTimeView", "TextClock", "person.Line", "People.Count", "person.Unread" })
        {
            Assert.DoesNotContain(count, tile, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheTileIsDrawnAgainWhenSomethingChanges()
    {
        // A text arriving, and People waiting answering, ask the system to draw the tile again, so it never disagrees with
        // the screen for long.
        Assert.Contains("public static void Refresh(Context context)", Code(Dash("PeopleTileService.cs")), StringComparison.Ordinal);
        Assert.Contains("TileService.GetUpdater(", Code(Dash("PeopleTileService.cs")), StringComparison.Ordinal);
        Assert.Contains("PeopleTileService.Refresh(", Code(Dash("PeopleActivity.cs")), StringComparison.Ordinal);
        Assert.Contains("PeopleTileService.Refresh(", Code(Dash("ArrivalListener.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void TheTileIsBuiltWithMicrosoftsBinding()
    {
        // The documented Wear OS Tiles library, through Microsoft's own binding (CLAUDE.md's dependency rule 2), its version
        // central (OneBuildSettingTests holds that); ResolvableFuture is androidx.concurrent.futures', named directly, as
        // the 17 Nov lesson asks of a package that otherwise arrives only through another's range.
        var project = Text(Dash("Dash.Wear.csproj"));

        Assert.Contains("<PackageReference Include=\"Xamarin.AndroidX.Wear.Tiles\" />", project, StringComparison.Ordinal);
        Assert.Contains("<PackageReference Include=\"Xamarin.AndroidX.Concurrent.Futures\" />", project, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCallScreenLetsOnlyARepeatCallerRing()
    {
        // W-5.1.9 (A12): the platform binds Dash's call screening, by its registered name and under its own permission, for
        // a call from a number not in the watch's contacts; a first call shows without ringing, the same caller again within
        // minutes rings. Nothing is blocked, rejected, hidden from the call log or kept from the missed-call notice.
        var screen = Code(Dash("CallScreen.cs"));
        foreach (var call in new[]
        {
            "[Service(Name = WatchIdentity.DashCallScreenName, Exported = true, Permission = \"android.permission.BIND_SCREENING_SERVICE\")]",
            "[IntentFilter([CallScreeningService.ServiceInterface])]", ": CallScreeningService", "callers.Heard(CallerKey.Of(", "RingVerdict.Silence",
            "SetSilenceCall(true)", "RespondToCall(", "CallDirection.Incoming", "RepeatCallers.From(", "WatchIdentity.DashCallersKey",
        })
        {
            Assert.Contains(call, screen, StringComparison.Ordinal);
        }
        foreach (var harsher in new[] { "SetDisallowCall(", "SetRejectCall(", "SetSkipCallLog(", "SetSkipNotification(", "SetRejectedAsMissed(" })
        {
            Assert.DoesNotContain(harsher, screen, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheCallScreenAlwaysAnswersThePlatform()
    {
        // The fix round (finding 10): the platform waits for an answer to every screened call, so one is given whatever
        // goes wrong (a .NET exception as much as a Java one), and the callers are written before the process can go.
        var screen = Code(Dash("CallScreen.cs"));

        Assert.Matches(@"finally\s*\{\s*RespondToCall\(", screen);
        Assert.Contains("catch (Exception failure)", screen, StringComparison.Ordinal);
        Assert.DoesNotContain("catch (Java.Lang.Exception", screen, StringComparison.Ordinal);
        Assert.Contains(".Commit()", screen, StringComparison.Ordinal);
        Assert.DoesNotContain(".Apply()", screen, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"catch\s*(\([^)]*\))?\s*\{\s*\}", screen);
    }

    [Fact]
    public void PeopleWaitingAsksForTheScreeningRoleOnce()
    {
        // The role is the platform's to give, through its own prompt (which offers "don't ask again" after a refusal), asked
        // on a fresh start beside B7's READ_PHONE_STATE; refused, unknown numbers ring as they always did.
        var people = Code(Dash("PeopleActivity.cs"));

        foreach (var call in new[] { "RoleManager.RoleCallScreening", "IsRoleAvailable(", "IsRoleHeld(", "CreateRequestRoleIntent(" })
        {
            Assert.Contains(call, people, StringComparison.Ordinal);
        }
    }
}
