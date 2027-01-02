using Codex.Domain.Music;
using Storyworthtelling.Cast;

namespace Codex.Infrastructure.Casting;

/// <summary>
/// The streamed songs of a queue on a speaker, through the service's own player there. A run of them is handed over as a run
/// of files is (<see cref="SpeakerFiles"/>). When two in a row stay silent the way in is taken to be shut, and the rest are
/// refused at once: waiting for each would leave the room quiet for half a minute a song. Main thread only.
/// </summary>
public sealed class SpeakerStream : IStreamEngine
{
    private const int MostSilent = 2;

    // Then it is tried again: it may have been the Wi-Fi.
    private static readonly TimeSpan ShutFor = TimeSpan.FromMinutes(5);

    private readonly SpeakerFiles run;
    private readonly TimeProvider clock;
    private IReadOnlyList<StreamSong> songs = [];
    private int current;
    private DateTimeOffset? startedAt; // a song asked for and not heard yet
    private int silent;
    private DateTimeOffset silentAt;

    /// <param name="player">The service's player on the speaker. A song's address there is the queue's own.</param>
    /// <param name="address">The address of the song with this id at this place.</param>
    public SpeakerStream(
        ICastPlayer player, string service, TimeSpan patience, Func<int, string, string> address,
        Action<TimeSpan, Action> later, TimeProvider clock, Action<string> log)
    {
        (Service, Patience, this.clock) = (service, patience, clock);
        run = new SpeakerFiles(player,
            place => new CastSong(address(place, songs[place].Id), songs[place].Title, null, null, null, TimeSpan.Zero, null), later, clock, log);
        run.Moved += place =>
        {
            Heard();
            current = place;
            Moved?.Invoke(place);
        };
        run.Ended += () =>
        {
            Heard();
            TrackEnded?.Invoke(songs[current].Id);
        };
        run.Failed += () =>
        {
            startedAt = null;
            Silence();
            PlaybackError?.Invoke(StreamFailure.Unexpected, null);
        };
        run.StateChanged += () =>
        {
            if (run.State == StreamEngineState.Playing)
            {
                Heard();
            }

            StateChanged?.Invoke();
        };
        run.TakenAway += () => PlayingChanged?.Invoke(false);
        run.GivenBack += () => PlayingChanged?.Invoke(true);
    }

    public string Service { get; }

    public TimeSpan Patience { get; }

    public event Action<string?>? TrackEnded;

    public event Action<StreamFailure, string?>? PlaybackError;

    public event Action? StateChanged;

    public event Action<bool>? PlayingChanged;

    public event Action<int>? Moved;

    public StreamEngineState State => run.State;

    public string? StateName => run.State.ToString();

    public double PositionSeconds => run.PositionSeconds;

    public double? DurationSeconds => run.DurationSeconds;

    public StreamPreview? Preview => null;

    public void Queue(IReadOnlyList<StreamSong> queued, int place) => (songs, current) = (queued, place);

    public void Edit(IReadOnlyList<StreamSong> queued, PlaceShift shift)
    {
        songs = queued;
        if (shift.Moved(current) is not { } place)
        {
            return;
        }

        current = place;
        if (run.HasSong)
        {
            run.Follow(place, [.. From(place).Skip(1)]);
        }
    }

    public void Load(string songId)
    {
        if (startedAt is { } asked && clock.GetUtcNow() - asked >= Patience)
        {
            Silence();
        }

        startedAt = null;
        run.Load([.. From(current)]);
    }

    public void Play()
    {
        if (silent >= MostSilent && clock.GetUtcNow() - silentAt < ShutFor)
        {
            PlaybackError?.Invoke(StreamFailure.NotAllowed, null);
            return;
        }

        startedAt ??= run.State == StreamEngineState.Playing ? null : clock.GetUtcNow();
        run.Play();
    }

    public void Pause()
    {
        if (startedAt is { } asked && clock.GetUtcNow() - asked < Patience)
        {
            startedAt = null; // stopped before it had its chance
        }

        run.Pause();
    }

    public void Seek(double seconds) => run.Seek(seconds);

    public void Release() => run.Release();

    private void Silence() => (silent, silentAt) = (silent + 1, clock.GetUtcNow());

    private void Heard() => (startedAt, silent) = (null, 0);

    private IEnumerable<int> From(int place) =>
        Enumerable.Range(place, Math.Max(0, songs.Count - place)).TakeWhile(at => songs[at].Id.Length > 0);
}
