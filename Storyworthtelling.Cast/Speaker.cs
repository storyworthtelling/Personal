namespace Storyworthtelling.Cast;

public enum SpeakerKind
{
    Group,
    Speaker,
    Display,
    Television,
}

/// <summary>Something in the house that plays sound, as it announces itself on the network.</summary>
/// <param name="Id">Its own id, which outlives a new name or address.</param>
public sealed record Speaker(string Id, string Name, SpeakerKind Kind, string Host, int Port)
{
    /// <summary>The kind of thing a speaker announces itself as on the network.</summary>
    public const string Announced = "_googlecast._tcp";

    /// <summary>Where every speaker, screen and TV listens. A group has a port of its own.</summary>
    public const int SinglePort = 8009;

    private const int ShowsVideo = 1;
    private const int IsGroup = 32;

    /// <summary>
    /// Reads an announcement (<c>_googlecast._tcp</c>): "id", "fn" its name, "md" its model and "ca" what it can do, as bits.
    /// A group is announced by the speaker that leads it, on a port of its own. Null when it doesn't say who it is.
    /// </summary>
    public static Speaker? Read(IReadOnlyDictionary<string, string> said, string host, int port)
    {
        if (!said.TryGetValue("id", out var id) || SameId(id) is not { Length: > 0 } known
            || !said.TryGetValue("fn", out var name) || string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var model = said.GetValueOrDefault("md") ?? string.Empty;
        var can = int.TryParse(said.GetValueOrDefault("ca"), out var bits) ? bits : 0;
        var kind = port != SinglePort || (can & IsGroup) != 0 && (can & ShowsVideo) == 0 ? SpeakerKind.Group
            : model.Contains("Hub", StringComparison.OrdinalIgnoreCase) ? SpeakerKind.Display
            : (can & ShowsVideo) != 0 ? SpeakerKind.Television
            : SpeakerKind.Speaker;
        return new(known, name.Trim(), kind, host, port);
    }

    /// <summary>An id as it is compared: a speaker writes its own with dashes in one place and without in another.</summary>
    public static string SameId(string id) => id.Replace("-", string.Empty, StringComparison.Ordinal).Trim().ToLowerInvariant();
}

/// <summary>A speaker in a group, with how loud it is from 0 to 1.</summary>
public sealed record GroupMember(string Id, string Name, double Volume);
