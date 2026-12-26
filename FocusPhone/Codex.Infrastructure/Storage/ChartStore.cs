using Codex.Domain.Charts;
using Codex.Infrastructure.Music;
using Microsoft.Data.Sqlite;

namespace Codex.Infrastructure.Storage;

/// <summary>
/// The charts Score has made, in the music database in a table of their own, keyed by the song's id, owned or streamed: a
/// scan rewrites the catalog's rows, and a streamed song's chart cost somebody a whole listen.
/// </summary>
public sealed class ChartStore
{
    private readonly SqliteConnection connection;

    public ChartStore(SqliteConnection connection)
    {
        this.connection = connection;
        using var create = connection.CreateCommand();
        create.CommandText = "CREATE TABLE IF NOT EXISTS charts (id TEXT NOT NULL PRIMARY KEY, chart TEXT NOT NULL)";
        create.ExecuteNonQuery();
    }

    /// <summary>Which songs have one, without reading any.</summary>
    public IReadOnlySet<string> Ids()
    {
        using var select = connection.CreateCommand();
        select.CommandText = "SELECT id FROM charts";
        using var reader = select.ExecuteReader();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        while (reader.Read())
        {
            ids.Add(reader.GetString(0));
        }
        return ids;
    }

    /// <summary>A song's chart, or null when it has none this build can read.</summary>
    public SongChart? Load(string id)
    {
        using var select = connection.CreateCommand();
        select.CommandText = "SELECT chart FROM charts WHERE id = $id";
        select.Parameters.AddWithValue("$id", id);
        return select.ExecuteScalar() is string text ? SongChartCodec.Read(text) : null;
    }

    public void Save(string id, SongChart chart)
    {
        using var upsert = connection.CreateCommand();
        upsert.CommandText = "INSERT INTO charts (id, chart) VALUES ($id, $chart) ON CONFLICT (id) DO UPDATE SET chart = excluded.chart";
        upsert.Parameters.AddWithValue("$id", id);
        upsert.Parameters.AddWithValue("$chart", SongChartCodec.Write(chart));
        upsert.ExecuteNonQuery();
    }
}
