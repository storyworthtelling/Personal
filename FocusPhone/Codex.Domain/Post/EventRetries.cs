namespace Codex.Domain.Post;

/// <summary>
/// Messages whose events the calendar didn't take, and how many syncs have tried. Each is left unjudged so the next sync
/// reads it again, but only <see cref="Most"/> times, since each reading asks Claude; after that its date is offered on the
/// correspondence as an unplaced one always was.
/// </summary>
public sealed class EventRetries
{
    public const int Most = 3;

    public static EventRetries Empty { get; } = new(new Dictionary<string, int>());

    private readonly IReadOnlyDictionary<string, int> tries;

    private EventRetries(IReadOnlyDictionary<string, int> tries) => this.tries = tries;

    /// <summary>The events of <paramref name="sourceId"/> failed again. Whether to leave it for the next sync; when not, it is forgotten.</summary>
    public (EventRetries Next, bool Again) Failed(string sourceId)
    {
        var count = tries.GetValueOrDefault(sourceId) + 1;
        return count > Most ? (Landed(sourceId), false) : (With(sourceId, count), true);
    }

    public EventRetries Landed(string sourceId) => new(tries.Where(pair => pair.Key != sourceId).ToDictionary(pair => pair.Key, pair => pair.Value));

    /// <summary>One <c>id=count</c> a line. An id may hold an equals sign, so the last one is the divider.</summary>
    public string Stored => string.Join('\n', tries.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}={pair.Value}"));

    public static EventRetries Parse(string? stored)
    {
        var tries = new Dictionary<string, int>();
        foreach (var line in (stored ?? string.Empty).Split('\n'))
        {
            var divider = line.LastIndexOf('=');
            if (divider > 0 && int.TryParse(line[(divider + 1)..], out var count) && count > 0)
            {
                tries[line[..divider]] = count;
            }
        }
        return new EventRetries(tries);
    }

    private EventRetries With(string sourceId, int count) => new(new Dictionary<string, int>(tries) { [sourceId] = count });
}
