using System.Diagnostics;
using Android.Content;
using Android.OS;
using Codex.Domain.Charts;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Ui.Http;
using Score.Google;
using Storyworthtelling.Diagnostics;

namespace Score;

/// <summary>
/// The chart being made, one song at a time, from the owner's own file or from what the microphone heard
/// (<see cref="ChartListening"/>). It runs on whichever page is showing and is kept
/// here, outside every screen, so leaving loses nothing; the sound is only ever in memory and goes when the chart is done.
/// </summary>
internal static class ChartJob
{
    private static readonly TimeSpan LongestRead = TimeSpan.FromMinutes(5);
    private static readonly Handler Main = new(Looper.MainLooper!);

    /// <summary>What the page shows: the step it is on, the song's loudness once it is read, and why it stopped if it did.</summary>
    /// <param name="Heard">What the microphone heard, for a song with no file to read; it goes when this does.</param>
    internal sealed record State(Track Track, int Step, IReadOnlyList<float>? Strokes, string? Problem, HeardSong? Heard = null);

    private static CancellationTokenSource? stop;

    /// <summary>The song being charted, or the last one that couldn't be. Read and set on the main thread.</summary>
    public static State? Current { get; private set; }

    /// <summary>A chart that finished and nobody has been told about yet.</summary>
    public static Track? Finished { get; set; }

    /// <summary>Raised on the main thread.</summary>
    public static event Action? Changed;

    public static void Start(Context context, ChartShelf shelf, Track track, HeardSong? heard = null)
    {
        if (Current is { Problem: null })
        {
            return;
        }

        var app = context.ApplicationContext!;
        var stopping = stop = new CancellationTokenSource();
        Current = new State(track, heard is null ? 0 : 1, null, null, heard);
        Changed?.Invoke();
        _ = Task.Factory.StartNew(() => Run(app, shelf, track, heard, stopping), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    /// <summary>Stops it, or puts away one that failed.</summary>
    public static void Stop()
    {
        stop?.Cancel();
        stop = null;
        Current = null;
        Changed?.Invoke();
    }

    private static void Run(Context context, ChartShelf shelf, Track track, HeardSong? heard, CancellationTokenSource stopping)
    {
        var token = stopping.Token;
        try
        {
            var took = Stopwatch.StartNew();
            var words = new LrcLibClient(HeadHttp.Shared).FetchAsync(track.ArtistName, track.Title, track.AlbumName, track.Duration, token);
            var sound = heard?.Sound ?? Read(context, track, token);
            var strokes = Loudness.Of(sound.Span);
            Report(state => state with { Strokes = strokes });

            var sung = words.GetAwaiter().GetResult();
            var last = -1;
            using var model = new TfLiteNoteModel(context);
            var chart = ChartMaker.Make(sound, model, sung, heard?.Loud ?? [], (step, _) =>
            {
                if ((int)step != last)
                {
                    last = (int)step;
                    Report(state => state with { Step = 1 + (int)step });
                }
            }, token);
            token.ThrowIfCancellationRequested();
            if (chart is null)
            {
                AudioDiagnostics.LogInfo("Chart", "CHART not made: no notes heard");
                Report(state => state with { Problem = ChartWords.NothingHeard });
                return;
            }

            chart = chart with { Piece = PieceFinder.Of(track, chart, sung) };
            shelf.Save(track.Id, chart);
            AudioDiagnostics.LogInfo("Chart", ChartWords.Log(chart, TimeSpan.FromSeconds((double)sound.Length / NoteFinder.SampleRate), took.Elapsed, sung.Timed));
            Main.Post(() =>
            {
                if (ReferenceEquals(stop, stopping))
                {
                    stop = null;
                    Current = null;
                    Finished = track;
                    Changed?.Invoke();
                }
            });
        }
        catch (System.OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Stopped by the owner.
        }
        catch (Exception e)
        {
            AudioDiagnostics.LogWarning("Chart", "Making a chart failed", e);
            Report(state => state with { Problem = $"The chart couldn’t be made: {PlainError.Describe(e, "Google Drive")}." });
        }

        void Report(Func<State, State> change) => Main.Post(() =>
        {
            if (ReferenceEquals(stop, stopping) && Current is { } state)
            {
                Current = change(state);
                Changed?.Invoke();
            }
        });
    }

    // The whole song, one channel, at the rate the notes are listened for.
    private static ReadOnlyMemory<float> Read(Context context, Track track, CancellationToken token)
    {
        IReadOnlyDictionary<string, MusicFileVersion> files;
        using (var database = MusicDatabase.Open(context))
        {
            files = database.Catalog.LoadVersions();
        }

        // A tag's length is often a second or two short of the sound.
        TimeSpan? length = track.Duration > TimeSpan.Zero ? track.Duration + TimeSpan.FromSeconds(2) : null;
        var room = (int)(Math.Min((length ?? ChartWords.Longest).TotalSeconds, ChartWords.Longest.TotalSeconds) * NoteFinder.SampleRate) + NoteFinder.SampleRate;
        var sound = new float[room];
        var count = 0;
        Resampler? resampler = null;
        DriveSound.Read(track, track.ClipStart ?? TimeSpan.Zero, length, new DeviceAccountTokenProvider(), files, LongestRead, (piece, rate) =>
        {
            resampler ??= new Resampler(rate, NoteFinder.SampleRate);
            resampler.Take(piece, Keep);
        }, token);
        resampler?.Finish(Keep);
        return sound.AsMemory(0, count);

        void Keep(float sample)
        {
            if (count < sound.Length)
            {
                sound[count++] = sample;
            }
        }
    }
}
