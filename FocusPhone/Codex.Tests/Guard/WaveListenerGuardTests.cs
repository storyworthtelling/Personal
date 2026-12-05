using System.Text.RegularExpressions;
using Watch.Domain;
using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// Score's half of the watch (P14 C1): its listener answers the handed-over token's ask (B3 left it to release C) with the
/// pure decisions in <c>Codex.Infrastructure/Wave</c>, once, on the node that asked, every Data Layer wait bounded and off
/// the main thread (B2's pattern). Only a read-only Drive token crosses, and Score's sign-in asks for its consent. Read by
/// content, like Post's guards, so it runs with no Android workload.
/// </summary>
public class WaveListenerGuardTests
{
    private const string Score = "FocusPhone/Score.Android";

    private static string Code(string relative) => Regex.Replace(LogLoopSource.File(relative), @"///.*|//.*", string.Empty);

    private static IReadOnlyList<(string Path, string Text)> ScoreSources() =>
        LogLoopSource.Sources(Score).Select(source => (source.Path, Regex.Replace(source.Text, @"///.*|//.*", string.Empty))).ToList();

    private static string WaveHalf()
    {
        var half = ScoreSources().Where(source => source.Path.StartsWith($"{Score}/Wave/", StringComparison.Ordinal)).ToList();
        Assert.True(half.Count > 0, $"{Score}/Wave has no sources.");
        return string.Join("\n", half.Select(source => source.Text));
    }

    [Fact]
    public void ScoreRegistersItsListenerByName()
    {
        var listener = Assert.Single(ScoreSources(), source => source.Text.Contains("Name = WatchIdentity.WaveListenerName", StringComparison.Ordinal)).Text;

        Assert.Contains("[Service(Name = WatchIdentity.WaveListenerName, Exported = true)]", listener, StringComparison.Ordinal);
        Assert.Contains(": WearableListenerService", listener, StringComparison.Ordinal);
        Assert.Contains("MessageClient.ActionMessageReceived", listener, StringComparison.Ordinal);
        Assert.Contains("DataPath = WatchIdentity.GoogleKeysPath", listener, StringComparison.Ordinal);
    }

    [Fact]
    public void ScoreAdvertisesItsCapability()
    {
        var wear = LogLoopSource.File($"{Score}/Resources/values/wear.xml");

        Assert.Matches(@"<string-array\s+name=""android_wear_capabilities""", wear);
        Assert.Contains($"<item>{WatchIdentity.ScoreCapability}</item>", wear, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("KeyCodec.Decode(")]
    [InlineData("KeyCodec.Encode(")]
    [InlineData("WristKeys.Turn(")]
    [InlineData("WristKeys.Plan(")]
    [InlineData("WristKeys.Answer(")]
    [InlineData("WristKeys.Outcome(")]
    [InlineData("KeyLogLines.Receipt(")]
    [InlineData("WristTokenSource.Fetch(")]
    [InlineData("WristTokenSource.Forget(")]
    public void TheListenerCarriesThePureDecisions(string call)
    {
        Assert.Contains(call, WaveHalf(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheListenerWorksOffTheMainThread()
    {
        var half = WaveHalf();

        Assert.Contains("Task.Run(", half, StringComparison.Ordinal);
        Assert.Contains("Looper.MainLooper?.IsCurrentThread == true", half, StringComparison.Ordinal);
        Assert.Contains(".Wait(KeyReplies.TurnWait)", half, StringComparison.Ordinal);
        // P14 C2: a Wave message is held for its own turn.
        Assert.Contains(".Wait(WaveReplies.TurnWait)", half, StringComparison.Ordinal);
    }

    [Fact]
    public void TheListenerTakesOneAskAtATime()
    {
        Assert.Matches(@"new UpdateRunGate\(\)", WaveHalf());
        Assert.Contains("TryRunAsync(", WaveHalf(), StringComparison.Ordinal);
    }

    [Fact]
    public void EveryDataLayerWaitIsBounded()
    {
        var half = WaveHalf();
        var sends = Regex.Matches(half, @"SendMessageAsync\(").Count;

        // One send in all of Score's half: the answer, once, on the node that asked, waited for at most its own wait.
        Assert.Equal(1, sends);
        Assert.Matches(@"BoundedAsync\(WearableClass\.GetMessageClient\(context\)\.SendMessageAsync\(", half);
        Assert.Contains("KeyReplies.ReplyWait", half, StringComparison.Ordinal);
        Assert.Contains("WaitAsync(", half, StringComparison.Ordinal);
        Assert.Contains("KeyReplies.FetchWait", half, StringComparison.Ordinal);
        Assert.Contains("KeyReplies.GateWait", half, StringComparison.Ordinal);
        // P14 C2: Wave's paths keep their own waits, the player's thread and a picture's reading among them.
        foreach (var wait in new[] { "WaveReplies.GateWait", "WaveReplies.ReplyWait", "WaveReplies.PlayerWait", "WaveReplies.ArtWait" })
        {
            Assert.Contains(wait, half, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AMissedAnswerIsCountedAndDropped()
    {
        var half = WaveHalf();

        Assert.Contains("Replies.Missed()", half, StringComparison.Ordinal);
        Assert.Contains("Replies.Landed()", half, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWristIsHandedOnlyAReadOnlyToken()
    {
        // B3: Score's own token is full Drive (it writes the taste summary back); the wrist's is a token of its own type,
        // read-only, kept apart so handing it over never touches the phone's.
        var source = Code($"{Score}/Google/WristTokenSource.cs");

        Assert.Contains("GoogleScopes.ToTokenType(GoogleScopes.DriveReadonly)", source, StringComparison.Ordinal);
        Assert.Contains("new DeviceAccountTokens(", source, StringComparison.Ordinal);
        Assert.DoesNotContain("GoogleScopes.Drive)", source, StringComparison.Ordinal);
        Assert.DoesNotContain("DeviceAccountTokenProvider.TokenScope", source, StringComparison.Ordinal);
    }

    [Fact]
    public void ScoresSignInAsksForTheWristsTokenToo()
    {
        // A token type the phone has never asked for wants its own consent (Android keys a consent by the type), so the
        // sign-in, and the Settings "Sign in again", ask for it while the owner is there to answer.
        var signIn = Code($"{Score}/Google/DeviceAccountSignIn.cs");

        Assert.Contains("WristTokenSource.TokenType", signIn, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWristsTokenIsHeldInMemoryOnly()
    {
        var half = WaveHalf() + Code($"{Score}/Google/WristTokenSource.cs");

        foreach (var writer in new[] { "GetSharedPreferences", "PutString", "File.Write", "OpenFileOutput", "StreamWriter" })
        {
            Assert.DoesNotContain(writer, half, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheWatchsPathsAreNotCopied()
    {
        // Score names a watch path, a capability or its listener only through WatchIdentity.
        var copied = ScoreSources()
            .Where(source => Regex.IsMatch(source.Text, @"""/(?:wave|keys|dash|update)/|""(?:score-player|wave-wrist)""|""com\.storyworthtelling\.focusphone\.audio\.WaveListener"""))
            .Select(source => source.Path)
            .ToList();

        Assert.True(copied.Count == 0, "Use WatchIdentity rather than a copy:\n" + string.Join("\n", copied));
    }

    // ---- P14 C2: Score answers every Wave path ----

    [Theory]
    [InlineData("WaveQueuePath")]
    [InlineData("WavePositionPath")]
    [InlineData("WaveRemotePath")]
    [InlineData("WaveSignalsPath")]
    [InlineData("WaveSettingsPath")]
    [InlineData("WaveLibraryPath")]
    [InlineData("WaveArtPath")]
    [InlineData("WaveSourcePath")]
    [InlineData("GoogleKeysPath")]
    public void ScoresListenerHearsEachPath(string path)
    {
        var listener = Assert.Single(ScoreSources(), source => source.Text.Contains("Name = WatchIdentity.WaveListenerName", StringComparison.Ordinal)).Text;

        Assert.Contains($"DataPath = WatchIdentity.{path})]", listener, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryWavePathIsHeard()
    {
        // A path added to WatchIdentity.WavePaths that the listener does not name would be a contract nobody answers.
        Assert.Equal(7, WatchIdentity.WavePaths.Count);
        Assert.NotEqual(WatchIdentity.WaveSourcePath, WatchIdentity.WavePaths[^1]);
    }

    [Theory]
    [InlineData("WaveCodec.Decode(")]
    [InlineData("WaveCodec.Encode(")]
    [InlineData("SourceCodec.Decode(")]
    [InlineData("SourceCodec.Encode(")]
    [InlineData("WaveInbox.Turn(")]
    [InlineData("WaveInbox.Carried(")]
    [InlineData("WaveInbox.Source(")]
    [InlineData("WaveSignalsIntake.Kept(")]
    [InlineData("ArtRelay.PictureFor(")]
    [InlineData("ArtRelay.Answer(")]
    [InlineData("WaveReplies.Fresh(")]
    [InlineData("WaveLogLines.Receipt(")]
    public void TheWaveCarrierCarriesThePureDecisions(string call)
    {
        Assert.Contains(call, WaveHalf(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheQueueStoreKeepsTheEditBesideTheQueue()
    {
        // The run beside each stored queue (P14 C2), in the queue's own preferences file, which stays frozen.
        var store = Code($"{Score}/QueueStore.cs");

        Assert.Contains("QueueEditCodec.Decode(", store, StringComparison.Ordinal);
        Assert.Contains("QueueEditCodec.Encode(", store, StringComparison.Ordinal);
        Assert.Contains("LoadEdit()", WaveHalf(), StringComparison.Ordinal);
        Assert.Contains("SaveEdit(", WaveHalf(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheQueueStoreDatesAChangeOfOrder()
    {
        // The release C fix round, finding 3: a phone edit is dated when the order changed, not when the wrist next asked.
        var store = Code($"{Score}/QueueStore.cs");

        Assert.Contains("WaveQueues.ChangedAt(", store, StringComparison.Ordinal);
        Assert.Contains("LoadChangedAt(", WaveHalf(), StringComparison.Ordinal);
    }

    [Fact]
    public void AStartConnectsToThePlayerFirst()
    {
        // The release C fix round, finding 4: play on the phone and a move to it reach Score's player when Score isn't open,
        // by binding its session (a controller), bounded, before the start is answered Failed.
        var carrier = Code($"{Score}/Wave/WaveCarrier.cs");
        var players = Code($"{Score}/Wave/ScorePlayers.cs");

        Assert.Contains("WaveRemotes.Wakes(", carrier, StringComparison.Ordinal);
        Assert.Contains("ScorePlayers.ConnectAsync(", carrier, StringComparison.Ordinal);
        Assert.Contains("new MediaController.Builder(", players, StringComparison.Ordinal);
        Assert.Contains("WaveReplies.ConnectWait", players, StringComparison.Ordinal);
        Assert.Contains("MediaController.ReleaseFuture(", players, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWristsPollIsNotTheRecord()
    {
        // The release C fix round, finding 8: the wrist asks every five seconds while Now playing is on screen; those turns'
        // lines go to logcat only, and a refusal or a miss still reaches the record.
        var carrier = Code($"{Score}/Wave/WaveCarrier.cs");

        Assert.Contains("WaveLogLines.Routine(", carrier, StringComparison.Ordinal);
        Assert.Contains("Android.Util.Log.Debug(", carrier, StringComparison.Ordinal);
    }

    [Fact]
    public void WaveMessagesAreTakenOneAtATime()
    {
        // The keys and the Wave paths each have their gate; a Wave message is answered one at a time like Post's.
        Assert.Equal(2, Regex.Matches(WaveHalf(), @"new UpdateRunGate\(\)").Count);
    }

    [Fact]
    public void ThePlayersThreadIsAskedBoundedly()
    {
        // ExoPlayer and the TIDAL session are used on the service's own thread: the carrier posts to it and waits at most
        // the player's wait, so a busy main thread never holds a turn.
        var players = Code($"{Score}/Wave/ScorePlayers.cs");

        Assert.Contains(".Post(", players, StringComparison.Ordinal);
        Assert.Contains("WaitAsync(", players, StringComparison.Ordinal);
        Assert.Contains("WaveReplies.PlayerWait", players, StringComparison.Ordinal);
        Assert.DoesNotContain(".Wait()", players, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePlaybackServiceHonoursTheWristUnderItsFrozenName()
    {
        // The registered name stays (a running foreground session is bound by it); the service hands itself to the carrier
        // while it runs and takes itself back when it ends.
        var service = Code($"{Score}/PlaybackService.cs");

        Assert.Contains("Name = \"com.storyworthtelling.focusphone.audio.PlaybackService\"", service, StringComparison.Ordinal);
        Assert.Contains("IWavePlayer", service, StringComparison.Ordinal);
        Assert.Contains("ScorePlayers.Attach(this", service, StringComparison.Ordinal);
        Assert.Contains("ScorePlayers.Detach(this", service, StringComparison.Ordinal);
    }

    [Fact]
    public void NoStreamedTracksWhereaboutsAreBuiltOnThePhone()
    {
        // Only the pure half names where an item lives (WaveSources), and it never names a streamed track's (A62).
        var built = ScoreSources()
            .Where(source => source.Text.Contains("new TrackSource(", StringComparison.Ordinal) || source.Text.Contains("new EpisodeSource(", StringComparison.Ordinal))
            .Select(source => source.Path)
            .ToList();

        Assert.True(built.Count == 0, "Score's head builds a source itself:\n" + string.Join("\n", built));
    }

    [Fact]
    public void EveryListeningEventPassesTheOneRule()
    {
        // The phone's recorder and the wrist's signals reach one history through ListeningOnce, under one lock.
        var store = Code($"{Score}/ListeningEventStore.cs");

        Assert.Contains("ListeningOnce.Admit(", store, StringComparison.Ordinal);
        Assert.Contains("lock (", store, StringComparison.Ordinal);
        Assert.Contains("ListeningEventStore(", WaveHalf(), StringComparison.Ordinal);
    }

    [Fact]
    public void AMoveTellsThePhonesRecorder()
    {
        // A play handed to the watch is dropped by the phone's recorder, one taken up from it tracked from there (P14 C2).
        var log = Code($"{Score}/ListeningLog.cs");

        Assert.Contains("ListeningHandoffs.Drain(", log, StringComparison.Ordinal);
        Assert.Contains(".HandOver(", log, StringComparison.Ordinal);
        Assert.Contains(".TakeOver(", log, StringComparison.Ordinal);
        Assert.Contains("ListeningHandoffs.", WaveHalf(), StringComparison.Ordinal);
    }

    [Fact]
    public void ScoreBuildsOneMediaItemForATrackAndOneForAnEpisode()
    {
        // The wrist starts the phone's player with the items Score's own screens build (behaviour unchanged).
        var music = Code($"{Score}/MusicLibrary.cs");
        var podcasts = Code($"{Score}/PodcastsArea.cs");
        Assert.Contains("MediaItem.Builder()", Code($"{Score}/ScoreMediaItems.cs"), StringComparison.Ordinal);
        Assert.DoesNotContain("MediaItem.Builder()", music, StringComparison.Ordinal);
        Assert.DoesNotContain("MediaItem.Builder()", podcasts, StringComparison.Ordinal);
        Assert.Contains("ScoreMediaItems.ForTrack(", music, StringComparison.Ordinal);
        Assert.Contains("ScoreMediaItems.ForEpisode(", podcasts, StringComparison.Ordinal);
        Assert.Contains("ScoreMediaItems.", WaveHalf(), StringComparison.Ordinal);
    }

    [Fact]
    public void ScoreTakesTheDataLayerBinding()
    {
        // Microsoft's binding of play-services-wearable (CLAUDE.md's dependency rule 2), as Post and Flyleaf take it, with the
        // LiveData the Play services Fragment needs beside WorkManager's (NU1107).
        var project = LogLoopSource.File($"{Score}/Score.Android.csproj");

        Assert.Contains("<PackageReference Include=\"Xamarin.GooglePlayServices.Wearable\" />", project, StringComparison.Ordinal);
        Assert.Matches(@"<PackageReference Include=""Xamarin\.AndroidX\.Lifecycle\.LiveData"" VersionOverride=""[\d.]+"" />", project);
    }
}
