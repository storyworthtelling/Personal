using System.Text.Json;

namespace Codex.Domain.Post;

/// <summary>
/// What a model read off a photographed flyer: the occasions it could date, and a few words about one it could not (a smudged or missing
/// date), which becomes a question for the owner. Like the mail reading, nothing here throws, and a doubtful occasion is left out
/// (<see cref="EventExtraction"/>) rather than written.
/// </summary>
public sealed record FlyerReading(IReadOnlyList<ExtractedEvent> Events, string? Unclear, bool CallFailed)
{
    public const int MaxUnclear = 120;

    public static FlyerReading Failed => new([], null, true);

    public static FlyerReading Parse(string? reply, DateOnly sent)
    {
        var start = reply?.IndexOf('{') ?? -1;
        var end = reply?.LastIndexOf('}') ?? -1;
        if (reply is null || start < 0 || end <= start)
        {
            return Failed;
        }

        try
        {
            using var document = JsonDocument.Parse(reply[start..(end + 1)]);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Failed;
            }

            var events = EventExtraction.ReadAll(root, sent);
            string? unclear = null;
            if (root.TryGetProperty("unclear", out var note) && note.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(note.GetString()))
            {
                var text = note.GetString()!.Trim();
                unclear = text.Length <= MaxUnclear ? text : text[..MaxUnclear];
            }

            return new FlyerReading(events, unclear, false);
        }
        catch (JsonException)
        {
            return Failed;
        }
    }

    /// <summary>The words sent to the mail reader when the owner types what a flyer's note could not say.</summary>
    public static string AnswerText(string note, string typed) => $"Flyer: {note}\n{typed.Trim()}";
}

/// <summary>One shared flyer photo on the phone: waiting to be read, or waiting for the owner to say what it could not.</summary>
public sealed record QueuedFlyer(string Id, DateTimeOffset Received, int Attempts = 0, string? Note = null);

/// <summary>
/// The flyers Post has been handed and not finished with. A photo is read at the next sync, so a share that finds no network costs
/// nothing; one that cannot be read three times, or whose date the model could not make out, becomes an ask the owner answers by typing.
/// A flyer is let go after thirty days.
/// </summary>
public sealed record FlyerQueue(IReadOnlyList<QueuedFlyer> Flyers)
{
    public const int MaxAttempts = 3;
    public static readonly TimeSpan Keep = TimeSpan.FromDays(30);

    public static FlyerQueue Empty { get; } = new([]);

    public IEnumerable<QueuedFlyer> Unread => Flyers.Where(flyer => flyer.Note is null && flyer.Attempts < MaxAttempts);

    public IEnumerable<QueuedFlyer> Asks => Flyers.Where(flyer => flyer.Note is not null || flyer.Attempts >= MaxAttempts);

    public FlyerQueue Add(string id, DateTimeOffset now) =>
        Flyers.Any(flyer => flyer.Id == id) ? this : new([.. Flyers, new QueuedFlyer(id, now)]);

    public FlyerQueue Failed(string id) => Change(id, flyer => flyer with { Attempts = flyer.Attempts + 1 });

    public FlyerQueue Unclear(string id, string note) => Change(id, flyer => flyer with { Note = note });

    public FlyerQueue Done(string id) => new(Flyers.Where(flyer => flyer.Id != id).ToList());

    public FlyerQueue Prune(DateTimeOffset now, out IReadOnlyList<string> gone)
    {
        gone = Flyers.Where(flyer => now - flyer.Received > Keep).Select(flyer => flyer.Id).ToList();
        return gone.Count == 0 ? this : new(Flyers.Where(flyer => now - flyer.Received <= Keep).ToList());
    }

    private FlyerQueue Change(string id, Func<QueuedFlyer, QueuedFlyer> change) =>
        new(Flyers.Select(flyer => flyer.Id == id ? change(flyer) : flyer).ToList());

    public bool Equals(FlyerQueue? other) => other is not null && Flyers.SequenceEqual(other.Flyers);

    public override int GetHashCode() => Flyers.Count;
}

public static class FlyerQueueCodec
{
    public static string Encode(FlyerQueue queue) => JsonSerializer.Serialize(queue.Flyers);

    /// <returns>The queue, an empty one for no text, or null when the text will not read (so it is never written over).</returns>
    public static FlyerQueue? Decode(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return FlyerQueue.Empty;
        }

        try
        {
            return new FlyerQueue(JsonSerializer.Deserialize<List<QueuedFlyer>>(text) ?? []);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
