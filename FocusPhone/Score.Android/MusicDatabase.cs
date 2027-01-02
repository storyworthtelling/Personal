using Android.Content;
using Codex.Infrastructure.Storage;
using Microsoft.Data.Sqlite;

namespace Score;

/// <summary>
/// Opens the app-private SQLite database backing the music catalog cache, so the
/// iPod browse renders instantly and offline. Mirrors the Communication app's
/// TimelineDatabase. Dispose after each unit of work.
/// </summary>
public sealed class MusicDatabase : IDisposable
{
    private readonly SqliteConnection connection;

    public MusicCatalogCache Catalog { get; }

    private MusicDatabase(SqliteConnection connection)
    {
        this.connection = connection;
        Catalog = new MusicCatalogCache(connection);
    }

    public static MusicDatabase Open(Context context) => new(Connect(context));

    /// <summary>The saved streamed songs alone, for a question asked as often as once a row.</summary>
    public static T WithSaved<T>(Context context, Func<SavedStreamStore, T> ask)
    {
        using var connection = Connect(context);
        return ask(new SavedStreamStore(connection));
    }

    // Written ahead, so the screens read while a scan writes, and a large scan doesn't wait on the disk at every batch.
    private static SqliteConnection Connect(Context context)
    {
        var path = Path.Combine(context.FilesDir!.AbsolutePath, "music.db");
        var connection = new SqliteConnection($"Data Source={path}");
        connection.Open();
        using var ahead = connection.CreateCommand();
        ahead.CommandText = "PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL;";
        ahead.ExecuteNonQuery();
        return connection;
    }

    public void Dispose() => connection.Dispose();
}
