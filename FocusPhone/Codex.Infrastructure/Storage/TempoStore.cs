using Codex.Domain.Music;
using Microsoft.Data.Sqlite;

namespace Codex.Infrastructure.Storage;

/// <summary>
/// The tempos Score has learned, in the music database beside the catalog and keyed by the song's id, owned or streamed.
///
/// A table of its own because the catalog's rows belong to the scan: it rewrites a row from the file's tags whenever the file
/// or the tag reader changes, and a tempo learned from anywhere else was wiped back to unknown each time.
/// </summary>
public sealed class TempoStore
{
    private readonly SqliteConnection connection;

    public TempoStore(SqliteConnection connection)
    {
        this.connection = connection;
        using var create = connection.CreateCommand();
        create.CommandText = """
            CREATE TABLE IF NOT EXISTS tempos (
                id TEXT NOT NULL PRIMARY KEY,
                bpm INTEGER NOT NULL,
                origin TEXT NOT NULL,
                askedAt INTEGER,
                heardVersion INTEGER NOT NULL DEFAULT 0,
                misses INTEGER NOT NULL DEFAULT 0
            )
            """;
        create.ExecuteNonQuery();
    }

    public IReadOnlyDictionary<string, TempoEntry> LoadAll()
    {
        using var select = connection.CreateCommand();
        select.CommandText = "SELECT id, bpm, origin, askedAt, heardVersion, misses FROM tempos";
        using var reader = select.ExecuteReader();
        var entries = new Dictionary<string, TempoEntry>(StringComparer.Ordinal);
        while (reader.Read())
        {
            entries[reader.GetString(0)] = new TempoEntry(
                reader.GetInt32(1),
                Enum.TryParse<TempoOrigin>(reader.GetString(2), out var origin) ? origin : TempoOrigin.None,
                reader.IsDBNull(3) ? null : new DateTimeOffset(reader.GetInt64(3), TimeSpan.Zero),
                reader.GetInt32(4),
                reader.GetInt32(5));
        }
        return entries;
    }

    public void Save(string id, TempoEntry entry)
    {
        using var upsert = connection.CreateCommand();
        upsert.CommandText = """
            INSERT INTO tempos (id, bpm, origin, askedAt, heardVersion, misses)
            VALUES ($id, $bpm, $origin, $askedAt, $heardVersion, $misses)
            ON CONFLICT (id) DO UPDATE SET
                bpm = excluded.bpm,
                origin = excluded.origin,
                askedAt = excluded.askedAt,
                heardVersion = excluded.heardVersion,
                misses = excluded.misses
            """;
        upsert.Parameters.AddWithValue("$id", id);
        upsert.Parameters.AddWithValue("$bpm", entry.Bpm);
        upsert.Parameters.AddWithValue("$origin", entry.Origin.ToString());
        upsert.Parameters.AddWithValue("$askedAt", (object?)entry.AskedAt?.UtcTicks ?? DBNull.Value);
        upsert.Parameters.AddWithValue("$heardVersion", entry.HeardVersion);
        upsert.Parameters.AddWithValue("$misses", entry.Misses);
        upsert.ExecuteNonQuery();
    }
}
