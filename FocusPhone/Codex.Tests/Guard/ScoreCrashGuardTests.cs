using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// Two Score crashes that only show on a phone: an offline podcast refresh faulting as an
/// unobserved task, and TIDAL's Player failing to construct for want of the Dagger runtime.
/// Neither can be exercised here, so these read the source as the other guards do.
/// </summary>
public class ScoreCrashGuardTests
{
    [Fact]
    public void PodcastAreaExistsBeforeItsResumeMethodIsBound()
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "FocusPhone", "Score.Android", "ScoreActivity.cs"));
        var creation = source.IndexOf("var podcasts = new PodcastsArea(", StringComparison.Ordinal);
        var binding = source.IndexOf("podcasts.ResumeQueue", StringComparison.Ordinal);

        Assert.True(creation >= 0, "The podcast area must be constructed before binding its resume method.");
        Assert.True(binding > creation, "The resume method must be bound after the podcast area is constructed.");
    }

    [Fact]
    public void FeedFetchFoldsAndroidDnsFailuresIntoAFailedHost()
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "FocusPhone", "Score.Android", "PodcastsArea.cs"));
        var start = source.IndexOf("FetchFeedAsync(RssFeedClient", StringComparison.Ordinal);

        Assert.True(start >= 0);
        var body = source[start..];
        Assert.Contains("System.Net.WebException", body);
        Assert.Contains("System.IO.IOException", body);
    }

    [Fact]
    public void ScorePackagesTheDaggerRuntimeThePlayerComponentCallsInto()
    {
        var csproj = File.ReadAllText(Path.Combine(
            RepoRoot(), "FocusPhone", "Score.Android", "Score.Android.csproj"));

        Assert.Contains("Xamarin.Google.Dagger", csproj);
    }

    // The player builds its JSON reader with com.google.gson.GsonBuilder, and the .aar carries none of it, so
    // without a package for Gson the Player constructor threw ClassNotFound, the player stayed null and Play did
    // nothing. The package has to be named in Score's own project (its version is central, held by OneBuildSettingTests).
    [Fact]
    public void ScorePackagesTheGsonRuntimeThePlayerBuildsItsJsonWith()
    {
        var csproj = File.ReadAllText(Path.Combine(
            RepoRoot(), "FocusPhone", "Score.Android", "Score.Android.csproj"));

        Assert.Contains("<PackageReference Include=\"GoogleGson\" />", csproj);
    }

    // Media3 1.5's binding asks Java for a build() that returns Object, and SimpleBasePlayer's builders have none: the call
    // compiled, threw NoSuchMethodError on the phone, and unwound through Java's frames as a SIGSEGV that took Score down
    // seconds after it opened. The player builds through the real signature, and no builder's own Build() is left.
    [Fact]
    public void TheStreamSessionBuildsItsStateByTheSignatureJavaHas()
    {
        var source = Source("StreamSessionPlayer.cs");

        Assert.Contains("\"()Landroidx/media3/common/SimpleBasePlayer$State;\"", source);
        Assert.Contains("\"()Landroidx/media3/common/SimpleBasePlayer$MediaItemData;\"", source);
        Assert.DoesNotContain("JavaCast<", source);
        var state = source[source.IndexOf("State GetState()", StringComparison.Ordinal)..];
        state = state[..state.IndexOf("HandlePrepare()", StringComparison.Ordinal)];
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Count(state, @"\.Build\(\)")); // the player's commands, whose binding is right
    }

    // What Java asks of the player can't throw across the JNI boundary, so it is asked once in C# first, where a failure
    // is caught and logged and Score goes on without streaming.
    [Fact]
    public void TheStreamSessionsStateIsTriedBeforeJavaAsksForIt()
    {
        var source = Source("StreamSessionPlayer.cs");

        Assert.Contains("Rehearse();", Body(source, "internal StreamSessionPlayer("));
        Assert.Contains("GetState()", Body(source, "private void Rehearse()"));
    }

    // TIDAL tells of a track ending or failing on a thread of its own, and Media3 refuses a player touched off its looper
    // ("Player is accessed on the wrong thread"), so each was dropped: the queue never moved on and no failure showed.
    [Fact]
    public void WhatTheEngineTellsThePlayerIsHeardOnThePlayersOwnThread()
    {
        var constructor = Body(Source("StreamSessionPlayer.cs"), "internal StreamSessionPlayer(");

        foreach (var told in new[] { "TrackEnded", "StateChanged", "PlaybackError", "PlayingChanged" })
        {
            Assert.Matches($@"engine\.{told} \+= .*=> events\.Post\(", constructor);
        }

        // The mixed queue hears the service's player first and works the files' player from it, so it crosses over there too.
        var mixed = File.ReadAllText(Path.Combine(RepoRoot(), "FocusPhone", "Codex.Domain", "Music", "MixedEngine.cs"));
        foreach (var told in new[] { "TrackEnded", "StateChanged", "PlaybackError", "PlayingChanged", "Moved", "BroughtUp" })
        {
            Assert.Matches($@"stream\.{told} \+= .*=> here\(", mixed);
        }
    }

    // SimpleBasePlayer throws ("Missing implementation to handle COMMAND_…") inside Java for any command a player says it
    // takes and doesn't handle. This one said it took them all, and Score sets the speed on every start, so every TIDAL song
    // closed the app. It names the ones it takes, and each of those has its handler.
    [Fact]
    public void TheStreamPlayerTakesOnlyTheCommandsItHandles()
    {
        var source = Source("StreamSessionPlayer.cs");
        Assert.DoesNotContain("AddAllCommands", source);

        var handlers = new Dictionary<string, string[]>
        {
            ["CommandPlayPause"] = ["HandleSetPlayWhenReady"],
            ["CommandPrepare"] = ["HandlePrepare"],
            ["CommandStop"] = ["HandleStop"],
            ["CommandRelease"] = ["HandleRelease"],
            ["CommandSetMediaItem"] = ["HandleSetMediaItems"],
            ["CommandChangeMediaItems"] =
                ["HandleSetMediaItems", "HandleAddMediaItems", "HandleMoveMediaItems", "HandleReplaceMediaItems", "HandleRemoveMediaItems"],
            ["CommandSetSpeedAndPitch"] = ["HandleSetPlaybackParameters"],
            ["CommandSetDeviceVolume"] = ["HandleSetDeviceVolume"],
            ["CommandSetDeviceVolumeWithFlags"] = ["HandleSetDeviceVolume"],
            ["CommandAdjustDeviceVolume"] = ["HandleIncreaseDeviceVolume", "HandleDecreaseDeviceVolume", "HandleSetDeviceMuted"],
            ["CommandAdjustDeviceVolumeWithFlags"] = ["HandleIncreaseDeviceVolume", "HandleDecreaseDeviceVolume", "HandleSetDeviceMuted"],
        };
        var taken = System.Text.RegularExpressions.Regex.Matches(source, @"InterfaceConsts\.(Command\w+)").Select(match => match.Groups[1].Value).ToList();

        Assert.Contains("CommandPlayPause", taken);
        foreach (var command in taken.Where(command => !command.StartsWith("CommandGet", StringComparison.Ordinal)))
        {
            var needed = command.StartsWith("CommandSeek", StringComparison.Ordinal) ? ["HandleSeek"]
                : handlers.TryGetValue(command, out var named) ? named
                : throw new Xunit.Sdk.XunitException($"{command} has no handler named here.");
            Assert.All(needed, handler => Assert.Contains($"override IListenableFuture {handler}(", source));
        }
    }

    // Media3 refuses a playlist holding one uid twice, and a queue may hold one song twice.
    [Fact]
    public void ASongQueuedTwiceIsTwoItemsToMedia3()
    {
        var source = Source("StreamSessionPlayer.cs");

        Assert.Contains("new MediaItemData.Builder($\"{at}:", source);
    }

    private static string Body(string source, string member)
    {
        var body = source[source.IndexOf(member, StringComparison.Ordinal)..];
        return body[..body.IndexOf("\n    }", StringComparison.Ordinal)];
    }

    private static string Source(string file) =>
        File.ReadAllText(Path.Combine(RepoRoot(), "FocusPhone", "Score.Android", file));

    // Dagger in the binding project makes the generator emit MembersInjector classes that do not
    // compile (CS0535, the Flyleaf build on main). It belongs to the app that runs the player.
    [Fact]
    public void TidalBindingDoesNotPackageDaggerItself()
    {
        var csproj = File.ReadAllText(Path.Combine(
            RepoRoot(), "FocusPhone", "Codex.Tidal.Binding", "Codex.Tidal.Binding.csproj"));

        Assert.DoesNotContain("Xamarin.Google.Dagger", csproj);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, ".github")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException(".github not found above " + AppContext.BaseDirectory);
    }
}
