using Codex.Domain.Music;
using Microsoft.Data.Sqlite;

namespace Codex.Infrastructure.Storage;

/// <summary>
/// The songs saved from streaming services, a row each in the music database, in the order they were saved. They were one
/// JSON text in a preferences file, written whole at every change; with thousands saved, each cover that arrived rewrote
/// all of them. Each service's songs stand apart under its own <c>service</c> name.
/// </summary>
public sealed class SavedStreamStore
{
    private const string Columns =
        "service, id, title, artist, album, albumArtist, trackNumber, discNumber, genre, durationTicks, artRef, bpm, availability";

    private readonly SqliteConnection connection;

    public SavedStreamStore(SqliteConnection connection)
    {
        this.connection = connection;
        using var create = connection.CreateCommand();
        create.CommandText = """
            CREATE TABLE IF NOT EXISTS savedStreams (
                place INTEGER PRIMARY KEY AUTOINCREMENT,
                service TEXT NOT NULL,
                id TEXT NOT NULL,
                title TEXT NOT NULL,
                artist TEXT NOT NULL,
                album TEXT NOT NULL,
                albumArtist TEXT NOT NULL,
                trackNumber INTEGER NOT NULL,
                discNumber INTEGER NOT NULL,
                genre TEXT NOT NULL,
                durationTicks INTEGER NOT NULL,
                artRef TEXT,
                bpm INTEGER NOT NULL,
                availability TEXT NOT NULL,
                UNIQUE (service, id)
            );
            CREATE TABLE IF NOT EXISTS savedStreamsMoved (service TEXT NOT NULL PRIMARY KEY);
            """;
        create.ExecuteNonQuery();
    }

    /// <summary>
    /// Brings a service's songs across from where they were kept before, once. All or nothing: a phone that stops part-way
    /// does it again from the start.
    /// </summary>
    public void MoveIn(string service, Func<IReadOnlyList<Track>> before)
    {
        using (var moved = Command("SELECT 1 FROM savedStreamsMoved WHERE service = $service", service))
        {
            if (moved.ExecuteScalar() is not null)
            {
                return;
            }
        }

        var tracks = before();
        using var transaction = connection.BeginTransaction();
        Insert(service, tracks, transaction);
        using var mark = Command("INSERT OR IGNORE INTO savedStreamsMoved (service) VALUES ($service)", service);
        mark.Transaction = transaction;
        mark.ExecuteNonQuery();
        transaction.Commit();
    }

    public IReadOnlyList<Track> Load(string service)
    {
        using var select = Command($"SELECT {Columns} FROM savedStreams WHERE service = $service ORDER BY place", service);
        using var reader = select.ExecuteReader();
        var tracks = new List<Track>();
        while (reader.Read())
        {
            tracks.Add(new Track(
                reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5),
                reader.GetInt32(6), reader.GetInt32(7), reader.GetString(8), TimeSpan.FromTicks(reader.GetInt64(9)),
                reader.IsDBNull(10) ? null : reader.GetString(10), reader.GetInt32(11),
                Enum.TryParse<TrackAvailability>(reader.GetString(12), out var availability) ? availability : TrackAvailability.Streaming));
        }

        return tracks;
    }

    public bool Contains(string service, string id)
    {
        using var select = Command("SELECT 1 FROM savedStreams WHERE service = $service AND id = $id", service);
        select.Parameters.AddWithValue("$id", id);
        return select.ExecuteScalar() is not null;
    }

    /// <summary>Saves the ones not saved already, and returns their ids, which is what an undo takes back.</summary>
    public IReadOnlyList<string> AddAll(string service, IEnumerable<Track> tracks)
    {
        using var transaction = connection.BeginTransaction();
        var added = Insert(service, tracks, transaction);
        transaction.Commit();
        return added;
    }

    public void Remove(string service, IEnumerable<string> ids)
    {
        using var transaction = connection.BeginTransaction();
        using var delete = Command("DELETE FROM savedStreams WHERE service = $service AND id = $id", service);
        delete.Transaction = transaction;
        var id = delete.Parameters.Add("$id", SqliteType.Text);
        foreach (var gone in ids)
        {
            id.Value = gone;
            delete.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    /// <summary>The cover of a song, or of an album's songs, once there is one. Nothing else of a row moves, so what changed
    /// meanwhile stands.</summary>
    public void SetArt(string service, IEnumerable<string> ids, string artRef) => Set(service, ids.Select(id => (id, artRef)), "artRef");

    public void SetAvailability(string service, IEnumerable<(string Id, TrackAvailability Availability)> changes) =>
        Set(service, changes.Select(change => (change.Id, change.Availability.ToString())), "availability");

    private void Set(string service, IEnumerable<(string Id, string Value)> changes, string column)
    {
        using var transaction = connection.BeginTransaction();
        using var update = Command($"UPDATE savedStreams SET {column} = $value WHERE service = $service AND id = $id", service);
        update.Transaction = transaction;
        var id = update.Parameters.Add("$id", SqliteType.Text);
        var value = update.Parameters.Add("$value", SqliteType.Text);
        foreach (var change in changes)
        {
            (id.Value, value.Value) = (change.Id, change.Value);
            update.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private List<string> Insert(string service, IEnumerable<Track> tracks, SqliteTransaction transaction)
    {
        using var insert = Command($"""
            INSERT OR IGNORE INTO savedStreams ({Columns})
            VALUES ($service, $id, $title, $artist, $album, $albumArtist, $track, $disc, $genre, $length, $art, $bpm, $availability)
            """, service);
        insert.Transaction = transaction;
        string[] names = ["$id", "$title", "$artist", "$album", "$albumArtist", "$track", "$disc", "$genre", "$length", "$art", "$bpm", "$availability"];
        var cells = names.Select(name =>
        {
            var cell = insert.CreateParameter();
            cell.ParameterName = name;
            insert.Parameters.Add(cell);
            return cell;
        }).ToList();

        var added = new List<string>();
        foreach (var track in tracks)
        {
            object[] values =
            [
                track.Id, track.Title ?? "", track.ArtistName ?? "", track.AlbumName ?? "", track.AlbumArtist ?? "",
                track.TrackNumber, track.DiscNumber, track.Genre ?? "", track.Duration.Ticks,
                (object?)track.ArtRef ?? DBNull.Value, track.Bpm, track.Availability.ToString(),
            ];
            for (var i = 0; i < values.Length; i++)
            {
                cells[i].Value = values[i];
            }

            if (insert.ExecuteNonQuery() > 0)
            {
                added.Add(track.Id);
            }
        }

        return added;
    }

    private SqliteCommand Command(string sql, string service)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$service", service);
        return command;
    }
}
