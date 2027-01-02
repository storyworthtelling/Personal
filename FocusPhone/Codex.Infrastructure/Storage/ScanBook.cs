using Codex.Domain.Music;
using Microsoft.Data.Sqlite;

namespace Codex.Infrastructure.Storage;

/// <summary>
/// What the library scan remembers between runs beside the songs themselves: the files it couldn't read, and the long ones
/// still waiting for their second look. In the music database, keyed by Drive file id.
/// </summary>
public sealed class ScanBook
{
    private readonly SqliteConnection connection;

    public ScanBook(SqliteConnection connection)
    {
        this.connection = connection;
        Run("""
            CREATE TABLE IF NOT EXISTS scanTroubles (
                id TEXT NOT NULL PRIMARY KEY,
                modifiedTimeTicks INTEGER NOT NULL,
                sizeBytes INTEGER NOT NULL,
                tries INTEGER NOT NULL,
                triedAt INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS longLooks (id TEXT NOT NULL PRIMARY KEY, tries INTEGER NOT NULL DEFAULT 0);
            """);
    }

    public IReadOnlyDictionary<string, FileTrouble> Troubles()
    {
        using var select = connection.CreateCommand();
        select.CommandText = "SELECT id, modifiedTimeTicks, sizeBytes, tries, triedAt FROM scanTroubles";
        using var reader = select.ExecuteReader();
        var troubles = new Dictionary<string, FileTrouble>(StringComparer.Ordinal);
        while (reader.Read())
        {
            troubles[reader.GetString(0)] = new FileTrouble(
                new MusicFileVersion(reader.GetInt64(1), reader.GetInt64(2)), reader.GetInt32(3),
                new DateTimeOffset(reader.GetInt64(4), TimeSpan.Zero));
        }

        return troubles;
    }

    public void SaveTrouble(string id, FileTrouble trouble) => Run("""
        INSERT OR REPLACE INTO scanTroubles (id, modifiedTimeTicks, sizeBytes, tries, triedAt)
        VALUES ($id, $modified, $size, $tries, $at)
        """, ("$id", id), ("$modified", trouble.Version.ModifiedTimeTicks), ("$size", trouble.Version.SizeBytes),
        ("$tries", trouble.Tries), ("$at", trouble.TriedAt.UtcTicks));

    /// <summary>The file was read after all, or has left Drive.</summary>
    public void ForgetTrouble(string id) => Run("DELETE FROM scanTroubles WHERE id = $id", ("$id", id));

    /// <summary>Puts a file down for its second look, starting its tries over.</summary>
    public void OweLook(string id) => Run("INSERT OR REPLACE INTO longLooks (id, tries) VALUES ($id, 0)", ("$id", id));

    /// <summary>The looks still owed, the least tried first.</summary>
    public IReadOnlyList<LongLook> Looks()
    {
        using var select = connection.CreateCommand();
        select.CommandText = "SELECT id, tries FROM longLooks ORDER BY tries, rowid";
        using var reader = select.ExecuteReader();
        var looks = new List<LongLook>();
        while (reader.Read())
        {
            looks.Add(new LongLook(reader.GetString(0), reader.GetInt32(1)));
        }

        return looks;
    }

    /// <summary>Counted before the look begins, so one that ends the run with it still counts.</summary>
    public void BeginLook(string id) => Run("UPDATE longLooks SET tries = tries + 1 WHERE id = $id", ("$id", id));

    public void EndLook(string id) => Run("DELETE FROM longLooks WHERE id = $id", ("$id", id));

    private void Run(string sql, params (string Name, object Value)[] values)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in values)
        {
            command.Parameters.AddWithValue(name, value);
        }

        command.ExecuteNonQuery();
    }
}
