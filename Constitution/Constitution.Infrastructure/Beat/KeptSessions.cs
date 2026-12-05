using System.Globalization;
using System.Text;
using System.Text.Json;
using Constitution.Infrastructure.Body;
using Constitution.Infrastructure.Workouts;
using Watch.Domain;
using Watch.Domain.Beat;

namespace Constitution.Infrastructure.Beat;

/// <summary>
/// A session from the wrist, kept on this phone (P14 D2, A29): the day it is filed under on the owner's clock, when it was kept,
/// whether Health Connect has it yet (A66), and the session as the watch sent it. It holds Body values by design and stays in the
/// app's no-backup folder; it leaves the phone only as Health Connect records on this same phone.
/// </summary>
public sealed record KeptSession(DateOnly Day, DateTimeOffset KeptAt, bool InHealthConnect, BeatSession Session);

/// <summary>What reading the kept sessions gave: none yet, the sessions, or a file that is there and cannot be read (never an empty list).</summary>
public abstract record KeptSessionsRead
{
    private KeptSessionsRead()
    {
    }

    public sealed record NothingYet : KeptSessionsRead;

    public sealed record Held(IReadOnlyList<KeptSession> Sessions) : KeptSessionsRead;

    public sealed record Unreadable(string Reason) : KeptSessionsRead;
}

/// <summary>Where the kept sessions live.</summary>
public interface IBeatSessionStore
{
    KeptSessionsRead Load();

    /// <summary>Keeps the sessions, replacing the file whole. A file there that cannot be read is set aside first, never written over.</summary>
    void Save(IReadOnlyList<KeptSession> sessions);
}

/// <summary>
/// The kept sessions as JSON with a version: each session is the watch's own message (<see cref="BeatCodec"/>), so it is read back by
/// the same strict rules it arrived under. Pure. Anything that is not this record is <see cref="KeptSessionsRead.Unreadable"/> with a
/// fixed sentence; nothing of the text is quoted.
/// </summary>
public static class KeptSessionsCodec
{
    public const int Version = 1;

    private const string UnreadableReason = "The kept sessions couldn’t be read.";

    public static string Encode(IReadOnlyList<KeptSession> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", Version);
            writer.WriteStartArray("sessions");
            foreach (var kept in sessions)
            {
                writer.WriteStartObject();
                writer.WriteString("day", kept.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                writer.WriteString("keptAt", kept.KeptAt.ToString("O", CultureInfo.InvariantCulture));
                writer.WriteBoolean("healthConnect", kept.InHealthConnect);
                writer.WriteString("message", Encoding.UTF8.GetString(BeatCodec.Encode(kept.Session)));
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static KeptSessionsRead Decode(string? text)
    {
        if (text is null)
        {
            return new KeptSessionsRead.NothingYet();
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) || number != Version
                || !root.TryGetProperty("sessions", out var items) || items.ValueKind != JsonValueKind.Array)
            {
                return Unreadable();
            }

            var sessions = new List<KeptSession>();
            foreach (var item in items.EnumerateArray())
            {
                if (Read(item) is not { } kept)
                {
                    return Unreadable();
                }

                sessions.Add(kept);
            }

            return new KeptSessionsRead.Held(sessions);
        }
        catch (JsonException)
        {
            // Not JSON: the fixed sentence is the reason, and the file store sets the text aside before it writes.
            return Unreadable();
        }
    }

    private static KeptSession? Read(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object
            || !item.TryGetProperty("day", out var day) || day.ValueKind != JsonValueKind.String
            || !DateOnly.TryParseExact(day.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var filed)
            || !item.TryGetProperty("keptAt", out var keptAt) || keptAt.ValueKind != JsonValueKind.String
            || !DateTimeOffset.TryParseExact(keptAt.GetString(), "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)
            || !item.TryGetProperty("healthConnect", out var written) || written.ValueKind is not (JsonValueKind.True or JsonValueKind.False)
            || !item.TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var read = BeatCodec.Decode(WatchIdentity.BeatSessionPath, Encoding.UTF8.GetBytes(message.GetString()!));
        return read.Message is BeatSession session ? new KeptSession(filed, at, written.GetBoolean(), session) : null;
    }

    private static KeptSessionsRead Unreadable() => new KeptSessionsRead.Unreadable(UnreadableReason);
}

/// <summary>The kept sessions in one small file in the app's no-backup folder, read and replaced whole (atomically).</summary>
public sealed class FileBeatSessions : IBeatSessionStore
{
    public const string UnopenableReason = "The kept sessions couldn’t be opened.";

    private static readonly object FileLock = new();

    private readonly string path;

    public FileBeatSessions(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        this.path = path;
    }

    public KeptSessionsRead Load()
    {
        lock (FileLock)
        {
            return Read();
        }
    }

    public void Save(IReadOnlyList<KeptSession> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        lock (FileLock)
        {
            if (Read() is KeptSessionsRead.Unreadable)
            {
                UnreadableCopies.SetAside(path);
            }

            AtomicFile.WriteAllText(path, KeptSessionsCodec.Encode(sessions));
        }
    }

    private KeptSessionsRead Read()
    {
        if (!File.Exists(path))
        {
            return new KeptSessionsRead.NothingYet();
        }

        try
        {
            return KeptSessionsCodec.Decode(File.ReadAllText(path));
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            // The sentence is the reason; the exception can quote a path.
            return new KeptSessionsRead.Unreadable(UnopenableReason);
        }
    }
}

/// <summary>What keeping a session did: the sessions to save, and whether it was there already.</summary>
public sealed record KeepResult(IReadOnlyList<KeptSession> Held, bool AlreadyKept);

/// <summary>
/// The rules over the kept sessions. Pure. A session is kept once, by the wrist's own id; sessions older than <see cref="RetainDays"/>
/// go when a new one is kept; Health Connect is written newest first, at most <see cref="HealthBatch"/> at a time.
/// </summary>
public static class BeatSessionBook
{
    /// <summary>How long a kept session stays: long enough for the zones' history and the digest. Chosen, not measured.</summary>
    public const int RetainDays = 120;

    /// <summary>Sessions written to Health Connect in one turn, the new one and those still waiting.</summary>
    public const int HealthBatch = 5;

    public static KeepResult Keep(IReadOnlyList<KeptSession> held, BeatSession session, DateOnly day, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(held);
        ArgumentNullException.ThrowIfNull(session);
        if (held.Any(kept => string.Equals(kept.Session.Id, session.Id, StringComparison.Ordinal)))
        {
            return new KeepResult(held, true);
        }

        var oldest = day.AddDays(-RetainDays);
        List<KeptSession> kept = [.. held.Where(item => item.Day >= oldest), new KeptSession(day, now, false, session)];
        return new KeepResult(kept, false);
    }

    /// <summary>The sessions Health Connect does not have yet, newest first, at most <see cref="HealthBatch"/>.</summary>
    public static IReadOnlyList<KeptSession> Waiting(IReadOnlyList<KeptSession> held)
    {
        ArgumentNullException.ThrowIfNull(held);
        return [.. held
            .Select((kept, index) => (Kept: kept, Index: index))
            .Where(item => !item.Kept.InHealthConnect)
            .OrderByDescending(item => item.Kept.Day)
            .ThenByDescending(item => item.Kept.KeptAt)
            .ThenByDescending(item => item.Index)
            .Take(HealthBatch)
            .Select(item => item.Kept)];
    }

    /// <summary>The sessions with those named marked as in Health Connect.</summary>
    public static IReadOnlyList<KeptSession> Written(IReadOnlyList<KeptSession> held, IReadOnlyCollection<string> ids)
    {
        ArgumentNullException.ThrowIfNull(held);
        ArgumentNullException.ThrowIfNull(ids);
        return [.. held.Select(kept => ids.Contains(kept.Session.Id) ? kept with { InHealthConnect = true } : kept)];
    }
}
