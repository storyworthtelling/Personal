using System.Text.RegularExpressions;
using Watch.Domain;

namespace Watch.Tests.Guard;

/// <summary>
/// Beat on the watch (P14 D3; W-7.1.2 to W-7.1.6), read by content as Dash's and Wave's heads are: Constitution's package
/// (PC1), its screens and ear under frozen names, the phone found by Constitution's capability, every Data Layer wait bounded
/// and off the main thread, a finished session sealed under a keystore key in app-private storage and let go only on
/// Constitution's <c>kept</c> (A29), nothing else of the body on disk, and the two buzzes Beat has.
/// </summary>
public class BeatWearInvariantsTests
{
    private static string Beat(params string[] parts) => Path.Combine([WatchFiles.RepoRoot(), "Watch", "Beat.Wear", .. parts]);

    private static string Text(string path) => File.ReadAllText(path);

    // A source without its comments.
    private static string Code(string path) => Regex.Replace(Text(path), @"///.*|//.*", string.Empty);

    private static IReadOnlyList<string> Sources()
    {
        var sources = Directory.Exists(Beat())
            ? Directory.EnumerateFiles(Beat(), "*.cs", SearchOption.AllDirectories).Where(path => !WatchFiles.IsBuildOutput(path)).ToList()
            : [];
        Assert.True(sources.Count > 0, "Watch/Beat.Wear has no sources.");
        return sources;
    }

    private static string AllCode() => string.Join('\n', Sources().Select(Code));

    // The screens and the session's service run their own code on the main thread.
    private static bool OnTheMainThread(string path) =>
        Path.GetFileName(path).EndsWith("Activity.cs", StringComparison.Ordinal) || Path.GetFileName(path) == "SessionService.cs";

    [Fact]
    public void TheEatingOutCardsNamesAreFrozen()
    {
        // Chunk E2: the receiver is registered by name, and a pending alarm and its channel outlive a build.
        Assert.Equal("com.storyworthtelling.constitution.beat.DinnerCheckReceiver", WatchIdentity.BeatDinnerReceiverName);
        Assert.Equal("com.storyworthtelling.constitution.beat.action.DINNER_CHECK", WatchIdentity.BeatDinnerCheckAction);
        Assert.Equal("com.storyworthtelling.constitution.beat.action.DINNER_TAP", WatchIdentity.BeatDinnerTapAction);
        Assert.Equal("beat-dinner", WatchIdentity.BeatDinnerChannel);
        Assert.Equal(7402, WatchIdentity.BeatDinnerNotificationId);
        Assert.NotEqual(WatchIdentity.BeatSessionNotificationId, WatchIdentity.BeatDinnerNotificationId);
        Assert.Equal("beatDinner", WatchIdentity.BeatDinnerPreferences);
        Assert.Equal("shown", WatchIdentity.BeatDinnerShownKey);
        Assert.Equal("at", WatchIdentity.BeatDinnerAtExtra);
        Assert.Equal("length", WatchIdentity.BeatDinnerLengthExtra);

        // Release E fix round: the check comes back after a restart or an update, from a receiver registered by its name.
        Assert.Equal("com.storyworthtelling.constitution.beat.DinnerRearmReceiver", WatchIdentity.BeatDinnerRearmReceiverName);
    }

    [Fact]
    public void TheDinnerCheckComesBackAfterARestartOrAnUpdate()
    {
        // Release E fix round: an alarm doesn't outlive a restart or an update, so a receiver for both runs the same check with
        // nothing carried; with no answer it sets nothing, and nothing about the hour is written down.
        var rearm = Code(Beat("DinnerRearmReceiver.cs"));
        Assert.Contains("[BroadcastReceiver(Name = WatchIdentity.BeatDinnerRearmReceiverName, Exported = true)]", rearm, StringComparison.Ordinal);
        Assert.Contains("[IntentFilter([Intent.ActionBootCompleted, Intent.ActionMyPackageReplaced])]", rearm, StringComparison.Ordinal);
        Assert.Contains("DinnerCheck.RunAsync(", rearm, StringComparison.Ordinal);
        Assert.Contains("carried: null", rearm, StringComparison.Ordinal);
        Assert.Contains("GoAsync()", rearm, StringComparison.Ordinal);
        Assert.DoesNotContain("Put", rearm, StringComparison.Ordinal);
        Assert.Contains("<uses-permission android:name=\"android.permission.RECEIVE_BOOT_COMPLETED\" />", Text(Beat("Properties", "AndroidManifest.xml")), StringComparison.Ordinal);
    }

    [Fact]
    public void TheDinnerHourIsAskedOnItsOwnPath()
    {
        // Release E fix round: today's answer carries no dinner; the wrist asks beat/dinner after it, from the alarm and after a
        // restart, every ask bounded.
        var link = Code(Beat("ConstitutionLink.cs"));
        Assert.Contains("new DinnerAsk()", link, StringComparison.Ordinal);
        Assert.Contains("DinnerCheck.RunAsync(", Code(Beat("TodayActivity.cs")), StringComparison.Ordinal);
        Assert.Contains("AskDinnerAsync(", Code(Beat("DinnerCheck.cs")), StringComparison.Ordinal);
        Assert.DoesNotContain(".Dinner", Code(Beat("TodayActivity.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void TheEatingOutCardIsSilentAndNeverDuringASession()
    {
        // A28: one silent card. Its channel makes no sound and no buzz, the card itself is silenced as well, and the rule that
        // decides it is told whether a session is live. The alarm is inexact, so Beat asks for no exact-alarm permission.
        var alarm = Code(Beat("DinnerAlarm.cs"));
        Assert.Contains("WatchIdentity.BeatDinnerChannel", alarm, StringComparison.Ordinal);
        Assert.Contains("SetSound(null, null)", alarm, StringComparison.Ordinal);
        Assert.Contains("EnableVibration(false)", alarm, StringComparison.Ordinal);
        Assert.Contains("SetSilent(true)", alarm, StringComparison.Ordinal);
        Assert.Contains("SetWindow(", alarm, StringComparison.Ordinal);
        Assert.Contains("DinnerCard.AlarmWindow(", alarm, StringComparison.Ordinal);
        Assert.DoesNotContain("SetAndAllowWhileIdle", alarm, StringComparison.Ordinal);
        Assert.DoesNotContain("SetExact", alarm, StringComparison.Ordinal);
        Assert.DoesNotContain("Vibrat", alarm.Replace("EnableVibration(false)", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);

        var receiver = Code(Beat("DinnerCheckReceiver.cs"));
        Assert.Contains("[BroadcastReceiver(Name = WatchIdentity.BeatDinnerReceiverName, Exported = false)]", receiver, StringComparison.Ordinal);
        Assert.Contains("GoAsync()", receiver, StringComparison.Ordinal);
        Assert.Contains("DinnerCheck.RunAsync(", receiver, StringComparison.Ordinal);
        var check = Code(Beat("DinnerCheck.cs"));
        Assert.Contains("DinnerCard.Decide(", check, StringComparison.Ordinal);
        Assert.Contains("LiveSession.Current is not null", check, StringComparison.Ordinal);
        Assert.Contains("DinnerCard.After(", check, StringComparison.Ordinal);
    }

    [Fact]
    public void BeatsNamesAreFrozen()
    {
        // Registered names outlive a build: the launcher's shortcut, the system's record of the ear, the keystore's alias.
        Assert.Equal("com.storyworthtelling.constitution.beat.TodayActivity", WatchIdentity.BeatTodayActivityName);
        Assert.Equal("com.storyworthtelling.constitution.beat.SessionActivity", WatchIdentity.BeatSessionActivityName);
        Assert.Equal("com.storyworthtelling.constitution.beat.PhoneNearListener", WatchIdentity.BeatPhoneNearListenerName);
        Assert.Equal("beat-pending-seal", WatchIdentity.BeatPendingSealAlias);
        Assert.Equal("beat-pending", WatchIdentity.BeatPendingFolder);
        Assert.Equal("beatQuiet", WatchIdentity.BeatQuietPreferences);
        Assert.Equal("held", WatchIdentity.BeatQuietHeldKey);
        Assert.Equal("com.storyworthtelling.constitution.beat.SessionService", WatchIdentity.BeatSessionServiceName);
        Assert.Equal("beat-session", WatchIdentity.BeatSessionChannel);
        Assert.Equal(".live", WatchIdentity.BeatCheckpointSuffix);
        Assert.Equal([WatchIdentity.BeatTodayActivityName, WatchIdentity.BeatSessionActivityName], WatchIdentity.BeatComponents);
        Assert.All(WatchIdentity.BeatComponents.Append(WatchIdentity.BeatPhoneNearListenerName).Append(WatchIdentity.BeatSessionServiceName),
            name => Assert.StartsWith(WatchIdentity.BeatPackage + ".beat.", name, StringComparison.Ordinal));
    }

    [Fact]
    public void BeatIsConstitutionsPackage()
    {
        Assert.Contains($"<ApplicationId>{WatchIdentity.BeatPackage}</ApplicationId>", Text(Beat("Beat.Wear.csproj")), StringComparison.Ordinal);
        Assert.Matches($"<manifest\\b[^>]*\\spackage=\"{Regex.Escape(WatchIdentity.BeatPackage)}\"", Text(Beat("Properties", "AndroidManifest.xml")));
    }

    [Fact]
    public void BeatIsAWatchAppThatNeedsItsPhone()
    {
        var manifest = Text(Beat("Properties", "AndroidManifest.xml"));

        Assert.Contains("<uses-feature android:name=\"android.hardware.type.watch\" />", manifest, StringComparison.Ordinal);
        Assert.Contains("android:name=\"com.google.android.wearable.standalone\" android:value=\"false\"", manifest, StringComparison.Ordinal);
    }

    [Fact]
    public void BeatAsksForItsPermissionsAndNoLocation()
    {
        // The rest's end and Ease off (VIBRATE); the watch's Do Not Disturb during a set (ACCESS_NOTIFICATION_POLICY, granted by
        // hand); and, since D4, the heart (BODY_SENSORS up to Android 15, health.READ_HEART_RATE from Android 16, which replaces
        // it for an app that targets 36) and steps a minute (ACTIVITY_RECOGNITION) for Health Services. No location of any kind
        // (A23: distance, never a route); the beat/tempo permission is declared and requested in ContractPermissions.cs. Since
        // the release D fix round, part 2: the session's foreground service of type health (FOREGROUND_SERVICE and
        // FOREGROUND_SERVICE_HEALTH), its notification and Ongoing Activity (POST_NOTIFICATIONS, asked with the sensors), and the
        // wake lock that keeps the rest's end on time with the screen off and that ambient mode asks for (WAKE_LOCK).
        var manifest = Text(Beat("Properties", "AndroidManifest.xml"));
        var asked = Regex.Matches(manifest, @"<uses-permission android:name=""([^""]+)""")
            .Select(match => match.Groups[1].Value).Order(StringComparer.Ordinal).ToList();

        Assert.Equal(
            [
                "android.permission.ACCESS_NOTIFICATION_POLICY", "android.permission.ACTIVITY_RECOGNITION", "android.permission.BODY_SENSORS",
                "android.permission.FOREGROUND_SERVICE", "android.permission.FOREGROUND_SERVICE_HEALTH", "android.permission.POST_NOTIFICATIONS",
                "android.permission.RECEIVE_BOOT_COMPLETED", "android.permission.VIBRATE", "android.permission.WAKE_LOCK", "android.permission.health.READ_HEART_RATE",
            ],
            asked);
        Assert.Contains("<uses-permission android:name=\"android.permission.BODY_SENSORS\" android:maxSdkVersion=\"35\" />", manifest, StringComparison.Ordinal);
        Assert.DoesNotContain("LOCATION", manifest, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSensorsAreAskedOnTheScreenAndARefusalIsSaid()
    {
        var today = Code(Beat("TodayActivity.cs"));

        Assert.Contains("RequestPermissions(", today, StringComparison.Ordinal);
        Assert.Contains("OnRequestPermissionsResult(", today, StringComparison.Ordinal);
        Assert.Contains("HealthPlan.Trouble(", today, StringComparison.Ordinal);
        Assert.Contains("BeatWords.For(", Code(Beat("SessionActivity.cs")), StringComparison.Ordinal);
        Assert.Contains("\"android.permission.health.READ_HEART_RATE\"", Code(Beat("SensorAccess.cs")), StringComparison.Ordinal);
        Assert.Contains("Manifest.Permission.BodySensors", Code(Beat("SensorAccess.cs")), StringComparison.Ordinal);
        Assert.Contains("Manifest.Permission.ActivityRecognition", Code(Beat("SensorAccess.cs")), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(nameof(WatchIdentity.BeatTodayActivityName), "TodayActivity.cs")]
    [InlineData(nameof(WatchIdentity.BeatSessionActivityName), "SessionActivity.cs")]
    [InlineData(nameof(WatchIdentity.BeatPhoneNearListenerName), "PhoneNearListener.cs")]
    [InlineData(nameof(WatchIdentity.BeatSessionServiceName), "SessionService.cs")]
    public void EachBeatComponentIsRegisteredByItsName(string constant, string file)
    {
        Assert.Contains($"Name = WatchIdentity.{constant}", Code(Beat(file)), StringComparison.Ordinal);
    }

    [Fact]
    public void TodayIsTheOneWayIn()
    {
        var launchers = Sources().Where(path => Code(path).Contains("MainLauncher = true", StringComparison.Ordinal)).Select(Path.GetFileName).ToList();

        Assert.Equal(["TodayActivity.cs"], launchers);
        Assert.Contains("Exported = false", Code(Beat("SessionActivity.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void BeatFindsThePhoneByConstitutionsCapability()
    {
        var link = Code(Beat("ConstitutionLink.cs"));

        Assert.Contains("WatchIdentity.ConstitutionCapability", link, StringComparison.Ordinal);
        Assert.Contains("CapabilityClient.FilterReachable", link, StringComparison.Ordinal);
        Assert.Contains("RelayNodes.Choose(", link, StringComparison.Ordinal);
        Assert.Contains("BeatCodec.Encode(", link, StringComparison.Ordinal);
        Assert.Contains("BeatCodec.Decode(", link, StringComparison.Ordinal);

        // The ear that tries again when the phone comes near hears that capability's changes and nothing else.
        var near = Code(Beat("PhoneNearListener.cs"));
        Assert.Contains("CapabilityClient.ActionCapabilityChanged", near, StringComparison.Ordinal);
        Assert.Contains("DataPath = \"/\" + WatchIdentity.ConstitutionCapability", near, StringComparison.Ordinal);
        Assert.Contains("HandBackCue.PhoneNear", near, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryBeatDataLayerWaitIsBounded()
    {
        string[] calls = ["GetCapabilityAsync(", "SendMessageAsync("];
        var lines = Sources().SelectMany(path => Code(path).Split('\n').Select((line, index) => (Path: Path.GetFileName(path), Line: line, Number: index + 1))).ToList();

        var waits = lines.Where(entry => calls.Any(call => entry.Line.Contains(call, StringComparison.Ordinal))).ToList();
        var unbounded = waits.Where(entry => !entry.Line.Contains("BoundedAsync(", StringComparison.Ordinal)).Select(entry => $"{entry.Path}:{entry.Number}: {entry.Line.Trim()}").ToList();

        Assert.Equal(calls.Length, calls.Count(call => waits.Any(entry => entry.Line.Contains(call, StringComparison.Ordinal))));
        Assert.True(unbounded.Count == 0, "A Data Layer call waited for with no bound:\n" + string.Join("\n", unbounded));
        Assert.Contains("new OneEar(", Code(Beat("ConstitutionLink.cs")), StringComparison.Ordinal);
        Assert.Matches(@"BoundedAsync\([^\n]*RemoveListenerAsync\(this\)", Code(Beat("ConstitutionLink.cs")));
    }

    [Fact]
    public void BeatWaitsOffTheMainThread()
    {
        var calls = Sources().Where(OnTheMainThread)
            .SelectMany(path => Code(path).Split('\n').Where(line => Regex.IsMatch(line, @"\.(AskTodayAsync|HandBackAsync)\(")).Select(line => (Path: Path.GetFileName(path), Line: line)))
            .ToList();

        Assert.NotEmpty(calls);
        var onTheScreen = calls.Where(call => !call.Line.Contains("Task.Run(", StringComparison.Ordinal)).Select(call => $"{call.Path}: {call.Line.Trim()}").ToList();
        Assert.True(onTheScreen.Count == 0, "A Data Layer wait started on the main thread:\n" + string.Join("\n", onTheScreen));
    }

    [Fact]
    public void AFinishedSessionIsSealedInAppPrivateStorage()
    {
        // A29: the session is the one Body record the watch keeps, and only until Constitution has it. It outlives the process
        // in the app's own files, sealed under a key the keystore holds and never hands out.
        var pending = Code(Beat("PendingSessions.cs"));
        foreach (var call in new[] { "\"AndroidKeyStore\"", "\"AES/GCM/NoPadding\"", "WatchIdentity.BeatPendingSealAlias", "WatchIdentity.BeatPendingFolder", "FilesDir", "BeatCodec.Encode(", "BeatCodec.Decode(" })
        {
            Assert.Contains(call, pending, StringComparison.Ordinal);
        }
        foreach (var call in new[] { "ExternalFilesDir", "ExternalStorage", "CacheDir", "GetSharedPreferences" })
        {
            Assert.DoesNotContain(call, pending, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ASessionIsLetGoOnlyOnKept()
    {
        // The one place a held session is deleted is where Constitution's kept answer is matched to it (A29).
        var removing = Sources().Where(path => Regex.IsMatch(Code(path), @"PendingSessions\.\w+\.Remove\(|\bpending\.Remove\(")).Select(Path.GetFileName).ToList();

        Assert.Equal(["HandBack.cs"], removing);
        var handBack = Code(Beat("HandBack.cs"));
        Assert.Matches(@"SessionKept[\s\S]*\.Remove\(", handBack);
    }

    [Fact]
    public void NothingElseOfTheBodyIsWrittenDown()
    {
        // Today's answer is held in memory (TodayHold); the only other thing kept is whether Beat turned on Do Not Disturb.
        string[] writes = ["File.Write", "OpenFileOutput", "FileOutputStream", "GetSharedPreferences", "Edit()", "SQLite", "Room"];
        var writers = Sources()
            .Where(path => writes.Any(call => Code(path).Contains(call, StringComparison.Ordinal)))
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(["DinnerAlarm.cs", "PendingSessions.cs", "QuietHold.cs"], writers);
        Assert.DoesNotContain("BeatSession", Code(Beat("QuietHold.cs")), StringComparison.Ordinal);

        // Chunk E2: the eating-out card remembers only the day it was last shown, so it comes once a day at most.
        var dinner = Code(Beat("DinnerAlarm.cs"));
        Assert.DoesNotContain("BeatSession", dinner, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(dinner, @"\.PutString\("));
        Assert.Contains("WatchIdentity.BeatDinnerShownKey", dinner, StringComparison.Ordinal);
    }

    [Fact]
    public void BeatBuzzesOnlyTheRestsEndAndEaseOff()
    {
        // WD §7, O4, A24: the rest's own buzz, and Ease off, the strongest shape, which sounds through a set's Do Not Disturb as a
        // request to talk does. A text's buzz is Dash's.
        var buzzes = Regex.Matches(AllCode(), @"WatchBuzz\.Play\([^;]*").Select(match => match.Value).ToList();

        Assert.Equal(2, buzzes.Count);
        Assert.Single(buzzes, buzz => buzz.Contains("WatchTokens.Haptics.RestEnd", StringComparison.Ordinal));
        var easeOff = Assert.Single(buzzes, buzz => buzz.Contains("WatchTokens.Haptics.EaseOff", StringComparison.Ordinal));
        Assert.Contains("BuzzUsage.CommunicationRequest", easeOff, StringComparison.Ordinal);
        Assert.DoesNotContain("Vibrator", AllCode(), StringComparison.Ordinal);
        Assert.DoesNotContain("Toast", AllCode(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheSessionScreenIsAmbientAndTapsAnywhere()
    {
        // Release D fix round, part 2: the screen no longer keeps the watch awake; the session's service does the work, and the
        // screen goes to ambient mode (AmbientLifecycleObserver) rather than the watch face when the wrist drops.
        var session = Code(Beat("SessionActivity.cs"));

        Assert.DoesNotContain("KeepScreenOn", session, StringComparison.Ordinal);
        Assert.Contains(": ComponentActivity", session, StringComparison.Ordinal);
        Assert.Contains("AmbientLifecycleObserverKt.AmbientLifecycleObserver(", session, StringComparison.Ordinal);
        Assert.Contains("Lifecycle.AddObserver(", session, StringComparison.Ordinal);
        Assert.Contains("OnUpdateAmbient()", session, StringComparison.Ordinal);
        Assert.Contains("<uses-library android:name=\"com.google.android.wearable\" android:required=\"false\" />", Text(Beat("Properties", "AndroidManifest.xml")), StringComparison.Ordinal);
        Assert.Contains("SessionScreen.Set(", session, StringComparison.Ordinal);
        Assert.Contains("SessionScreen.Rest(", session, StringComparison.Ordinal);
        Assert.Contains("new UndoRingView(", session, StringComparison.Ordinal);
        Assert.Contains("QuietSets.Decide(", Code(Beat("QuietHold.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void BeatCarriesPlexMonoAndItsIcon()
    {
        var project = Text(Beat("Beat.Wear.csproj"));
        foreach (var weight in new[] { "Regular", "Medium", "SemiBold" })
        {
            Assert.Matches($@"<AndroidAsset\s+Include=""\.\.\\Fonts\\IBMPlexMono-{weight}\.ttf""\s+Link=""Assets\\fonts\\IBMPlexMono-{weight}\.ttf""\s*/>", project);
        }
        foreach (var density in new[] { "mdpi", "hdpi", "xhdpi", "xxhdpi", "xxxhdpi" })
        {
            Assert.True(File.Exists(Beat("Resources", $"mipmap-{density}", "ic_launcher.png")), $"Beat has no {density} icon.");
        }
        Assert.Contains("Icon = \"@mipmap/ic_launcher\"", AllCode(), StringComparison.Ordinal);
    }

    [Fact]
    public void BeatReadsHealthServicesAndNamesConcurrentFuturesItself()
    {
        // D4 (W-7.1.1, A64): the binding at the central pin, and Concurrent.Futures named beside it, since the binding reaches it
        // only through Concurrent.Futures.Ktx's exact range, which the central version sits outside (the 17 Nov trap).
        var project = Text(Beat("Beat.Wear.csproj"));

        Assert.Contains("<PackageReference Include=\"Xamarin.AndroidX.Health.ServicesClient\" />", project, StringComparison.Ordinal);
        Assert.Contains("<PackageReference Include=\"Xamarin.AndroidX.Concurrent.Futures\" />", project, StringComparison.Ordinal);
    }

    [Fact]
    public void TheExerciseKeepsNoRoute()
    {
        // A23: Health Services is told GPS is off, and no location data type is ever asked for.
        var health = Code(Beat("HealthSession.cs"));

        Assert.Contains("SetIsGpsEnabled(false)", health, StringComparison.Ordinal);
        Assert.Contains("SetIsAutoPauseAndResumeEnabled(false)", health, StringComparison.Ordinal);
        Assert.Contains("HealthPlan.For(", health, StringComparison.Ordinal);
        Assert.DoesNotContain("DataType.Location", AllCode(), StringComparison.Ordinal);
        Assert.DoesNotContain("LocationData", AllCode(), StringComparison.Ordinal);
    }

    [Fact]
    public void EveryHealthServicesWaitIsBounded()
    {
        // Health Services answers through a ListenableFuture; each is waited for at most its share, never on the main thread.
        var lines = Sources().SelectMany(path => Code(path).Split('\n').Select((line, index) => (Path: Path.GetFileName(path), Line: line, Number: index + 1))).ToList();
        string[] calls = ["CapabilitiesAsync", "CurrentExerciseInfoAsync", "StartExerciseAsync", "EndExerciseAsync", "ClearUpdateCallbackAsync"];

        var waits = lines.Where(entry => calls.Any(call => entry.Line.Contains(call, StringComparison.Ordinal))).ToList();
        var unbounded = waits.Where(entry => !entry.Line.Contains("HealthWaitAsync(", StringComparison.Ordinal)).Select(entry => $"{entry.Path}:{entry.Number}: {entry.Line.Trim()}").ToList();

        Assert.Equal(calls.Length, calls.Count(call => waits.Any(entry => entry.Line.Contains(call, StringComparison.Ordinal))));
        Assert.True(unbounded.Count == 0, "A Health Services call waited for with no bound:\n" + string.Join("\n", unbounded));
        Assert.Contains("BeatWaits.Health", Code(Beat("HealthSession.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void ReadingsArriveOnTheScreensThread()
    {
        // The session's readings, its Ease off and its tempo are the screen's: Health Services calls back on the main executor.
        var health = Code(Beat("HealthSession.cs"));

        Assert.Contains("SetUpdateCallback(ContextCompat.GetMainExecutor(", health, StringComparison.Ordinal);
        Assert.Contains("IExerciseUpdateCallback", health, StringComparison.Ordinal);
    }

    [Fact]
    public void HealthServicesIsStartedOffTheMainThread()
    {
        var calls = Sources().Where(OnTheMainThread)
            .SelectMany(path => Code(path).Split('\n').Where(line => Regex.IsMatch(line, @"HealthSession\.(StartAsync|EndLeftOverAsync)\(|\.EndAsync\(")).Select(line => (Path: Path.GetFileName(path), Line: line)))
            .ToList();

        Assert.NotEmpty(calls);
        var onTheScreen = calls.Where(call => !call.Line.Contains("Task.Run(", StringComparison.Ordinal)).Select(call => $"{call.Path}: {call.Line.Trim()}").ToList();
        Assert.True(onTheScreen.Count == 0, "A Health Services wait started on the main thread:\n" + string.Join("\n", onTheScreen));
    }

    [Fact]
    public void TheIdsAreNotCopiedIntoBeat()
    {
        var copied = Sources()
            .SelectMany(path => Code(path).Split('\n').Where(line => line.Contains("\"/beat/", StringComparison.Ordinal) || line.Contains("\"constitution-beat\"", StringComparison.Ordinal)
                || line.Contains("\"com.storyworthtelling.", StringComparison.Ordinal)).Select(line => $"{Path.GetFileName(path)}: {line.Trim()}"))
            .ToList();

        Assert.True(copied.Count == 0, "Use WatchIdentity rather than a copy:\n" + string.Join("\n", copied));
    }

    [Fact]
    public void TheSensorsAskedForAreThePlansOneAnswer()
    {
        // Release D fix round: the session and the exercise ask HealthPlan.Allowed, from both permissions' answers, rather than
        // each reading one "what is missing" word its own way.
        Assert.Contains("HealthPlan.Allowed(", Code(Beat("LiveSession.cs")), StringComparison.Ordinal);
        var health = Code(Beat("HealthSession.cs"));
        Assert.Contains("session.Allowed.Contains", health, StringComparison.Ordinal);
        Assert.DoesNotContain("private static bool Allowed(", health, StringComparison.Ordinal);
    }

    [Fact]
    public void AStartThatFailsIsEndedAndItsCallbackCleared()
    {
        // A start past its wait may still have started: the catch ends the exercise and clears the callback, each wait bounded.
        var health = Code(Beat("HealthSession.cs"));
        var start = health[health.IndexOf("StartExerciseAsync(config)", StringComparison.Ordinal)..];
        var caught = start[start.IndexOf("catch (Exception failure)", StringComparison.Ordinal)..];
        caught = caught[..caught.IndexOf("return new HealthStart(null", StringComparison.Ordinal)];

        Assert.Contains("AbandonStartAsync(", caught, StringComparison.Ordinal);
        var abandon = health[health.IndexOf("private static async Task AbandonStartAsync(", StringComparison.Ordinal)..];
        abandon = abandon[..abandon.IndexOf("\n    }", StringComparison.Ordinal)];
        Assert.Contains("HealthWaitAsync(context, client.EndExerciseAsync(), BeatWaits.Health)", abandon, StringComparison.Ordinal);
        Assert.Contains("ClearAsync(context, client, callback)", abandon, StringComparison.Ordinal);
    }

    [Fact]
    public void AHeldSessionIsLetGoOnlyWhenItCanNeverOpen()
    {
        // Release D fix round: a keystore that stumbles once used to delete the only copy of a session.
        var pending = Code(Beat("PendingSessions.cs"));
        Assert.Contains("HeldOpenings.Failed(failure.GetType().Name)", pending, StringComparison.Ordinal);
        Assert.Contains("HeldOpenings.Decoded(", pending, StringComparison.Ordinal);

        var handBack = Code(Beat("HandBack.cs"));
        Assert.Contains("HeldOpenings.LetGo(", handBack, StringComparison.Ordinal);
        Assert.Contains("BeatWristEvent.NotOpenedYet", handBack, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSessionLivesInAForegroundServiceOfTypeHealth()
    {
        // Release D fix round, part 2: the session's live work runs in a service of type health, foreground when the heart or the
        // steps are granted (the platform's own prerequisite), shown on the watch face as an Ongoing Activity, and kept awake by a
        // wake lock bounded by the longest session.
        var service = Code(Beat("SessionService.cs"));

        Assert.Contains("[Service(Name = WatchIdentity.BeatSessionServiceName, Exported = false, ForegroundServiceType = ForegroundService.TypeHealth)]", service, StringComparison.Ordinal);
        Assert.Contains("SessionKeep.CanBeForeground(", service, StringComparison.Ordinal);
        Assert.Matches(@"StartForeground\([^;]*ForegroundService\.TypeHealth\)", service);
        Assert.Contains("new OngoingActivity.Builder(", service, StringComparison.Ordinal);
        Assert.Contains(".Apply(", service, StringComparison.Ordinal);
        Assert.Contains("WatchIdentity.BeatSessionChannel", service, StringComparison.Ordinal);
        Assert.Contains("NewWakeLock(", service, StringComparison.Ordinal);
        Assert.Contains("Acquire((long)BeatLimits.Session.TotalMilliseconds)", service, StringComparison.Ordinal);
        Assert.Contains("SessionService.Begin(", Code(Beat("TodayActivity.cs")), StringComparison.Ordinal);
        Assert.Contains("StartForegroundService(", service, StringComparison.Ordinal);
        Assert.Contains("<PackageReference Include=\"Xamarin.AndroidX.Wear.Ongoing\" />", Text(Beat("Beat.Wear.csproj")), StringComparison.Ordinal);
        Assert.Contains("<PackageReference Include=\"Xamarin.AndroidX.Wear\" />", Text(Beat("Beat.Wear.csproj")), StringComparison.Ordinal);
    }

    [Fact]
    public void TheServiceOwnsTheTickAndTheReadingsAndTheScreenOnlyDraws()
    {
        // The rest's buzz, the gap in readings, the beat told to Wave, Ease off and Health Services' callback are the service's:
        // a screen that goes away no longer stops them.
        var service = Code(Beat("SessionService.cs"));
        var screen = Code(Beat("SessionActivity.cs"));

        foreach (var call in new[] { "Run.Tick(", "Readings.Look(", "Courier.Tell(", "WatchBuzz.Play(", "HealthSession.StartAsync(", "HandBack.FinishAsync(" })
        {
            Assert.Contains(call, service, StringComparison.Ordinal);
            Assert.DoesNotContain(call, screen, StringComparison.Ordinal);
        }
        Assert.Contains("SessionKeep.Ticker(", service, StringComparison.Ordinal);
        Assert.Contains("SessionKeep.Overdue(", service, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLiveSessionIsCheckpointedEveryMinuteAndWhenItsServiceStops()
    {
        var service = Code(Beat("SessionService.cs"));
        var pending = Code(Beat("PendingSessions.cs"));
        var handBack = Code(Beat("HandBack.cs"));

        Assert.Contains("SessionCheckpoints.Due(", service, StringComparison.Ordinal);
        Assert.Contains(".PutCheckpoint(", service, StringComparison.Ordinal);
        var destroy = service[service.IndexOf("public override void OnDestroy()", StringComparison.Ordinal)..];
        Assert.Contains("Checkpoint(", destroy, StringComparison.Ordinal);

        // Sealed as a finished session is, under its own suffix, so it is never mistaken for one before it is recovered.
        Assert.Contains("WatchIdentity.BeatCheckpointSuffix", pending, StringComparison.Ordinal);
        Assert.Contains("public void PutCheckpoint(", pending, StringComparison.Ordinal);

        // Recovered on the next open, as a stopped session under the same id; let go once handed back normally.
        Assert.Contains("SessionCheckpoints.Recover(", handBack, StringComparison.Ordinal);
        Assert.Contains(".Promote(", handBack, StringComparison.Ordinal);
        var finish = handBack[handBack.IndexOf("FinishAsync(", StringComparison.Ordinal)..handBack.IndexOf("RetryAsync(", StringComparison.Ordinal)];
        Assert.Contains(".RemoveCheckpoint(", finish, StringComparison.Ordinal);
        Assert.Contains(".Finished(", finish, StringComparison.Ordinal);

        var letting = Sources().Where(path => Regex.IsMatch(Code(path), @"\.(RemoveCheckpoint|Promote)\(")).Select(Path.GetFileName).ToList();
        Assert.Equal(["HandBack.cs"], letting);
    }

    [Fact]
    public void DoNotDisturbIsLetGoWhenASessionIsAbandoned()
    {
        // Release D fix round, part 2: a set left too long, a service that stops mid-session and Today finding a live session no
        // service keeps all put Do Not Disturb back; Today's resume no longer skips it while a session is live.
        var service = Code(Beat("SessionService.cs"));
        Assert.Contains("SessionKeep.SetIdle(", service, StringComparison.Ordinal);
        var destroy = service[service.IndexOf("public override void OnDestroy()", StringComparison.Ordinal)..];
        Assert.Contains("QuietHold.Moved(this, false)", destroy, StringComparison.Ordinal);

        var today = Code(Beat("TodayActivity.cs"));
        Assert.Contains("TodayResume.Decide(", today, StringComparison.Ordinal);
        Assert.Contains("QuietHold.Moved(this, step.QuietInSet)", today, StringComparison.Ordinal);
        var resume = today[today.IndexOf("protected override void OnResume()", StringComparison.Ordinal)..];
        Assert.True(
            resume.IndexOf("QuietHold.Moved(", StringComparison.Ordinal) < resume.IndexOf("StartActivity(", StringComparison.Ordinal),
            "Today's resume says Do Not Disturb before it hands back to the session.");
    }

    [Fact]
    public void BeatsLogIsHeldInMemoryAndToldToConstitutionWhenThePhoneIsNear()
    {
        // Release D fix round, part 2, Wave's pattern: every line BeatLog writes is also held in a ring in memory, never on disk,
        // and one paced batch goes to Constitution on its own path when the phone is near; a batch that doesn't land is counted.
        var log = Code(Beat("BeatLog.cs"));
        var relay = Code(Beat("BeatLogRelay.cs"));

        Assert.Contains("new WristLogRing(", relay, StringComparison.Ordinal);
        Assert.Contains("BeatLogRelay.Held.Add(", log, StringComparison.Ordinal);
        Assert.Contains("RelayPace.Due(", relay, StringComparison.Ordinal);
        Assert.Contains("BeatLogCodec.Encode(", relay, StringComparison.Ordinal);
        Assert.Contains("WatchIdentity.BeatLogPath", relay, StringComparison.Ordinal);
        Assert.Contains("TellNearAsync(", relay, StringComparison.Ordinal);
        Assert.Contains(".Lost(", relay, StringComparison.Ordinal);
        Assert.Contains("IsNearby", Code(Beat("ConstitutionLink.cs")), StringComparison.Ordinal);
        Assert.DoesNotContain("File.", relay, StringComparison.Ordinal);
        Assert.DoesNotContain("GetSharedPreferences", relay, StringComparison.Ordinal);

        // A failure's frames hold offsets and a build's id: the ring keeps the line and the failure's types only.
        var holding = log[log.IndexOf("private static void Hold(", StringComparison.Ordinal)..];
        Assert.DoesNotContain(".StackTrace", holding, StringComparison.Ordinal);
        Assert.Contains("Types(failure)", log, StringComparison.Ordinal);
    }
}
