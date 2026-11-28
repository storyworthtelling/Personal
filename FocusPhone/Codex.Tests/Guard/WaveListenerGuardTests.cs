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
