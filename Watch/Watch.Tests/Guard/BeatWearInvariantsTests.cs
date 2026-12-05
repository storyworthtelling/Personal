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
        Assert.Equal([WatchIdentity.BeatTodayActivityName, WatchIdentity.BeatSessionActivityName], WatchIdentity.BeatComponents);
        Assert.All(WatchIdentity.BeatComponents.Append(WatchIdentity.BeatPhoneNearListenerName),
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
    public void BeatAsksForTwoPermissions()
    {
        // The rest's end and Ease off (VIBRATE), and the watch's Do Not Disturb during a set (ACCESS_NOTIFICATION_POLICY, which
        // the owner grants by hand). No sensor yet: live heart rate comes with Health Services in D4.
        var asked = Regex.Matches(Text(Beat("Properties", "AndroidManifest.xml")), @"<uses-permission android:name=""([^""]+)""")
            .Select(match => match.Groups[1].Value).Order(StringComparer.Ordinal).ToList();

        Assert.Equal(["android.permission.ACCESS_NOTIFICATION_POLICY", "android.permission.VIBRATE"], asked);
    }

    [Theory]
    [InlineData(nameof(WatchIdentity.BeatTodayActivityName), "TodayActivity.cs")]
    [InlineData(nameof(WatchIdentity.BeatSessionActivityName), "SessionActivity.cs")]
    [InlineData(nameof(WatchIdentity.BeatPhoneNearListenerName), "PhoneNearListener.cs")]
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
        var calls = Sources().Where(path => Path.GetFileName(path).EndsWith("Activity.cs", StringComparison.Ordinal))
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

        Assert.Equal(["PendingSessions.cs", "QuietHold.cs"], writers);
        Assert.DoesNotContain("BeatSession", Code(Beat("QuietHold.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void BeatBuzzesOnlyTheRestsEnd()
    {
        // WD §7, O4: the rest's own buzz is Beat's in D3. Ease off waits on live heart rate (D4); a text's buzz is Dash's.
        var buzzes = Regex.Matches(AllCode(), @"WatchBuzz\.Play\([^;]*").Select(match => match.Value).ToList();

        Assert.NotEmpty(buzzes);
        Assert.All(buzzes, buzz => Assert.Contains("WatchTokens.Haptics.RestEnd", buzz, StringComparison.Ordinal));
        Assert.DoesNotContain("Vibrator", AllCode(), StringComparison.Ordinal);
        Assert.DoesNotContain("Toast", AllCode(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheSessionScreenStaysOnAndTapsAnywhere()
    {
        var session = Code(Beat("SessionActivity.cs"));

        Assert.Contains("WindowManagerFlags.KeepScreenOn", session, StringComparison.Ordinal);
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
    public void BeatReachesNoHealthServicesYet()
    {
        // D4 brings Health Services; D3 must not pull its alpha binding in early (A64, the transitive-pinning trap).
        Assert.DoesNotContain("Health.ServicesClient", Text(Beat("Beat.Wear.csproj")), StringComparison.Ordinal);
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
}
