using System.Text.RegularExpressions;
using Watch.Domain;

namespace Watch.Tests.Guard;

/// <summary>
/// Plan §4 for Wave (P14 release C, chunk C1): its Data Layer paths, Score's half (the capabilities, the listener's registered
/// name) and Wave's first piece on the watch, the sign-in check (A83). As in <see cref="WatchInvariantsTests"/>, the values
/// are typed out as literals: the guard exists to notice one moving.
/// </summary>
public class WaveInvariantsTests
{
    private static readonly string[] ExpectedWavePaths =
        ["/wave/queue", "/wave/position", "/wave/remote", "/wave/signals", "/wave/settings", "/wave/library", "/wave/art"];

    private static string Wave(params string[] parts) => Path.Combine([WatchFiles.RepoRoot(), "Watch", "Wave.Wear", .. parts]);

    private static string Text(string path)
    {
        Assert.True(File.Exists(path), $"{Path.GetRelativePath(WatchFiles.RepoRoot(), path)} isn’t there.");
        return File.ReadAllText(path);
    }

    private static string Code(string path) => Regex.Replace(Text(path), @"///.*|//.*", string.Empty);

    private static IEnumerable<string> WaveSources() =>
        Directory.Exists(Wave())
            ? Directory.EnumerateFiles(Wave(), "*.cs", SearchOption.AllDirectories).Where(path => !WatchFiles.IsBuildOutput(path))
            : [];

    private static string WaveCode()
    {
        var sources = WaveSources().ToList();
        Assert.True(sources.Count > 0, "Watch/Wave.Wear has no sources.");
        return string.Join("\n", sources.Select(Code));
    }

    // ---- the paths (plan §2.5) ----

    [Fact]
    public void WavePathsAreFrozen()
    {
        // Score's listener and Wave will each hear only the paths they name (P14 C1).
        Assert.Equal("/wave/queue", WatchIdentity.WaveQueuePath);
        Assert.Equal("/wave/position", WatchIdentity.WavePositionPath);
        Assert.Equal("/wave/remote", WatchIdentity.WaveRemotePath);
        Assert.Equal("/wave/signals", WatchIdentity.WaveSignalsPath);
        Assert.Equal("/wave/settings", WatchIdentity.WaveSettingsPath);
        Assert.Equal("/wave/library", WatchIdentity.WaveLibraryPath);
        Assert.Equal("/wave/art", WatchIdentity.WaveArtPath);
        Assert.Equal(ExpectedWavePaths, WatchIdentity.WavePaths);
    }

    [Fact]
    public void EveryWavePathIsItsOwn()
    {
        Assert.Equal(WatchIdentity.WavePaths.Count, WatchIdentity.WavePaths.Distinct(StringComparer.Ordinal).Count());
        Assert.All(WatchIdentity.WavePaths, path => Assert.StartsWith("/wave/", path, StringComparison.Ordinal));
        string[] others = [.. WatchIdentity.DashPaths, WatchIdentity.GoogleKeysPath, WatchIdentity.UpdateApkPath, WatchIdentity.UpdateInstalledPath];
        Assert.DoesNotContain(WatchIdentity.WavePaths, path => others.Contains(path));
    }

    [Fact]
    public void TheSourcePathIsFrozenAndApart()
    {
        // P14 C2: the one path where an owned track or an episode is to be fetched from crosses, apart from the screens'.
        Assert.Equal("/wave/source", WatchIdentity.WaveSourcePath);
        Assert.DoesNotContain(WatchIdentity.WaveSourcePath, WatchIdentity.WavePaths);
        string[] others = [.. WatchIdentity.DashPaths, WatchIdentity.GoogleKeysPath, WatchIdentity.UpdateApkPath, WatchIdentity.UpdateInstalledPath];
        Assert.DoesNotContain(WatchIdentity.WaveSourcePath, others);
    }

    [Fact]
    public void ScoresHalfIsFrozen()
    {
        // Play services delivers to Score's listener by its registered name, and each end finds the other by its capability.
        Assert.Equal("com.storyworthtelling.focusphone.audio.WaveListener", WatchIdentity.WaveListenerName);
        Assert.StartsWith(WatchIdentity.WavePackage + ".", WatchIdentity.WaveListenerName, StringComparison.Ordinal);
        Assert.Equal("score-player", WatchIdentity.ScoreCapability);
        Assert.Equal("wave-wrist", WatchIdentity.WaveCapability);
        string[] capabilities = [WatchIdentity.InstallerCapability, WatchIdentity.PostCapability, WatchIdentity.DashCapability, WatchIdentity.ScoreCapability, WatchIdentity.WaveCapability];
        Assert.Equal(capabilities.Length, capabilities.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void TheSignInChecksNameIsFrozen()
    {
        Assert.Equal("com.storyworthtelling.focusphone.audio.wave.SignInCheckActivity", WatchIdentity.WaveSignInCheckName);
        Assert.StartsWith(WatchIdentity.WavePackage + ".wave.", WatchIdentity.WaveSignInCheckName, StringComparison.Ordinal);
    }

    // ---- Wave on the watch (C1: the sign-in check alone) ----

    [Fact]
    public void WaveIsScoresPackage()
    {
        // PC1: the Data Layer delivers only between apps of one package and one signature; and Score's OAuth client, keyed by
        // the same package and signature, is the one the watch's own account answers (A83).
        Assert.Contains($"<ApplicationId>{WatchIdentity.WavePackage}</ApplicationId>", Text(Wave("Wave.Wear.csproj")), StringComparison.Ordinal);
        Assert.Matches($"<manifest\\b[^>]*\\spackage=\"{Regex.Escape(WatchIdentity.WavePackage)}\"", Text(Wave("Properties", "AndroidManifest.xml")));
    }

    [Fact]
    public void WaveIsAWatchApp()
    {
        var manifest = Text(Wave("Properties", "AndroidManifest.xml"));

        Assert.Contains("<uses-feature android:name=\"android.hardware.type.watch\" />", manifest, StringComparison.Ordinal);
        // Standalone: its own music plays with the phone off (A15, A83).
        Assert.Contains("android:name=\"com.google.android.wearable.standalone\" android:value=\"true\"", manifest, StringComparison.Ordinal);
    }

    [Fact]
    public void WaveAsksOnlyForWhatPlayingNeeds()
    {
        // P14 C3: the network to stream over (A17), a foreground media service to keep playing with the screen off, and the
        // wake lock the player holds the network with; and (P14 C5) the step counter's permission, for cadence tempo. Nothing
        // else: no body sensors, no storage, no location, no contacts.
        var manifest = Regex.Replace(Text(Wave("Properties", "AndroidManifest.xml")), "<!--.*?-->", string.Empty, RegexOptions.Singleline);
        var asked = Regex.Matches(manifest, @"<uses-permission android:name=""([^""]+)""").Select(match => match.Groups[1].Value).Order().ToList();

        Assert.Equal(
            ["android.permission.ACTIVITY_RECOGNITION", "android.permission.FOREGROUND_SERVICE", "android.permission.FOREGROUND_SERVICE_MEDIA_PLAYBACK", "android.permission.INTERNET", "android.permission.WAKE_LOCK"],
            asked);
    }

    [Fact]
    public void TheSignInCheckIsRegisteredByItsName()
    {
        var code = WaveCode();

        Assert.Contains("Activity(Name = WatchIdentity.WaveSignInCheckName", code, StringComparison.Ordinal);
        // adb starts it from outside the app, so it is exported; it has no filter, so nothing else finds it.
        Assert.Matches(@"Activity\(Name = WatchIdentity\.WaveSignInCheckName,[^)]*Exported = true", code);
    }

    [Fact]
    public void TheSignInCheckHasNoLauncherEntry()
    {
        // The check stays adb's (C1); Now playing is the one launcher entry (C3).
        var code = WaveCode();
        var check = Code(Wave("SignInCheckActivity.cs"));

        Assert.DoesNotContain("MainLauncher", check, StringComparison.Ordinal);
        Assert.DoesNotContain("IntentFilter", check, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(code, @"MainLauncher = true"));
        Assert.DoesNotContain("CategoryLauncher", code, StringComparison.Ordinal);
        // The player's filter, (P14 C5) the tile's, which the system binds a tile by, and (P14 D4) beat/tempo's receiver.
        Assert.Equal(
            ["[IntentFilter([\"androidx.media3.session.MediaSessionService\"])]", "[IntentFilter([TileService.ActionBindTileProvider])]", "[IntentFilter([WatchIdentity.BeatTempoAction])]"],
            Regex.Matches(code, @"\[IntentFilter\(.*?\)\]").Select(match => match.Value).Order(StringComparer.Ordinal));
        Assert.DoesNotContain("android.intent.category.LAUNCHER", Text(Wave("Properties", "AndroidManifest.xml")), StringComparison.Ordinal);
    }

    // ---- the player (P14 C3) ----

    [Fact]
    public void ThePlayersNamesAreFrozen()
    {
        Assert.Equal("com.storyworthtelling.focusphone.audio.wave.NowPlayingActivity", WatchIdentity.WaveNowPlayingName);
        Assert.Equal("com.storyworthtelling.focusphone.audio.wave.WavePlayerService", WatchIdentity.WavePlayerName);
        Assert.StartsWith(WatchIdentity.WavePackage + ".wave.", WatchIdentity.WaveNowPlayingName, StringComparison.Ordinal);
        Assert.StartsWith(WatchIdentity.WavePackage + ".wave.", WatchIdentity.WavePlayerName, StringComparison.Ordinal);
    }

    [Fact]
    public void NowPlayingIsTheHomeScreen()
    {
        // A19: the home screen is Now playing; it carries the icon FaceStudio draws.
        var code = Code(Wave("NowPlayingActivity.cs"));

        Assert.Matches(@"Activity\(Name = WatchIdentity\.WaveNowPlayingName,[^)]*MainLauncher = true", code);
        Assert.Matches(@"Activity\(Name = WatchIdentity\.WaveNowPlayingName,[^)]*Icon = ""@mipmap/ic_launcher""", code);
        Assert.Contains("Icon = \"@mipmap/ic_launcher\"", Regex.Match(WaveCode(), @"assembly: Application\([^\]]*").Value, StringComparison.Ordinal);
    }

    [Fact]
    public void WaveCarriesItsIcon()
    {
        foreach (var density in new[] { "mdpi", "hdpi", "xhdpi", "xxhdpi", "xxxhdpi" })
        {
            Assert.True(File.Exists(Wave("Resources", $"mipmap-{density}", "ic_launcher.png")), $"Wave has no {density} icon.");
        }
    }

    [Fact]
    public void ThePlayerIsAMediaSessionUnderItsFrozenName()
    {
        // Headphones' buttons and the system's own controls reach a media session (W-6.1.2); a foreground media service keeps
        // it playing with the screen off. Move the class and the session is found by nothing.
        var code = Code(Wave("WavePlayerService.cs"));

        Assert.Matches(@"Service\(Name = WatchIdentity\.WavePlayerName,[^)]*ForegroundServiceType = ForegroundService\.TypeMediaPlayback", code);
        Assert.Contains("[IntentFilter([\"androidx.media3.session.MediaSessionService\"])]", code, StringComparison.Ordinal);
        Assert.Matches(@"class WavePlayerService\s*:\s*MediaSessionService\b", code);
        Assert.Contains("new MediaSession.Builder(", code, StringComparison.Ordinal);
    }

    [Fact]
    public void WaveAdvertisesItsCapability()
    {
        // So Score can find the wrist (C1's WaveCapability), as Dash advertises dash-wrist.
        var wear = Text(Wave("Resources", "values", "wear.xml"));

        Assert.Contains("<string-array name=\"android_wear_capabilities\" translatable=\"false\">", wear, StringComparison.Ordinal);
        Assert.Contains($"<item>{WatchIdentity.WaveCapability}</item>", wear, StringComparison.Ordinal);
    }

    [Fact]
    public void NothingIsWrittenToDisk()
    {
        // A17: everything streams, nothing downloads. Wave opens no file to write audio to and calls no cache API: the
        // player's look-ahead is its own memory (WaveBuffer), and nothing it fetched outlives the process.
        var code = WaveCode();

        foreach (var writer in new[]
        {
            "SimpleCache", "CacheDataSource", "CacheWriter", "CacheDir", "ExternalCacheDir", "DownloadManager", "DownloadService", "DownloadHelper",
            "StandaloneDatabaseProvider", "DatabaseProvider", "FileDataSource", "DefaultDataSource", "RandomAccessFile", "FileStream", "File.Create",
            "File.Open", "File.Write", "OpenFileOutput", "FileOutputStream", "Java.IO.File", "FilesDir", "GetExternalFilesDir", "MediaStore",
            "GetSharedPreferences", "PreferenceManager", "OpenOrCreateDatabase", "SQLiteDatabase", "SQLiteOpenHelper",
        })
        {
            Assert.DoesNotContain(writer, code, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ThePlayerFetchesOverHttpAlone()
    {
        // The player's every byte comes through one resolving HTTP factory (the HTTP seam adds the token), never the default
        // source that also reads files and content addresses.
        var code = Code(Wave("WavePlayerService.cs"));

        Assert.Contains("new DefaultHttpDataSource.Factory()", code, StringComparison.Ordinal);
        Assert.Contains("new ResolvingDataSource.Factory(", code, StringComparison.Ordinal);
        Assert.Contains("new WaveResolver(", code, StringComparison.Ordinal);
        Assert.Matches(@"new DefaultMediaSourceFactory\((?!this\b|context\b|Context\b|ApplicationContext\b)\w+\)", code);
        Assert.Contains("SetConnectTimeoutMs((int)WaveWaits.Fetch.TotalMilliseconds)", code, StringComparison.Ordinal);
        Assert.Contains("SetReadTimeoutMs((int)WaveWaits.Fetch.TotalMilliseconds)", code, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLookAheadIsTheBudget()
    {
        // Prefetch the next item's start only (A17): a minute ahead, eight mebibytes, the item and the next alone.
        var code = Code(Wave("WavePlayerService.cs"));

        Assert.Contains("SetTargetBufferBytes(WaveBuffer.Bytes)", code, StringComparison.Ordinal);
        Assert.Contains("SetPrioritizeTimeOverSizeThresholds(false)", code, StringComparison.Ordinal);
        Assert.Matches(@"SetBufferDurationsMs\(\s*Ms\(WaveBuffer\.Least\),\s*Ms\(WaveBuffer\.Ahead\),\s*Ms\(WaveBuffer\.ToStart\),\s*Ms\(WaveBuffer\.ToResume\)\)", code);
        Assert.Contains("WristPlan.Window(", code, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePlayerNamesNoWhereabouts()
    {
        // A media item's address is Wave's own (wave://<id>), so nothing the session holds or shows says where it lives.
        var code = Code(Wave("WavePlayerService.cs"));

        Assert.Contains("SetUri(SourceFetch.ItemAddress(", code, StringComparison.Ordinal);
        Assert.DoesNotContain("SourceFetch.For(", code, StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyTheResolverReadsTheHeader()
    {
        // The token leaves only as a header (TheWatchHoldsNoVaultTests), and on the watch only from the one HTTP seam.
        var readers = WaveSources().Where(path => Code(path).Contains(".BearerHeader(", StringComparison.Ordinal)).Select(Path.GetFileName).ToList();
        var resolver = Code(Wave("WaveResolver.cs"));

        Assert.Equal(["WaveResolver.cs"], readers);
        Assert.Matches(@"\[""Authorization""\] = \w+\.BearerHeader\(\)", resolver);
        Assert.Contains("WithAdditionalHeaders(", resolver, StringComparison.Ordinal);
        Assert.Contains("SourceFetch.For(", resolver, StringComparison.Ordinal);
        Assert.Contains("WaitAsync(WaveWaits.Token)", resolver, StringComparison.Ordinal);
    }

    [Fact]
    public void ARefusedTokenIsLetGo()
    {
        // A 401 from Drive: the token is let go wherever it is held (WatchTokenSource.Refused), and the fetch tried once more.
        var code = WaveCode();

        Assert.Contains(".Refused(", code, StringComparison.Ordinal);
        Assert.Contains("SourceFetch.TroubleOf(", code, StringComparison.Ordinal);
        Assert.Contains("SourceFetch.Again(", code, StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyWhatTheWatchPlayedIsCounted()
    {
        // W-6.1.8: the recorder is fed by the watch's own player alone; signals leave only as SignalBatches' batches.
        foreach (var path in WaveSources().Where(path => Path.GetFileName(path) != "WavePlayerService.cs"))
        {
            Assert.DoesNotContain(".Began(", Code(path), StringComparison.Ordinal);
        }
        Assert.Contains("listening.Began(", Code(Wave("WavePlayerService.cs")), StringComparison.Ordinal);
        Assert.DoesNotContain("new WaveSignals(", WaveCode(), StringComparison.Ordinal);
        Assert.Contains(".Next()", WaveCode(), StringComparison.Ordinal);
    }

    [Fact]
    public void ThePlayerGoesThroughTheSourcesDecision()
    {
        // With no token from either source, a plain sentence, and the phone plays it when near (WristStart).
        Assert.Contains("WristStart.Decide(", WaveCode(), StringComparison.Ordinal);
        Assert.Contains("NowPlayingScreen.Of(", WaveCode(), StringComparison.Ordinal);
        Assert.Contains("WaveTaps.Tap(", WaveCode(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheWristWritesNoTokenDown()
    {
        // A token is held in memory only (§2.4, A83): Wave writes nothing to a preference, a file or a database.
        var code = WaveCode();

        foreach (var writer in new[] { "GetSharedPreferences", "OpenFileOutput", "FileOutputStream", "File.Write", "StreamWriter", "SQLite", "PutString" })
        {
            Assert.DoesNotContain(writer, code, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheWristAsksForAReadOnlyDriveTokenOnly()
    {
        // Read whole: a scope's "//" is not a comment.
        var code = string.Join("\n", WaveSources().Select(File.ReadAllText));
        Assert.NotEmpty(code);

        Assert.Contains("\"oauth2:https://www.googleapis.com/auth/drive.readonly\"", code, StringComparison.Ordinal);
        var scopes = Regex.Matches(code, @"https://www\.googleapis\.com/auth/[\w.]+").Select(match => match.Value).Distinct().ToList();
        Assert.Equal(["https://www.googleapis.com/auth/drive.readonly"], scopes);
    }

    [Fact]
    public void TheWristNeverWritesATokenOrAnAccountToTheLog()
    {
        var code = WaveCode();

        // The header is read in the one HTTP seam alone (OnlyTheResolverReadsTheHeader); no account's name is used anywhere.
        Assert.DoesNotContain("BearerHeader(", string.Join("\n", WaveSources().Where(path => Path.GetFileName(path) != "WaveResolver.cs").Select(Code)), StringComparison.Ordinal);
        Assert.DoesNotContain(".Name)", code, StringComparison.Ordinal);
        Assert.Contains("AccessToken.From(", code, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCheckWaitsOffTheMainThread()
    {
        // AccountManager's GetResult and GoogleAuthUtil's GetToken block; each runs on the pool, bounded.
        var code = WaveCode();

        Assert.Contains("Task.Run(", code, StringComparison.Ordinal);
        Assert.Matches(@"GetResult\(\w+, Java\.Util\.Concurrent\.TimeUnit\.Milliseconds\)", code);
        Assert.Contains("WaitAsync(", code, StringComparison.Ordinal);
    }

    [Fact]
    public void TheIdsAreNotCopiedIntoWave()
    {
        var copied = WaveSources()
            .Where(path => Regex.IsMatch(File.ReadAllText(path), @"""(com\.storyworthtelling\.[\w.]+|/(wave|keys|dash|update)/[\w/-]*)"""))
            .Select(path => Path.GetRelativePath(WatchFiles.RepoRoot(), path))
            .ToList();

        Assert.True(copied.Count == 0, "Use WatchIdentity rather than a copy:\n" + string.Join("\n", copied));
    }

    [Fact]
    public void WaveCarriesPlexMono()
    {
        var project = Text(Wave("Wave.Wear.csproj"));
        foreach (var weight in new[] { "Regular", "Medium", "SemiBold" })
        {
            Assert.Matches($@"<AndroidAsset\s+Include=""\.\.\\Fonts\\IBMPlexMono-{weight}\.ttf""\s+Link=""Assets\\fonts\\IBMPlexMono-{weight}\.ttf""\s*/>", project);
        }
    }

    [Fact]
    public void TheWatchWorkflowBuildsWave()
    {
        var workflow = Text(Path.Combine(WatchFiles.RepoRoot(), ".github", "workflows", "build-watch.yml"));

        Assert.Matches($@"(?m)^\s+Watch/Wave\.Wear/Wave\.Wear\.csproj {Regex.Escape(WatchIdentity.WavePackage)}\s*$", workflow);
    }
    // ---- browse, podcasts, queue edits and what a failure says (P14 C4) ----

    [Fact]
    public void TheBrowsingNamesAreFrozen()
    {
        Assert.Equal("com.storyworthtelling.focusphone.audio.wave.BrowseActivity", WatchIdentity.WaveBrowseName);
        Assert.Equal("com.storyworthtelling.focusphone.audio.wave.UpNextActivity", WatchIdentity.WaveUpNextName);
    }

    [Fact]
    public void BrowseAndUpNextAreRegisteredByTheirNames()
    {
        Assert.Matches(@"Activity\(Name = WatchIdentity\.WaveBrowseName,[^)]*Exported = false", Code(Wave("BrowseActivity.cs")));
        Assert.Matches(@"Activity\(Name = WatchIdentity\.WaveUpNextName,[^)]*Exported = false", Code(Wave("UpNextActivity.cs")));
    }

    [Fact]
    public void NowPlayingOpensBrowse()
    {
        Assert.Contains("BrowseActivity.For(", Code(Wave("NowPlayingActivity.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void BrowseReadsTheHeldLibrary()
    {
        // W-6.1.6: every list and every find is Watch.Domain's, over what the wrist holds in memory.
        var code = Code(Wave("BrowseActivity.cs"));

        Assert.Contains("WaveBrowse.Open(", code, StringComparison.Ordinal);
        Assert.Contains("WaveSearch.Find(", code, StringComparison.Ordinal);
        Assert.Contains("WaveSession.Library.Shelves", code, StringComparison.Ordinal);
    }

    [Fact]
    public void VoiceSearchIsTheSystemsDictation()
    {
        // A19: by voice is the words the system's dictation heard, matched on the wrist; Wave runs no recognizer of its own.
        var code = WaveCode();

        Assert.Contains("RecognizerIntent.ActionRecognizeSpeech", code, StringComparison.Ordinal);
        Assert.DoesNotContain("SpeechRecognizer", code, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLibraryIsGatheredAgainOnANewEdition()
    {
        var code = WaveCode();

        Assert.Contains("LibraryRefresh.Due(", code, StringComparison.Ordinal);
        Assert.Contains("LibraryRefresh.RefreshAsync(", code, StringComparison.Ordinal);
    }

    [Fact]
    public void QueueEditsGoThroughTheQueueContract()
    {
        // An edit is QueueEdits' and travels as the queue does (wave/queue), merged on both sides; a removal opens the Undo ring.
        var code = WaveCode();
        var upNext = Code(Wave("UpNextActivity.cs"));

        Assert.Contains("QueueEdits.PlayNext(", code, StringComparison.Ordinal);
        Assert.Contains("QueueEdits.AddToEnd(", code, StringComparison.Ordinal);
        Assert.Contains("QueueEdits.Remove(", upNext, StringComparison.Ordinal);
        Assert.Contains("new QueueUndo(", upNext, StringComparison.Ordinal);
        Assert.Contains("UndoRingView", upNext, StringComparison.Ordinal);
        Assert.Contains("UndoRingView.WindowFor(", upNext, StringComparison.Ordinal);
        Assert.Contains("App = WatchApp.Wave", upNext, StringComparison.Ordinal);
        Assert.Contains("WaveSession.Playback.Edited(", code, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePlayerFollowsThePhonesSpeed()
    {
        // W-6.1.3, A18: the phone's speed and skip-silence, a show's own where it has one, asked for on wave/settings.
        var player = Code(Wave("WavePlayerService.cs"));

        Assert.Contains("PodcastPlayback.For(", player, StringComparison.Ordinal);
        Assert.Contains("SkipSilenceEnabled", player, StringComparison.Ordinal);
        Assert.Contains("PodcastPlayback.ResumeFrom(", player, StringComparison.Ordinal);
        Assert.Contains("new SettingsAsk()", WaveCode(), StringComparison.Ordinal);
    }

    [Fact]
    public void Media3SaysNothingToTheLog()
    {
        // ExoPlayer writes its own logcat line on a playback error, with the exception, whose message can carry the stream's
        // address. Media3's log is turned off before the player exists.
        var player = Code(Wave("WavePlayerService.cs"));
        var off = player.IndexOf("Log.LogLevel = AndroidX.Media3.Common.Util.Log.LogLevelOff", StringComparison.Ordinal);

        Assert.True(off >= 0, "Media3's log isn't turned off.");
        Assert.Contains("SetLogStackTraces(false)", player, StringComparison.Ordinal);
        Assert.True(off < player.IndexOf("new ExoPlayerBuilder(", StringComparison.Ordinal), "Media3's log is turned off after the player exists.");
    }

    [Fact]
    public void NoFailureWordsReachTheWristOrTheLog()
    {
        // A failure's message, its Java causes and a fetch's DataSpec (read as .DataSpec; the resolver's own ResolveDataSpec is the one HTTP seam) can name the address; none is read anywhere in Wave. Two
        // reads are not a failure's words and are let be: a contract read's message (read.Message, source.Message), and the
        // sign-in check's one classification of Google's refusal into a fixed word (GoogleRefusals.Of), which is never written.
        var code = Regex.Replace(WaveCode(), @"\b(?:read|source)\.Message\b|GoogleRefusals\.Of\(failure\.Message\)", string.Empty);

        foreach (var read in new[]
        {
            ".Message", "LocalizedMessage", "ErrorCodeName", ".DataSpec", "PrintStackTrace", "GetStackTraceString", "JavaStackTrace",
            ".StackTrace", "Throwable.ToString",
        })
        {
            Assert.DoesNotContain(read, code, StringComparison.Ordinal);
        }
        Assert.Contains("WaveFailure.Shape(", Code(Wave("WaveLog.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void WhatTheLineSaysIsWaveWords()
    {
        // The quiet line's sentence is one of Wave's words or a decision's, never built from a failure.
        var said = Regex.Matches(WaveCode(), @"Said\s*=\s*(?<value>[^;\n]+)").Select(match => match.Groups["value"].Value).ToList();

        Assert.NotEmpty(said);
        foreach (var value in said)
        {
            Assert.DoesNotMatch(@"Message|ToString|\$""|failure|error|Exception|\+", value);
        }
    }

    // ---- the wrist's log reaches the loop (P14 C4, the owner's request) ----

    [Fact]
    public void TheLogPathIsFrozenAndApart()
    {
        // Diagnostics, not the library: kept out of WavePaths, as the sources path is, so the screens' contracts stay the
        // merged-library rule's.
        Assert.Equal("/wave/log", WatchIdentity.WaveLogPath);
        Assert.DoesNotContain(WatchIdentity.WaveLogPath, WatchIdentity.WavePaths);
        Assert.NotEqual(WatchIdentity.WaveSourcePath, WatchIdentity.WaveLogPath);
    }

    [Fact]
    public void EveryWaveLineIsHeldForTheLoop()
    {
        // Every line Wave writes to logcat goes into the ring too, in memory, and is handed to Score by the one relay.
        var log = Code(Wave("WaveLog.cs"));

        Assert.Contains("WaveSession.Logs.Add(", log, StringComparison.Ordinal);
        Assert.Contains("new WristLogRing(", Code(Wave("WaveSession.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void TheRingGoesWhenThePhoneIsNear()
    {
        // Sent while Wave is already talking to Score and the phone is near; a batch that doesn't go is dropped, not retried.
        var relay = Code(Wave("WaveLogRelay.cs"));

        Assert.Contains("reach.Near", relay, StringComparison.Ordinal);
        Assert.Contains("WaveSession.Logs.Take(", relay, StringComparison.Ordinal);
        Assert.Contains("WaveSession.Logs.Lost(", relay, StringComparison.Ordinal);
        Assert.Contains("WristLogCodec.Encode(", relay, StringComparison.Ordinal);
        Assert.DoesNotContain("while", relay, StringComparison.Ordinal);
        Assert.Contains("WaveLogRelay.Paced(", Code(Wave("NowPlayingActivity.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void TheRelaysOwnSendIsNotHeld()
    {
        // The release C fix round, finding 1: a line about sending the ring goes to logcat only, so the ring never
        // carries lines about itself.
        var link = Code(Wave("ScoreLink.cs"));

        Assert.Contains("WaveLogLines.HeldForScore(path)", link, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTokenRoutesAreObserved()
    {
        // The sign-in observed in use: the one token source is built with its routes, and each is said by a KeyLogLines line.
        var session = Code(Wave("WaveSession.cs"));

        Assert.Contains("new TokenRoutes(", session, StringComparison.Ordinal);
        Assert.Contains("KeyLogLines.Route(", session, StringComparison.Ordinal);
        Assert.Contains("KeyLogLines.LetGo(", session, StringComparison.Ordinal);
    }
    // ---- the tile and cadence tempo (P14 C5) ----

    [Fact]
    public void TheTileAndTempoNamesAreFrozen()
    {
        Assert.Equal("com.storyworthtelling.focusphone.audio.wave.NowPlayingTileService", WatchIdentity.WaveTileName);
        Assert.Equal("com.storyworthtelling.focusphone.audio.wave.TempoActivity", WatchIdentity.WaveTempoName);
        Assert.StartsWith(WatchIdentity.WavePackage + ".wave.", WatchIdentity.WaveTileName, StringComparison.Ordinal);
        Assert.StartsWith(WatchIdentity.WavePackage + ".wave.", WatchIdentity.WaveTempoName, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTileIsRegisteredByItsName()
    {
        // The system binds a tile by its registered name and the tile provider's permission, and lists it with its icon.
        var tile = Code(Wave("NowPlayingTileService.cs"));

        Assert.Matches(@"Service\(Name = WatchIdentity\.WaveTileName,[^)]*Permission = ""com\.google\.android\.wearable\.permission\.BIND_TILE_PROVIDER""", tile);
        Assert.Matches(@"Service\(Name = WatchIdentity\.WaveTileName,[^)]*Icon = ""@mipmap/ic_launcher""", tile);
        Assert.Contains("[IntentFilter([TileService.ActionBindTileProvider])]", tile, StringComparison.Ordinal);
        Assert.Matches(@"class NowPlayingTileService\s*:\s*TileService\b", tile);
    }

    [Fact]
    public void TheTileIsNowPlayingsOwnDecision()
    {
        // What it shows is Now playing's decision; a tap on the wave is Now playing's tap, acted on once.
        var tile = Code(Wave("NowPlayingTileService.cs"));

        Assert.Contains("NowPlayingScreen.Of(", tile, StringComparison.Ordinal);
        Assert.Contains("NowPlayingTile.Of(", tile, StringComparison.Ordinal);
        Assert.Contains("NowPlayingTile.Toggle(", tile, StringComparison.Ordinal);
        Assert.Contains("NowPlayingTile.IsToggle(", tile, StringComparison.Ordinal);
        Assert.Contains("WatchIdentity.WaveNowPlayingName", tile, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePlayerAsksTheTileToBeDrawnAgain()
    {
        Assert.Contains("NowPlayingTileService.Refresh(", Code(Wave("WavePlayerService.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void TheStepsAreAskedForOnScreen()
    {
        // The permission is asked on the Match your steps screen, and a refusal is said there (TempoScreen).
        var tempo = Code(Wave("TempoActivity.cs"));

        Assert.Contains("Activity(Name = WatchIdentity.WaveTempoName", tempo, StringComparison.Ordinal);
        Assert.Contains("RequestPermissions(", tempo, StringComparison.Ordinal);
        Assert.Contains("OnRequestPermissionsResult(", tempo, StringComparison.Ordinal);
        Assert.Contains("Manifest.Permission.ActivityRecognition", tempo, StringComparison.Ordinal);
        Assert.Contains("TempoScreen.Of(", tempo, StringComparison.Ordinal);
        Assert.Contains("TempoActivity", Code(Wave("BrowseActivity.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void TheTempoScreenIsBuiltOnce()
    {
        // Fix round, finding 10: the once-a-second tick says the sentence again and builds the rows only when they change.
        var tempo = Code(Wave("TempoActivity.cs"));

        Assert.Contains("TempoScreen.Rebuilds(", tempo, StringComparison.Ordinal);
    }

    [Fact]
    public void BrowsePagesAreCapped()
    {
        // Fix round, finding 13: the pages are the domain's capped keeper, not an open dictionary.
        var session = Code(Wave("WaveSession.cs"));

        Assert.Contains("BrowsePages<BrowseStep> Steps", session, StringComparison.Ordinal);
        Assert.DoesNotContain("ConcurrentDictionary<string, BrowseStep>", session, StringComparison.Ordinal);
    }

    [Fact]
    public void TheStepCounterIsReadOnlyWhileItsNeeded()
    {
        // Only with the owner's OK, only while tempo is on and music plays on the watch; let go otherwise.
        var player = Code(Wave("WavePlayerService.cs"));

        Assert.Contains("SensorType.StepCounter", player, StringComparison.Ordinal);
        Assert.Contains("Manifest.Permission.ActivityRecognition", player, StringComparison.Ordinal);
        Assert.Contains("UnregisterListener(", player, StringComparison.Ordinal);
        Assert.Contains("WaveSession.TempoOn", player, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTempoIsDecidedInTheDomain()
    {
        var player = Code(Wave("WavePlayerService.cs"));

        Assert.Contains("new CadenceMeter(", player, StringComparison.Ordinal);
        Assert.Contains("new CadenceTempo(", player, StringComparison.Ordinal);
        Assert.Contains(".Heard(", player, StringComparison.Ordinal);
        Assert.Contains(".Arrived(", player, StringComparison.Ordinal);
        Assert.Contains("TempoFade.Volume(", player, StringComparison.Ordinal);
    }

    [Fact]
    public void AFadeThatDidntHappenIsSaid()
    {
        // Fix round, finding 11: a refused play next, or no next item, tells the tempo, and its stretch is applied.
        var player = Code(Wave("WavePlayerService.cs"));
        var over = Regex.Match(player, @"private void OverTo\(string next\)(?<body>.*?)\n    private ", RegexOptions.Singleline).Groups["body"].Value;

        Assert.Equal(2, Regex.Matches(over, @"Unfaded\(").Count);
    }

    [Fact]
    public void AStretchKeepsThePitch()
    {
        // A84: the track is stretched to the new tempo with its pitch kept, through Media3's own playback parameters.
        var player = Code(Wave("WavePlayerService.cs"));

        Assert.Matches(@"new PlaybackParameters\([^,()]+(?:\([^()]*\))?[^,()]*,\s*1f\)", player);
        Assert.DoesNotContain("SetPlaybackSpeed(", player, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLogRidesThePlayersTalkToo()
    {
        // The gap C4 left: the wrist's log goes when the player tells Score where it is or what it heard, paced, never looped.
        var player = Code(Wave("WavePlayerService.cs"));
        var relay = Code(Wave("WaveLogRelay.cs"));

        Assert.True(Regex.Matches(player, @"WaveLogRelay\.Alongside\(").Count >= 2, "The player relays the log on fewer than two of its talks.");
        Assert.Contains("RelayPace.Due(", relay, StringComparison.Ordinal);
        Assert.DoesNotContain("while", relay, StringComparison.Ordinal);
        Assert.DoesNotContain("for (", relay, StringComparison.Ordinal);
    }

    // ---- the release C fix round ----

    [Fact]
    public void TheResumePointsAreTheDomains()
    {
        // Findings 2 and 9: the next item starts at its point, the item left keeps its last tick's, the first seconds tell
        // nothing, and an episode tells its point every few minutes.
        var player = Code(Wave("WavePlayerService.cs"));

        Assert.Contains("WristResume.StartAt(", player, StringComparison.Ordinal);
        Assert.Contains("WristResume.Leaving(", player, StringComparison.Ordinal);
        Assert.Contains("WristResume.Worth(", player, StringComparison.Ordinal);
        Assert.Contains("WristResume.Due(", player, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePlayerIsNeverStartedUnguarded()
    {
        // Finding 6: a start Android refuses from the background is said, never a crash; and the tile opens Now playing
        // rather than start the player from the background.
        var player = Code(Wave("WavePlayerService.cs"));
        var tile = Code(Wave("NowPlayingTileService.cs"));

        Assert.Contains("catch (Java.Lang.IllegalStateException", player, StringComparison.Ordinal);
        Assert.Contains("NowPlayingTile.TapOpens(", tile, StringComparison.Ordinal);
    }

    [Fact]
    public void ARebufferIsNotAPause()
    {
        // Finding 7: the player's going quiet to fetch is not the owner's pause. The point, the report and the tile follow
        // play-when-ready, and the tile's refresh is settled through one delayed ask.
        var player = Code(Wave("WavePlayerService.cs"));
        var changed = Regex.Match(player, @"private void PlayingChanged\(bool playing\)(?<body>.*?)\n    private ", RegexOptions.Singleline).Groups["body"].Value;

        Assert.Contains("public void OnPlayWhenReadyChanged(bool playWhenReady, int reason) => service.PlayingChanged(playWhenReady);", player, StringComparison.Ordinal);
        Assert.DoesNotContain("OnIsPlayingChanged(bool isPlaying) => service.PlayingChanged(", player, StringComparison.Ordinal);
        Assert.Contains("WaveWaits.TileSettles", player, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(player, @"NowPlayingTileService\.Refresh\("));
        Assert.Contains("RefreshTile()", changed, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePollIsNotTheRecord()
    {
        // Finding 8: the screens' five-second ask writes its routine lines to logcat only, and the ring rides it paced.
        var link = Code(Wave("ScoreLink.cs"));

        Assert.Contains("WavePoll.Is(", link, StringComparison.Ordinal);
        Assert.Contains("WavePoll.Answers(", link, StringComparison.Ordinal);
        foreach (var screen in new[] { "NowPlayingActivity.cs", "NowPlayingTileService.cs" })
        {
            Assert.DoesNotContain("WaveLogRelay.Send(", Code(Wave(screen)), StringComparison.Ordinal);
            Assert.Contains("WaveLogRelay.Paced(", Code(Wave(screen)), StringComparison.Ordinal);
        }
    }
}

