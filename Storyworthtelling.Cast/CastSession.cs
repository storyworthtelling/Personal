using System.Diagnostics;
using System.Net;
using System.Text.Json.Nodes;

namespace Storyworthtelling.Cast;

public enum SessionEnd
{
    /// <summary>The speaker stopped answering.</summary>
    Lost,

    /// <summary>Somebody put something else on it, or stopped it there.</summary>
    Taken,
}

/// <summary>A player at the other end of the network: it holds a queue, plays it, and says how that is going.</summary>
public interface ICastPlayer
{
    /// <summary>What it last said it is playing.</summary>
    CastStatus Status { get; }

    /// <summary>On any thread.</summary>
    event Action? StatusChanged;

    /// <summary>
    /// Plays these songs in order, the first from <paramref name="at"/>. Asked again before it is done, the older ask is
    /// dropped. Its no is a <see cref="CastRefusedException"/>.
    /// </summary>
    Task PlayAsync(IReadOnlyList<CastSong> songs, TimeSpan at, CancellationToken cancellation = default);

    /// <summary>Puts these after the song playing, in place of whatever was waiting there. It plays on.</summary>
    Task FollowWithAsync(IReadOnlyList<CastSong> songs, CancellationToken cancellation = default);

    /// <summary>Adds these to the end of what it holds.</summary>
    Task AddAsync(IReadOnlyList<CastSong> songs, CancellationToken cancellation = default);

    void Resume();

    void Pause();

    /// <param name="at">Where in the file, which for part of one is past where the song begins.</param>
    void Seek(TimeSpan at);

    /// <summary>Goes this many songs on in what it holds, or back.</summary>
    void Jump(int songs);
}

/// <summary>
/// One speaker, or a group, playing what Score hands it through Google's own player, which every cast device carries. The
/// speaker plays and keeps the time; this asks and is told. Its events come on any thread.
/// </summary>
public sealed class CastSession : ICastPlayer, IYouTubeSpeaker, IAsyncDisposable
{
    /// <summary>Google's Default Media Receiver, open to any app without registering.</summary>
    public const string PlayerApp = "CC1AD845";

    /// <summary>YouTube Music's player, which a speaker with no screen has too.</summary>
    public const string YouTubeMusicApp = "2DB7CC49";

    /// <summary>YouTube's, which needs a screen.</summary>
    public const string YouTubeApp = "233637DE";

    private const string YouTubeWords = "urn:x-cast:com.google.youtube.mdx";
    private const string ReceiverWords = "urn:x-cast:com.google.cast.receiver";
    private const string MediaWords = "urn:x-cast:com.google.cast.media";
    private const string GroupWords = "urn:x-cast:com.google.cast.multizone";
    private const int RejoinTries = 4;

    private static readonly TimeSpan RejoinEvery = TimeSpan.FromSeconds(3);

    private readonly Func<CancellationToken, Task<CastConnection>> open;
    private readonly TimeProvider clock;
    private readonly SemaphoreSlim turn = new(1, 1);
    private readonly CancellationTokenSource closing = new();
    private CastConnection line = null!;
    private App? app;
    private double wantedRate = 1;
    private string? rateSetFor;
    private string? launching;
    private string? screen;
    private int loads;
    private int ended;

    private CastSession(Func<CancellationToken, Task<CastConnection>> open, TimeProvider clock)
    {
        this.open = open;
        this.clock = clock;
    }

    private sealed record App(string Id, string Session, string Transport);

    /// <summary>What the speaker last said it is playing.</summary>
    public CastStatus Status { get; private set; } = CastStatus.Nothing;

    /// <summary>How loud it is, from 0 to 1. A group's is that of all its speakers together.</summary>
    public double Volume { get; private set; }

    public bool Muted { get; private set; }

    public bool ShowsYouTube => app is { Id: YouTubeMusicApp or YouTubeApp };

    /// <summary>This device's address as the speaker sees it.</summary>
    public IPAddress? Here => line.Here;

    public event Action? StatusChanged;

    public event Action? VolumeChanged;

    /// <summary>It is over, with nobody here ending it. Once.</summary>
    public event Action<SessionEnd>? Ended;

    public static Task<CastSession> ConnectAsync(Speaker speaker, CancellationToken cancellation) =>
        ConnectAsync(wait => CastConnection.OpenAsync(speaker.Host, speaker.Port, wait), TimeProvider.System, cancellation);

    internal static async Task<CastSession> ConnectAsync(
        Func<CancellationToken, Task<CastConnection>> open, TimeProvider clock, CancellationToken cancellation)
    {
        var session = new CastSession(open, clock);
        try
        {
            await session.JoinAsync(cancellation);
            return session;
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }
    }

    public async Task PlayAsync(IReadOnlyList<CastSong> songs, TimeSpan at, CancellationToken cancellation = default)
    {
        var mine = Interlocked.Increment(ref loads);
        await turn.WaitAsync(cancellation);
        try
        {
            if (mine != Volatile.Read(ref loads) || songs.Count == 0)
            {
                return;
            }

            var player = app is { Id: PlayerApp } running ? running : await LaunchAsync(PlayerApp, cancellation);
            if (mine != Volatile.Read(ref loads))
            {
                return;
            }

            rateSetFor = null;
            await line.AskAsync(player.Transport, MediaWords, new JsonObject
            {
                ["type"] = "QUEUE_LOAD",
                ["sessionId"] = player.Session,
                ["items"] = new JsonArray([.. songs.Select((song, n) => song.Item(n == 0 ? at : TimeSpan.Zero))]),
                ["startIndex"] = 0,
                ["repeatMode"] = "REPEAT_OFF",
            }, cancellation);
        }
        finally
        {
            turn.Release();
        }
    }

    public async Task<YouTubeScreen?> OpenYouTubeAsync(CancellationToken cancellation)
    {
        var mine = Interlocked.Increment(ref loads);
        await turn.WaitAsync(cancellation);
        try
        {
            if (mine != Volatile.Read(ref loads))
            {
                return null;
            }

            if (!ShowsYouTube)
            {
                try
                {
                    await LaunchAsync(YouTubeMusicApp, cancellation);
                }
                catch (CastRefusedException)
                {
                    await LaunchAsync(YouTubeApp, cancellation);
                }
            }

            // It has a screen id once it has reached YouTube, and may not answer before.
            for (var waited = 0; screen is null && waited < 100; waited++)
            {
                if (waited % 20 == 0 && app is { } player)
                {
                    line.Say(player.Transport, YouTubeWords, new JsonObject { ["type"] = "getMdxSessionStatus" });
                    line.Tell(player.Transport, MediaWords, new JsonObject { ["type"] = "GET_STATUS" });
                }

                await Task.Delay(100, cancellation);
            }

            return screen is { } id ? new(id, app is { Id: YouTubeMusicApp }) : throw new CastRefusedException("NO_SCREEN");
        }
        finally
        {
            turn.Release();
        }
    }

    public async Task FollowWithAsync(IReadOnlyList<CastSong> songs, CancellationToken cancellation = default)
    {
        var mine = Volatile.Read(ref loads);
        await turn.WaitAsync(cancellation);
        try
        {
            if (mine != Volatile.Read(ref loads) || app is not { } player)
            {
                return;
            }

            var said = await line.AskAsync(player.Transport, MediaWords, Media("QUEUE_GET_ITEM_IDS"), cancellation);
            var status = await line.AskAsync(player.Transport, MediaWords, new JsonObject { ["type"] = "GET_STATUS" }, cancellation);
            var current = CastStatus.Number(((status["status"] as JsonArray)?.FirstOrDefault() as JsonObject)?["currentItemId"]);
            var others = (said["itemIds"] as JsonArray ?? []).Select(CastStatus.Number).OfType<double>().Where(id => id != current).ToList();
            if (current is not null && others.Count > 0)
            {
                await line.AskAsync(player.Transport, MediaWords, Media("QUEUE_REMOVE",
                    ("itemIds", new JsonArray([.. others.Select(id => JsonValue.Create((int)id))]))), cancellation);
            }
        }
        finally
        {
            turn.Release();
        }

        await AddAsync(songs, cancellation);
    }

    public async Task AddAsync(IReadOnlyList<CastSong> songs, CancellationToken cancellation = default)
    {
        var mine = Volatile.Read(ref loads);
        await turn.WaitAsync(cancellation);
        try
        {
            if (mine == Volatile.Read(ref loads) && songs.Count > 0 && app is { } player)
            {
                await line.AskAsync(player.Transport, MediaWords, Media("QUEUE_INSERT",
                    ("items", new JsonArray([.. songs.Select(song => song.Item(TimeSpan.Zero))]))), cancellation);
            }
        }
        finally
        {
            turn.Release();
        }
    }

    public void Resume() => Tell("PLAY");

    public void Pause() => Tell("PAUSE");

    public void Seek(TimeSpan at) => Tell("SEEK", ("currentTime", at.TotalSeconds));

    public void Jump(int songs) => Tell("QUEUE_UPDATE", ("jump", songs));

    /// <summary>How fast it plays, for this song and the ones after it. Google's player takes half speed to double.</summary>
    public void SetRate(double rate)
    {
        wantedRate = Math.Clamp(rate, 0.5, 2);
        rateSetFor = null;
        KeepRate();
    }

    public void SetVolume(double level)
    {
        Volume = Math.Clamp(level, 0, 1);
        line.Tell(CastConnection.Platform, ReceiverWords, new JsonObject
        {
            ["type"] = "SET_VOLUME", ["volume"] = new JsonObject { ["level"] = Volume },
        });
        VolumeChanged?.Invoke();
    }

    public void SetMuted(bool muted)
    {
        Muted = muted;
        line.Tell(CastConnection.Platform, ReceiverWords, new JsonObject
        {
            ["type"] = "SET_VOLUME", ["volume"] = new JsonObject { ["muted"] = muted },
        });
        VolumeChanged?.Invoke();
    }

    /// <summary>A group's speakers, each with its own volume. Empty for a speaker alone.</summary>
    public Task<IReadOnlyList<GroupMember>> MembersAsync(CancellationToken cancellation) => MembersAsync(line, cancellation);

    /// <summary>The same, asked of a group nothing is playing on.</summary>
    public static async Task<IReadOnlyList<GroupMember>> MembersAsync(Speaker group, CancellationToken cancellation)
    {
        await using var line = await CastConnection.OpenAsync(group.Host, group.Port, cancellation);
        line.Start();
        return await MembersAsync(line, cancellation);
    }

    private static async Task<IReadOnlyList<GroupMember>> MembersAsync(CastConnection line, CancellationToken cancellation)
    {
        var said = await line.AskAsync(CastConnection.Platform, GroupWords, new JsonObject { ["type"] = "GET_STATUS" }, cancellation);
        return [.. ((said["status"] as JsonObject)?["devices"] as JsonArray ?? []).OfType<JsonObject>()
            .Where(device => CastStatus.Word(device["deviceId"]) is not null)
            .Select(device => new GroupMember(
                Speaker.SameId(CastStatus.Word(device["deviceId"])!),
                CastStatus.Word(device["name"]) ?? string.Empty,
                CastStatus.Number((device["volume"] as JsonObject)?["level"]) ?? 0))];
    }

    /// <summary>
    /// Asks a speaker how it is, touching nothing it is playing, and says how long it took to answer once the line was open.
    /// One that can't be reached throws as opening a line to it does.
    /// </summary>
    public static Task<TimeSpan> AnswersInAsync(Speaker speaker, CancellationToken cancellation) =>
        AnswersInAsync(wait => CastConnection.OpenAsync(speaker.Host, speaker.Port, wait), cancellation);

    internal static async Task<TimeSpan> AnswersInAsync(Func<CancellationToken, Task<CastConnection>> open, CancellationToken cancellation)
    {
        await using var line = await open(cancellation);
        line.Start();
        var asked = Stopwatch.GetTimestamp();
        await line.AskAsync(CastConnection.Platform, ReceiverWords, new JsonObject { ["type"] = "GET_STATUS" }, cancellation);
        return Stopwatch.GetElapsedTime(asked);
    }

    /// <summary>Sets one speaker's own volume, in a group or not.</summary>
    public static async Task SetVolumeAsync(Speaker speaker, double level, CancellationToken cancellation)
    {
        await using var line = await CastConnection.OpenAsync(speaker.Host, speaker.Port, cancellation);
        line.Start();
        await line.AskAsync(CastConnection.Platform, ReceiverWords, new JsonObject
        {
            ["type"] = "SET_VOLUME", ["volume"] = new JsonObject { ["level"] = Math.Clamp(level, 0, 1) },
        }, cancellation);
    }

    /// <summary>Closes the player on the speaker, which goes back to what it does when idle, and the line.</summary>
    public async Task LeaveAsync(CancellationToken cancellation)
    {
        Interlocked.Exchange(ref ended, 1);
        if (app is { } mine)
        {
            try
            {
                await line.AskAsync(CastConnection.Platform, ReceiverWords, new JsonObject { ["type"] = "STOP", ["sessionId"] = mine.Session }, cancellation);
            }
            catch (Exception e) when (e is IOException or TimeoutException or CastRefusedException or OperationCanceledException)
            {
                // gone already, which is what was wanted
            }
        }

        await DisposeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        Interlocked.Exchange(ref ended, 1);
        await closing.CancelAsync();
        if (line is not null)
        {
            await line.DisposeAsync();
        }
    }

    private async Task JoinAsync(CancellationToken cancellation)
    {
        var joined = await open(cancellation);
        var steady = false;
        joined.Heard += Hear;
        joined.Lost += () =>
        {
            if (Volatile.Read(ref steady))
            {
                _ = Task.Run(RejoinAsync);
            }
        };
        line = joined;
        joined.Start();
        try
        {
            await joined.AskAsync(CastConnection.Platform, ReceiverWords, new JsonObject { ["type"] = "GET_STATUS" }, cancellation);
            Volatile.Write(ref steady, true);
        }
        catch
        {
            await joined.DisposeAsync();
            throw;
        }
    }

    // The Wi-Fi blinked. The speaker plays on meanwhile from what it has, so the line is taken up again where it was.
    private async Task RejoinAsync()
    {
        for (var left = RejoinTries; left > 0 && Volatile.Read(ref ended) == 0; left--)
        {
            try
            {
                await JoinAsync(closing.Token);
                if (app is { } mine)
                {
                    await line.AskAsync(mine.Transport, MediaWords, new JsonObject { ["type"] = "GET_STATUS" }, closing.Token);
                }

                return;
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                if (left > 1)
                {
                    await Task.Delay(RejoinEvery, clock).ConfigureAwait(false);
                }
            }
        }

        End(SessionEnd.Lost);
    }

    private async Task<App> LaunchAsync(string id, CancellationToken cancellation)
    {
        Status = CastStatus.Nothing;
        launching = id;
        screen = null;
        try
        {
            await line.AskAsync(CastConnection.Platform, ReceiverWords, new JsonObject { ["type"] = "LAUNCH", ["appId"] = id }, cancellation);
            // The answer may come before the app is up, and the status that follows says when it is.
            for (var waited = 0; app?.Id != id && waited < 50; waited++)
            {
                await Task.Delay(100, cancellation);
            }

            return app is { } mine && mine.Id == id ? mine : throw new CastRefusedException("LAUNCH_ERROR");
        }
        finally
        {
            launching = null;
        }
    }

    private void Hear(string from, string about, JsonObject words)
    {
        var type = CastStatus.Word(words["type"]);
        if (about == ReceiverWords && type == "RECEIVER_STATUS" && words["status"] is JsonObject status)
        {
            HearVolume(status["volume"] as JsonObject);
            HearApps(status["applications"] as JsonArray);
        }
        else if (about == YouTubeWords && type == "mdxSessionStatus" && from == app?.Transport)
        {
            screen = CastStatus.Word((words["data"] as JsonObject)?["screenId"]) ?? screen;
        }
        else if (about == MediaWords && type == "MEDIA_STATUS" && from == app?.Transport
            && CastStatus.Read(words, Status, clock.GetUtcNow()) is { } said)
        {
            Status = said;
            KeepRate();
            StatusChanged?.Invoke();
        }
    }

    private void HearVolume(JsonObject? volume)
    {
        var level = CastStatus.Number(volume?["level"]) ?? Volume;
        var muted = volume?["muted"] is JsonValue said && said.TryGetValue<bool>(out var quiet) ? quiet : Muted;
        if (level != Volume || muted != Muted)
        {
            (Volume, Muted) = (level, muted);
            VolumeChanged?.Invoke();
        }
    }

    // Everything that happens on a speaker is an app: while ours is the one, it is Score's.
    private void HearApps(JsonArray? apps)
    {
        var running = (apps ?? []).OfType<JsonObject>()
            .Select(one => (Id: CastStatus.Word(one["appId"]), Session: CastStatus.Word(one["sessionId"]), Transport: CastStatus.Word(one["transportId"])))
            .FirstOrDefault(one => one is { Id: not null, Session: not null, Transport: not null });
        if (running.Session is not null && running.Session == app?.Session)
        {
            return;
        }

        if (launching is { } wanted)
        {
            app = running is { Id: { } id, Session: { } session, Transport: { } transport } && id == wanted ? new(id, session, transport) : null;
        }
        else if (app is not null)
        {
            app = null;
            End(SessionEnd.Taken);
        }
    }

    private void End(SessionEnd how)
    {
        if (Interlocked.Exchange(ref ended, 1) == 0)
        {
            Ended?.Invoke(how);
        }
    }

    // Each song starts at the usual speed, so a podcast's own is asked for again with every episode.
    private void KeepRate()
    {
        if (app is { Id: PlayerApp } && Status is { State: CastState.Playing, Address: { } playing } && playing != rateSetFor && Math.Abs(Status.Rate - wantedRate) > 0.01)
        {
            rateSetFor = playing;
            Tell("SET_PLAYBACK_RATE", ("playbackRate", wantedRate));
        }
    }

    private void Tell(string type, params (string Name, JsonNode Value)[] with)
    {
        if (app is { } player && Status.Session != 0)
        {
            line.Tell(player.Transport, MediaWords, Media(type, with));
        }
    }

    private JsonObject Media(string type, params (string Name, JsonNode Value)[] with)
    {
        var words = new JsonObject { ["type"] = type, ["mediaSessionId"] = Status.Session };
        foreach (var (name, value) in with)
        {
            words[name] = value;
        }

        return words;
    }
}
