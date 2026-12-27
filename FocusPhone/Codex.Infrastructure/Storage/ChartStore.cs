using System.Text;
using Codex.Domain.Charts;
using Codex.Infrastructure.Music;
using Microsoft.Data.Sqlite;

namespace Codex.Infrastructure.Storage;

/// <summary>
/// The charts Score has made, in the music database in a table of their own, keyed by the song's id, owned or streamed: a
/// scan rewrites the catalog's rows, and a streamed song's chart cost somebody a whole listen. Beside each are what its Drive
/// backup needs (<see cref="ChartBackup"/>): the song's name, when it last changed, and the copy Drive was last seen to hold.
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

        // The backup came after the first charts. Score opens the database from several threads at once, so the columns are
        // looked for again once nobody else can be adding them.
        if (Missing().Count > 0)
        {
            using var transaction = connection.BeginTransaction();
            foreach (var (column, kind) in Missing())
            {
                using var add = connection.CreateCommand();
                add.Transaction = transaction;
                add.CommandText = $"ALTER TABLE charts ADD COLUMN {column} {kind}";
                add.ExecuteNonQuery();
            }
            transaction.Commit();
        }
    }

    private List<(string Column, string Kind)> Missing()
    {
        using var info = connection.CreateCommand();
        info.CommandText = "SELECT name FROM pragma_table_info('charts')";
        using var reader = info.ExecuteReader();
        var missing = new List<(string Column, string Kind)> { ("name", "TEXT"), ("at", "INTEGER NOT NULL DEFAULT 0"), ("backed", "TEXT") };
        while (reader.Read())
        {
            missing.RemoveAll(column => column.Column == reader.GetString(0));
        }
        return missing;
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

    /// <param name="name">What the song is called, for its file in Drive.</param>
    /// <param name="at">When the chart was made or changed.</param>
    public void Save(string id, SongChart chart, string? name, DateTimeOffset at)
    {
        using var upsert = connection.CreateCommand();
        upsert.CommandText = """
            INSERT INTO charts (id, chart, name, at) VALUES ($id, $chart, $name, $at)
            ON CONFLICT (id) DO UPDATE SET chart = excluded.chart, name = excluded.name, at = excluded.at
            """;
        upsert.Parameters.AddWithValue("$id", id);
        upsert.Parameters.AddWithValue("$chart", SongChartCodec.Write(chart));
        upsert.Parameters.AddWithValue("$name", (object?)name ?? DBNull.Value);
        upsert.Parameters.AddWithValue("$at", at.UtcTicks);
        upsert.ExecuteNonQuery();
    }

    // ---- The backup ----

    /// <summary>Every chart as the backup compares it.</summary>
    public IReadOnlyList<KeptChart> Kept()
    {
        using var select = connection.CreateCommand();
        select.CommandText = "SELECT id, chart, at, backed FROM charts";
        using var reader = select.ExecuteReader();
        var kept = new List<KeptChart>();
        while (reader.Read())
        {
            var text = reader.GetString(1);
            kept.Add(new(CopyOf(reader.GetString(0), text, Encoding.UTF8.GetBytes(text), reader.GetInt64(2)), reader.IsDBNull(3) ? null : reader.GetString(3)));
        }
        return kept;
    }

    /// <summary>A chart as it goes to Drive, or null when the song has none.</summary>
    public (ChartCopy Copy, byte[] Text, string? Name)? ToSend(string id)
    {
        using var select = connection.CreateCommand();
        select.CommandText = "SELECT chart, at, name FROM charts WHERE id = $id";
        select.Parameters.AddWithValue("$id", id);
        using var reader = select.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        var text = reader.GetString(0);
        var bytes = Encoding.UTF8.GetBytes(text);
        return (CopyOf(id, text, bytes, reader.GetInt64(1)), bytes, reader.IsDBNull(2) ? null : reader.GetString(2));
    }

    /// <summary>Drive now holds this copy of the chart.</summary>
    public void Backed(string id, string md5)
    {
        using var update = connection.CreateCommand();
        update.CommandText = "UPDATE charts SET backed = $md5 WHERE id = $id";
        update.Parameters.AddWithValue("$id", id);
        update.Parameters.AddWithValue("$md5", md5);
        update.ExecuteNonQuery();
    }

    /// <summary>Keeps a backup as the song's chart. False when this build can't read it, or when the phone's chart is no longer
    /// the one (or the none) it was to take the place of.</summary>
    public bool Restore(ChartCopy copy, byte[] bytes, string? name, string? inPlaceOf)
    {
        var text = Encoding.UTF8.GetString(bytes);
        if (SongChartCodec.Read(text) is null)
        {
            return false;
        }

        using var transaction = connection.BeginTransaction();
        if (ToSend(copy.SongId)?.Copy.Md5 != inPlaceOf)
        {
            return false;
        }

        using var upsert = connection.CreateCommand();
        upsert.Transaction = transaction;
        upsert.CommandText = """
            INSERT INTO charts (id, chart, name, at, backed) VALUES ($id, $chart, $name, $at, $md5)
            ON CONFLICT (id) DO UPDATE SET chart = excluded.chart, name = coalesce(excluded.name, name), at = excluded.at, backed = excluded.backed
            """;
        upsert.Parameters.AddWithValue("$id", copy.SongId);
        upsert.Parameters.AddWithValue("$chart", text);
        upsert.Parameters.AddWithValue("$name", (object?)name ?? DBNull.Value);
        upsert.Parameters.AddWithValue("$at", copy.At.UtcTicks);
        upsert.Parameters.AddWithValue("$md5", ChartBackup.Md5(bytes));
        upsert.ExecuteNonQuery();
        transaction.Commit();
        return true;
    }

    private static ChartCopy CopyOf(string id, string text, byte[] bytes, long at) =>
        new(id, new DateTimeOffset(at, TimeSpan.Zero), ChartBackup.Md5(bytes), SongChartCodec.IsCorrected(text));
}
