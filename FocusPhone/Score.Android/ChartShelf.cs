using Android.Content;
using Codex.Domain.Charts;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;

namespace Score;

/// <summary>The chord charts on this phone (<see cref="Codex.Infrastructure.Storage.ChartStore"/>), and the row that offers one.</summary>
public sealed class ChartShelf
{
    private readonly Context context;
    private readonly object writing = new();
    private volatile IReadOnlySet<string> made = new HashSet<string>();

    public ChartShelf(Context context)
    {
        this.context = context.ApplicationContext!;
        Scores = new ScoreFiles(Path.Combine(this.context.FilesDir!.AbsolutePath, "published-scores"));
        _ = Task.Run(() =>
        {
            try
            {
                Recount();
            }
            catch (Exception e)
            {
                AudioDiagnostics.LogWarning("Chart", "Counting the charts failed", e);
            }
        });
        ChartSync.OnOpen(this);
    }

    /// <summary>The published scores found for songs that have one (board 14).</summary>
    public ScoreFiles Scores { get; }

    private int version;

    /// <summary>Goes up whenever a chart is made or changed, for a page that has one open.</summary>
    public int Version => Volatile.Read(ref version);

    public bool Has(string id) => made.Contains(id);

    /// <summary>The chart's row on a song's long press, or null when there is none to offer.</summary>
    public (string Words, string? Detail)? Row(Track track) =>
        ChartWords.Row(track, Has(track.Id), ChartJob.Current is { Problem: null } job ? job.Track.DisplayTitle : null, Scores.Has(track.Id));

    public SongChart? Load(string id)
    {
        using var database = MusicDatabase.Open(context);
        return database.Catalog.Charts.Load(id) is { } chart ? ChartMaker.Renewed(chart) : null;
    }

    /// <summary>One write at a time, so quick changes land in the order they were made. Each goes to Drive a little after.</summary>
    public void Save(Track song, SongChart chart)
    {
        lock (writing)
        {
            using var database = MusicDatabase.Open(context);
            database.Catalog.Charts.Save(song.Id, chart, $"{song.DisplayTitle} · {song.DisplayArtist}", DateTimeOffset.UtcNow);
            made = database.Catalog.Charts.Ids();
            Interlocked.Increment(ref version);
        }

        ChartSync.Request();
    }

    /// <summary>Reads again which songs have one.</summary>
    internal void Recount()
    {
        lock (writing)
        {
            using var database = MusicDatabase.Open(context);
            made = database.Catalog.Charts.Ids();
            Interlocked.Increment(ref version);
        }
    }
}
