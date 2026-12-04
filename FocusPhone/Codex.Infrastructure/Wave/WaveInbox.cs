using Codex.Domain.Audio;
using Codex.Domain.Music;
using Watch.Domain;
using Watch.Domain.Wave;
using Watch.Domain.Wave.Sources;

namespace Codex.Infrastructure.Wave;

/// <summary>
/// What Score reads when a message from the wrist needs it (P14 C2), each read only for a message that needs it: the
/// library, the two queues as stored and the edit last held for each, the progress book, what the player holds (null
/// when the playback service is not running), the podcast settings and the equalizer curve in force.
/// </summary>
public sealed record ScoreReads(
    Func<WaveLibrary> Library,
    Func<WaveMedium, IReadOnlyList<string>> Queue,
    Func<WaveMedium, QueueEdit?> HeldEdit,
    Func<IReadOnlyCollection<PlaybackProgress>> Progress,
    Func<PlayerState?> Player,
    Func<PlaybackSettingsSnapshot> PlaybackSettings,
    Func<EqualizerSettings?> Equalizer,
    Func<WaveMedium, DateTimeOffset?>? ChangedAt = null);

/// <summary>The time, and whether Listening Genius is on (off, nothing the wrist heard is kept).</summary>
public sealed record WaveConditions(DateTimeOffset Now, bool LearningEnabled);

/// <summary>What Score's listener is to do with one message from the wrist (P14 C2).</summary>
public abstract record WaveTurn(string Path);

/// <summary>An answer to send back on <paramref name="Path"/>, and what to log of it.</summary>
public sealed record WaveAnswer(string Path, WaveMessage Reply, WaveOutcome Outcome, int Count) : WaveTurn(Path);

/// <summary>A queue to answer with, and what to keep first: the edit, the order Score's store takes, the resume points.</summary>
public sealed record QueueTurn(WaveMedium Medium, WaveQueue Reply, QueueEdit Held, bool KeepEdit, IReadOnlyList<string>? Order, IReadOnlyList<ResumePoint> Resumes)
    : WaveTurn(WatchIdentity.WaveQueuePath);

/// <summary>A control to carry out on the phone's player, then answer (<see cref="WaveInbox.Carried"/>).</summary>
public sealed record RemoteTurn(WaveRemote Remote, RemotePlan Plan) : WaveTurn(WatchIdentity.WaveRemotePath);

/// <summary>What the wrist heard, to add to the history (through <see cref="ListeningOnce.Admit"/>), then answer.</summary>
public sealed record SignalsTurn(WaveSignals Signals, IReadOnlyList<ListeningEvent> Events) : WaveTurn(WatchIdentity.WaveSignalsPath);

/// <summary>A picture to read and shrink, then answer (<see cref="ArtRelay.Answer"/>).</summary>
public sealed record ArtTurn(ArtAsk Ask, string Picture) : WaveTurn(WatchIdentity.WaveArtPath);

/// <summary>Nothing to send: an ask for something Score does not have, a report held, or the watch's half arriving at the phone.</summary>
public sealed record WaveNoTurn(string Path, WaveOutcome? Outcome) : WaveTurn(Path);

/// <summary>
/// Score's listener's decisions (P14 C2), pure, in the shape Post's <c>DashInbox</c> gave Dash: each message from the wrist
/// becomes an answer read from Score's own stores and rules, or a plan for the head to carry out through Score's own code.
/// The head serialises messages, so a look in a book and its write are one step.
/// </summary>
public static class WaveInbox
{
    /// <param name="art">The picture behind an art ask, or null: the head's lookup over Score's art stores.</param>
    public static WaveTurn Turn(
        WaveMessage message, ScoreReads reads, PositionBook positions, RemoteBook remotes, Func<ArtAsk, WaveLibrary, string?> art,
        WaveConditions conditions)
    {
        switch (message)
        {
            case LibraryAsk ask:
                return reads.Library().Page(ask) is { } page
                    ? new WaveAnswer(message.Path, page, WaveOutcome.Answered, Count(page))
                    : new WaveNoTurn(message.Path, WaveOutcome.Unknown);
            case QueueAsk ask:
            {
                var now = Current(ask.Medium, reads, conditions.Now);
                return new QueueTurn(ask.Medium, now.Queue, now.Held, now.Minted, null, []);
            }
            case WaveQueue heard:
            {
                var now = Current(heard.Medium, reads, conditions.Now);
                var merged = WaveQueues.Heard(heard, now, reads.Library(), reads.Progress(), conditions.Now);
                // The edit is kept when it is new: the phone's own, noticed now, or the wrist's, which won.
                var kept = now.Minted || QueueMerge.IsLater(heard, now.Queue);
                return new QueueTurn(heard.Medium, merged.Answer, merged.Held, kept, merged.Order, merged.Resumes);
            }
            case PositionAsk:
                return new WaveAnswer(message.Path, positions.Report(reads.Player(), reads.Library(), conditions.Now), WaveOutcome.Answered, 1);
            case WavePosition report:
                positions.Heard(report, conditions.Now);
                return new WaveNoTurn(message.Path, WaveOutcome.Merged);
            case WaveRemote remote:
                if (remotes.Heard(remote.Id) is { } went)
                {
                    // Heard again: answered as it went, and never carried out a second time.
                    return new WaveAnswer(message.Path, new RemoteDone(remote.Id, went), WaveOutcome.Done, 0);
                }
                return new RemoteTurn(remote, WaveRemotes.Plan(
                    remote, reads.Player(), reads.Library(), reads.Queue, reads.Progress(), positions.Wrist(conditions.Now), conditions.Now));
            case WaveSignals signals:
                return conditions.LearningEnabled
                    ? new SignalsTurn(signals, WaveSignalsIntake.Events(signals, reads.Library()))
                    : new WaveAnswer(message.Path, new SignalsKept(signals.Id, 0), WaveOutcome.Kept, 0);
            case SettingsAsk:
                return new WaveAnswer(message.Path, WaveSettingsRelay.From(reads.PlaybackSettings(), reads.Equalizer()), WaveOutcome.Answered, 1);
            case ArtAsk ask:
                return art(ask, reads.Library()) is { } picture
                    ? new ArtTurn(ask, picture)
                    : new WaveNoTurn(message.Path, WaveOutcome.Unknown);
            default:
                // A page, an answer to a control, a count kept, the settings or a picture: Score's own answers, read only on the wrist.
                return new WaveNoTurn(message.Path, null);
        }
    }

    /// <summary>A control carried out (or not): the answer, kept in the book so a control heard again is answered alike.</summary>
    public static RemoteDone Carried(RemoteTurn turn, bool went, RemoteBook remotes)
    {
        var outcome = turn.Plan is RemoteAnswer { Outcome: var planned } ? planned : went ? RemoteOutcome.Done : RemoteOutcome.Failed;
        remotes.Done(turn.Remote.Id, outcome);
        return new RemoteDone(turn.Remote.Id, outcome);
    }

    /// <summary>The sources contract's turn: the answer, always one.</summary>
    public static SourceMessage Source(SourceAsk ask, Func<WaveLibrary> library) => WaveSources.Answer(ask, library());

    private static QueueNow Current(WaveMedium medium, ScoreReads reads, DateTimeOffset now) =>
        WaveQueues.Current(medium, reads.Queue(medium), reads.HeldEdit(medium), reads.Progress(), reads.Library(), now, reads.ChangedAt?.Invoke(medium));

    private static int Count(WaveMessage page) => page switch
    {
        LibraryTracks tracks => tracks.Tracks.Count,
        LibraryPlaylists playlists => playlists.Playlists.Count,
        LibraryEpisodes episodes => episodes.Episodes.Count,
        _ => 0,
    };
}
