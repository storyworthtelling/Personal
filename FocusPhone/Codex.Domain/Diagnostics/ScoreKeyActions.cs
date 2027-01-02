namespace Codex.Domain.Diagnostics;

/// <summary>
/// Score's key actions (LOG-LOOP-PLAN.md §4.1, O10): the taps that start background work, declared to the
/// tap watch so they are never judged dead and their failure or silence is logged. Wire names in the logs,
/// listed by <c>KeyActionsDeclaredTests</c>, so a new one is a deliberate edit.
/// </summary>
public static class ScoreKeyActions
{
    /// <summary>TIDAL: Sign in, answered by the token exchange.</summary>
    public const string TidalSignIn = "score.tidal-sign-in";

    /// <summary>Apple Music: Connect, answered by Apple taking the key and the vault keeping it.</summary>
    public const string AppleMusicConnect = "score.apple-music-connect";

    /// <summary>Apple Music: Sign in, answered by the person's token.</summary>
    public const string AppleMusicSignIn = "score.apple-music-sign-in";

    /// <summary>YouTube Music: Check the key, answered by Google taking it.</summary>
    public const string YouTubeKey = "score.youtube-key";

    /// <summary>YouTube Music: Find my export, answered by the count of what it holds.</summary>
    public const string YouTubeImport = "score.youtube-import";

    /// <summary>YouTube Music: Test the app’s library, answered by what the app listed or that it turned Score away.</summary>
    public const string YouTubeLibraryTest = "score.youtube-library-test";

    /// <summary>Music: Rescan the library.</summary>
    public const string Rescan = "score.rescan";

    /// <summary>Playing a track or an episode, answered by the controller.</summary>
    public const string Play = "score.play";

    /// <summary>Podcasts: Mark played, and the bulk forms.</summary>
    public const string MarkPlayed = "score.mark-played";

    /// <summary>Discover: making a playlist from a prompt.</summary>
    public const string DiscoveryPlaylist = "score.discovery-playlist";

    /// <summary>Diagnostics: Send logs now.</summary>
    public const string SendLogsNow = "score.send-logs-now";

    /// <summary>Diagnostics: testing whether TIDAL's own app plays behind Score.</summary>
    public const string TidalAppTest = "score.tidal-app-test";

    /// <summary>A chart: sending the parts ticked to the reMarkable.</summary>
    public const string SendChart = "score.send-chart";

    public static IReadOnlyList<string> All { get; } =
        [TidalSignIn, AppleMusicConnect, AppleMusicSignIn, YouTubeKey, YouTubeImport, YouTubeLibraryTest, Rescan, Play, MarkPlayed, DiscoveryPlaylist, SendLogsNow, TidalAppTest, SendChart];
}
