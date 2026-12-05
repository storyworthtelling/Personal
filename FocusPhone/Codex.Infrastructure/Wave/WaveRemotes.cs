using Codex.Domain.Audio;
using Watch.Domain.Wave;

namespace Codex.Infrastructure.Wave;

/// <summary>What the phone's player is to do for a control from the wrist.</summary>
public abstract record RemotePlan;

/// <summary>Nothing to carry out: answer with <paramref name="Outcome"/>.</summary>
public sealed record RemoteAnswer(RemoteOutcome Outcome) : RemotePlan;

/// <summary>What the phone's player is asked to do with what it holds.</summary>
public enum PlayerAct
{
    Play,
    Pause,
    Next,
    Previous,
    Seek,
    Volume,

    /// <summary>Pause: the wrist takes it up where it is (a move to the watch), and the phone's sitting lets the play go.</summary>
    HandToWrist,
}

/// <summary>An act on what the phone's player holds, with what it needs: a place for a seek, a level for the volume, the item for a hand-over.</summary>
public sealed record ActOnPlayer(PlayerAct Act, TimeSpan Position = default, int Level = 0, string? MediaId = null) : RemotePlan;

/// <summary>
/// Start one of Score's queues on the phone (<paramref name="MediaIds"/>, Score's media ids, at <paramref name="Index"/>)
/// from <paramref name="From"/>, playing or paused; <paramref name="TakenFromWrist"/> when it is a move from the watch.
/// </summary>
public sealed record StartOnPhone(WaveMedium Medium, IReadOnlyList<string> MediaIds, int Index, TimeSpan From, bool Play, bool TakenFromWrist) : RemotePlan;

/// <summary>
/// Score's answer to a control from the wrist (A19, A20, A62, P14 C2), pure: an act on what the phone's player holds, a
/// queue to start, or why not. A queue item starts by Score's own rules: an episode from where it was left, less the
/// catch-up rewind, a track from its start (<c>PodcastsArea</c>, <c>MusicLibrary</c>); a move to the phone takes the
/// wrist's playback up where it is now (<see cref="PlaybackOwner.Where"/>); a move to the watch pauses the phone, and a
/// track that plays only through the phone stays where it is.
/// </summary>
public static class WaveRemotes
{
    public static RemotePlan Plan(
        WaveRemote remote, PlayerState? state, WaveLibrary library, Func<WaveMedium, IReadOnlyList<string>> queueOf,
        IReadOnlyCollection<PlaybackProgress> progress, (NowPlaying Now, TimeSpan HeardAgo)? wrist, DateTimeOffset now)
    {
        var loaded = state?.MediaId is not null;
        switch (remote.Command)
        {
            case RemoteCommand.Play when remote is { Item: { } item, Medium: { } medium }:
                return StartItem(medium, item, library, queueOf, progress, now);
            case RemoteCommand.Play:
                return loaded ? new ActOnPlayer(PlayerAct.Play) : Nothing;
            case RemoteCommand.Pause:
                return loaded ? new ActOnPlayer(PlayerAct.Pause) : Nothing;
            case RemoteCommand.Next:
                return loaded ? new ActOnPlayer(PlayerAct.Next) : Nothing;
            case RemoteCommand.Previous:
                return loaded ? new ActOnPlayer(PlayerAct.Previous) : Nothing;
            case RemoteCommand.Seek when loaded:
                var to = remote.Position ?? TimeSpan.Zero;
                return new ActOnPlayer(PlayerAct.Seek, state!.Duration > TimeSpan.Zero && to > state.Duration ? state.Duration : to);
            case RemoteCommand.Seek:
                return Nothing;
            case RemoteCommand.Volume:
                return new ActOnPlayer(PlayerAct.Volume, Level: Math.Clamp(remote.Level ?? 0, 0, WaveLimits.Loudest));
            case RemoteCommand.Move when remote.To == WaveSide.Watch:
                return ToWrist(state, library);
            case RemoteCommand.Move:
                return FromWrist(state, library, queueOf, wrist);
            default:
                return new RemoteAnswer(RemoteOutcome.Failed);
        }
    }

    /// <summary>
    /// Whether a plan needs Score's playback service up before it is carried out (the release C fix round, finding 4): a start
    /// does (play on the phone, a move to it), and connects to the service when Score isn't open; an act on what the player
    /// holds does not, since with no service there is nothing held to act on.
    /// </summary>
    public static bool Wakes(RemotePlan plan) => plan is StartOnPhone;

    private static readonly RemoteAnswer Nothing = new(RemoteOutcome.Nothing);

    // A queue item from the wrist, started by Score's own rules: its queue pruned to what plays before the index is taken
    // (QueueStart), an episode resumed less the catch-up rewind (PodcastsArea), a track from its start (MusicLibrary).
    private static RemotePlan StartItem(
        WaveMedium medium, string item, WaveLibrary library, Func<WaveMedium, IReadOnlyList<string>> queueOf,
        IReadOnlyCollection<PlaybackProgress> progress, DateTimeOffset now)
    {
        if (library.MediaId(medium, item) is not { } mediaId)
        {
            return new RemoteAnswer(RemoteOutcome.Unknown);
        }
        var start = QueueStart.Locate(queueOf(medium), id => library.Item(id) is { } known && known.Medium == medium, mediaId);
        if (!start.Found)
        {
            return new RemoteAnswer(RemoteOutcome.Unknown);
        }
        var from = medium == WaveMedium.Podcast
            ? new PlaybackProgressBook(progress).ResumeWithRewind(mediaId, now) ?? TimeSpan.Zero
            : TimeSpan.Zero;
        return new StartOnPhone(medium, start.Ids, start.Index, from, Play: true, TakenFromWrist: false);
    }

    // The phone plays and the owner moves it to the watch: the phone pauses; a track only the phone plays stays.
    private static RemotePlan ToWrist(PlayerState? state, WaveLibrary library)
    {
        if (state?.MediaId is not { } mediaId)
        {
            return Nothing;
        }
        if (library.Item(mediaId) is not { } item || library.PlaysOnPhoneOnly(item.Id))
        {
            return new RemoteAnswer(RemoteOutcome.Failed);
        }
        return new ActOnPlayer(PlayerAct.HandToWrist, state.Position, MediaId: mediaId);
    }

    // The watch plays and the owner moves it here: the phone takes it up where it is now, in its queue when it is there.
    private static RemotePlan FromWrist(
        PlayerState? state, WaveLibrary library, Func<WaveMedium, IReadOnlyList<string>> queueOf, (NowPlaying Now, TimeSpan HeardAgo)? wrist)
    {
        if (wrist is not { } heard)
        {
            return Nothing;
        }
        var (now, ago) = heard;
        if (library.MediaId(now.Medium, now.Item) is not { } mediaId)
        {
            return new RemoteAnswer(RemoteOutcome.Unknown);
        }
        if (state is { Playing: true } && state.MediaId == mediaId)
        {
            return new RemoteAnswer(RemoteOutcome.Done);
        }

        var from = PlaybackOwner.Where(now, ago, library.Length(now.Item));
        var start = QueueStart.Locate(queueOf(now.Medium), id => library.Item(id) is { } known && known.Medium == now.Medium, mediaId);
        return start.Found
            ? new StartOnPhone(now.Medium, start.Ids, start.Index, from, now.Playing, TakenFromWrist: true)
            : new StartOnPhone(now.Medium, [mediaId], 0, from, now.Playing, TakenFromWrist: true);
    }
}

/// <summary>
/// The controls the phone has carried out, by the wrist's own id (P14 C2): a control heard twice is done once and answered
/// as it went. In memory only, the last <see cref="Most"/>: a control is a moment's, and the wrist names each one afresh.
/// </summary>
public sealed class RemoteBook
{
    public const int Most = 64;

    private readonly object gate = new();
    private readonly Queue<string> order = new();
    private readonly Dictionary<string, RemoteOutcome> outcomes = new(StringComparer.Ordinal);

    /// <summary>How a control already carried out went, or null for one not heard before.</summary>
    public RemoteOutcome? Heard(string id)
    {
        lock (gate)
        {
            return outcomes.TryGetValue(id, out var outcome) ? outcome : null;
        }
    }

    /// <summary>A control carried out, and how it went.</summary>
    public void Done(string id, RemoteOutcome outcome)
    {
        lock (gate)
        {
            if (!outcomes.ContainsKey(id))
            {
                order.Enqueue(id);
            }
            outcomes[id] = outcome;
            while (order.Count > Most)
            {
                outcomes.Remove(order.Dequeue());
            }
        }
    }
}
