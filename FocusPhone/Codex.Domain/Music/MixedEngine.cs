namespace Codex.Domain.Music;

/// <summary>
/// One queue of the owner's files and streamed songs (the owner's ruling, Jan 2027: a playlist of both plays as one),
/// shared between the files' player and the streaming service's own engine. To whoever plays the queue it is one player.
///
/// <para>The seams are what it is for. A file is opened while the streamed song before it still plays. A streamed song is
/// started a moment before the file under it ends, by as long as the service says it needs, and the file gives way once it
/// sounds. And where the service can, the first streamed song is brought up as the queue starts, so its app doesn't have to
/// open in the middle.</para>
/// </summary>
public sealed class MixedEngine : IStreamEngine
{
    private const double CloseSeconds = 12;

    private static readonly TimeSpan Look = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan CloseLook = TimeSpan.FromMilliseconds(100);

    private readonly IStreamEngine stream;
    private readonly IFileRun files;
    private readonly IQueueClock clock;
    private readonly Action<string> log;
    private IReadOnlyList<StreamSong> songs = [];
    private MixedQueue queue = new([]);
    private int current;
    private bool onStream = true;
    private bool playing;
    private bool broughtUp;
    private bool bringing;

    // The streamed song being started under the end of a file, and the one that wouldn't, which isn't tried twice.
    private int? coming;
    private int? wouldntCome;

    /// <param name="here">
    /// Runs an act on the thread this is used on: a service's player may tell its events on one of its own.
    /// </param>
    /// <param name="log">One line for each hand-over, never a song.</param>
    public MixedEngine(IStreamEngine stream, IFileRun files, IQueueClock clock, Action<Action> here, Action<string> log)
    {
        this.stream = stream;
        this.files = files;
        this.clock = clock;
        this.log = log;

        stream.TrackEnded += _ => here(() => OnStream(() => TrackEnded?.Invoke(null)));
        stream.PlaybackError += (failure, code) => here(() => StreamFailed(failure, code));
        stream.StateChanged += () => here(StreamChanged);
        stream.PlayingChanged += sounding => here(() => OnStream(() => StreamTurned(sounding)));
        stream.Moved += place => here(() => OnStream(() => MoveTo(place)));
        stream.BroughtUp += () => here(DoneBringing);

        files.Moved += place =>
        {
            if (!onStream && place != current)
            {
                MoveTo(place);
            }
        };
        files.Ended += FileEnded;
        files.Failed += () =>
        {
            if (!onStream)
            {
                StopComing();
                PlaybackError?.Invoke(StreamFailure.Unexpected, FileFailed);
            }
        };
        files.StateChanged += () =>
        {
            if (!onStream)
            {
                StateChanged?.Invoke();
            }
        };
        files.TakenAway += () =>
        {
            if (!onStream)
            {
                StopComing();
                playing = false;
                PlayingChanged?.Invoke(false);
            }
        };
        files.GivenBack += () =>
        {
            if (!onStream)
            {
                StreamTurned(sounding: true);
            }
        };
    }

    /// <summary>The code a failure carries when it was the owner's own file that wouldn't play.</summary>
    public const string FileFailed = "FILE"; // not copy: a log word

    public event Action<string?>? TrackEnded;

    public event Action<StreamFailure, string?>? PlaybackError;

    public event Action? StateChanged;

    public event Action<bool>? PlayingChanged;

    public event Action<int>? Moved;

    public string Service => onStream ? stream.Service : "Drive"; // not copy: a log word

    public TimeSpan Patience => stream.Patience;

    public StreamEngineState State => onStream ? stream.State : files.State;

    public string? StateName => onStream ? stream.StateName : files.State.ToString();

    public double PositionSeconds => onStream ? stream.PositionSeconds : files.PositionSeconds;

    public double? DurationSeconds => onStream ? stream.DurationSeconds : files.DurationSeconds;

    public StreamPreview? Preview => onStream ? stream.Preview : null;

    /// <summary>A new queue: each song as the service knows it, with no id for a file.</summary>
    public void Take(IReadOnlyList<StreamSong> queued)
    {
        StopComing();
        StopBringing();
        Hold(queued);
        wouldntCome = null;
        broughtUp = false;
        files.Stop();
    }

    /// <summary>The queue was added to or cut while it plays, and the song playing is at this place now.</summary>
    public void Edit(IReadOnlyList<StreamSong> queued, int place, PlaceShift shift)
    {
        StopComing();
        Hold(queued);
        current = place;
        wouldntCome = wouldntCome is { } last ? shift.Moved(last) : null;
        stream.Edit(songs, shift);
        if (onStream)
        {
            files.Stop(); // what was opened ahead may not be next any more
        }
        else if (files.HasSong)
        {
            files.Follow(place, queue.FilesFrom(place + 1));
        }
    }

    void IStreamEngine.Edit(IReadOnlyList<StreamSong> songs, PlaceShift shift) => Edit(songs, shift.Moved(current) ?? current, shift);

    /// <summary>Puts the song at this place in hand.</summary>
    public void Go(int place)
    {
        StopComing();
        current = place;
        onStream = queue.IsStreamed(place);
        if (onStream)
        {
            files.Stop();
            StopBringing();
            stream.Queue(songs, place);
            stream.Load(songs[place].Id);
        }
        else
        {
            if (!bringing)
            {
                stream.Pause();
            }

            files.Load(queue.FilesFrom(place));
        }
    }

    void IStreamEngine.Load(string songId) => Go(current);

    public void Play()
    {
        playing = true;
        if (onStream)
        {
            broughtUp = true;
            stream.Play();
        }
        else
        {
            files.Play();
            BringUp();
        }

        LookIn(CloseLook);
    }

    public void Pause()
    {
        playing = false;
        StopComing();
        if (onStream)
        {
            stream.Pause();
        }
        else
        {
            files.Pause();
        }

        clock.Stop();
    }

    public void Seek(double seconds)
    {
        if (onStream)
        {
            stream.Seek(seconds);
        }
        else
        {
            StopComing();
            files.Seek(seconds);
        }
    }

    public void Release()
    {
        clock.Stop();
        stream.Release();
        files.Release();
    }

    private void Hold(IReadOnlyList<StreamSong> queued)
    {
        songs = queued;
        queue = new MixedQueue([.. queued.Select(song => song.Id.Length > 0)]);
    }

    private void StreamChanged()
    {
        if (onStream)
        {
            StateChanged?.Invoke();
        }
        else if (coming is not null && stream.State == StreamEngineState.Playing)
        {
            TakeOver(fade: true);
        }
    }

    private void StreamTurned(bool sounding)
    {
        playing = sounding;
        PlayingChanged?.Invoke(sounding);
        if (sounding)
        {
            LookIn(Look);
        }
    }

    private void OnStream(Action act)
    {
        if (onStream)
        {
            act();
        }
    }

    private void MoveTo(int place)
    {
        current = place;
        Moved?.Invoke(place);
    }

    // The service's app comes up as the queue starts, while the person is still looking at it, rather than in the middle.
    private void BringUp()
    {
        if (broughtUp || queue.NextStreamed(current) is not { } first)
        {
            return;
        }

        broughtUp = true;
        files.HoldFocus(false);
        bringing = true; // first, since it may say at once that it won't come
        if (!stream.BringUp(songs, first))
        {
            DoneBringing();
        }
    }

    private void DoneBringing()
    {
        if (bringing)
        {
            bringing = false;
            files.HoldFocus(true);
        }
    }

    // Its app may already be on its way up, so a pause, a seek or a skip to another file lets it arrive and wait.
    private void StopBringing()
    {
        if (bringing)
        {
            stream.Pause();
            DoneBringing();
        }
    }

    private void LookIn(TimeSpan wait) => clock.In(wait, Looked);

    private void Looked()
    {
        if (!playing)
        {
            return;
        }

        var left = DurationSeconds is { } length ? length - PositionSeconds : (double?)null;
        var next = current + 1;
        if (onStream && queue.IsFile(next) && State == StreamEngineState.Playing && left <= MixedQueue.FileReadyBefore.TotalSeconds)
        {
            files.Load(queue.FilesFrom(next));
        }
        else if (!onStream && files.OnLast && !bringing && queue.IsStreamed(next) && coming is null && wouldntCome != next
            && State == StreamEngineState.Playing && stream.NeedsToStart(next) is { Ticks: > 0 } needs && left <= needs.TotalSeconds)
        {
            coming = next;
            files.HoldFocus(false);
            stream.Queue(songs, next);
            stream.Load(songs[next].Id);
            stream.Play();
        }

        LookIn(!onStream && left <= CloseSeconds ? CloseLook : Look);
    }

    private void TakeOver(bool fade)
    {
        var place = coming!.Value;
        coming = null;
        onStream = true;
        log(fade ? "MIXED QUEUE file to stream, sounding" : "MIXED QUEUE file to stream, still starting"); // not copy: a log line
        if (fade)
        {
            files.GiveWay();
        }
        else
        {
            files.Stop();
            files.HoldFocus(true);
        }

        MoveTo(place);
    }

    private void FileEnded()
    {
        if (onStream)
        {
            return;
        }

        if (coming is not null)
        {
            TakeOver(fade: false);
            return;
        }

        TrackEnded?.Invoke(null);
    }

    private void StreamFailed(StreamFailure failure, string? code)
    {
        if (onStream)
        {
            PlaybackError?.Invoke(failure, code);
            return;
        }

        DoneBringing();
        if (coming is { } place)
        {
            // The file plays to its end, and the song gets its turn, and its say, then.
            coming = null;
            wouldntCome = place;
            files.HoldFocus(true);
        }
    }

    private void StopComing()
    {
        if (coming is not null)
        {
            coming = null;
            stream.Pause();
            files.HoldFocus(true);
        }
    }
}
