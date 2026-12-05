namespace Watch.Domain.Wave.Sources;

/// <summary>
/// A message on the sources contract (P14 C2, W-6.1.2): Wave asks where one owned track or one episode is to be fetched
/// from, and Score answers on the same path (<see cref="WatchIdentity.WaveSourcePath"/>). This is the merged-library rule's
/// one named exception (A73): the screens' model, <c>Watch.Domain.Wave</c>, says nothing of where a track lives, and this
/// says exactly that, for one item at a time, so the watch can stream it with the phone off (A83). A streamed track's
/// whereabouts never cross (A62): it plays through the phone, and Score answers <see cref="SourceRefusal.Phone"/>. A source
/// is never on a library page, never in a log line (<see cref="WaveLogLines"/> takes no message), and every answer's
/// <see cref="object.ToString"/> is a redaction, so interpolating one writes nothing of it.
/// </summary>
public abstract record SourceMessage
{
    /// <summary>The one path the sources contract travels on.</summary>
    public string Path => WatchIdentity.WaveSourcePath;
}

/// <summary>Wave asking where one track (<c>t…</c>) or one episode (<c>p…</c>) is fetched from, by its digest id.</summary>
public sealed record SourceAsk(string Id) : SourceMessage;

/// <summary>
/// An owned track's whereabouts: the Drive file Score reads it from (<paramref name="File"/>) and, for a track that is one
/// part of a longer file (a hidden track split from the one before it), where in the file it starts and how long it runs.
/// A track that is its whole file has a zero <paramref name="Start"/> and a zero <paramref name="Length"/>.
/// </summary>
public sealed record TrackSource(string Id, string File, TimeSpan Start, TimeSpan Length) : SourceMessage
{
    public override string ToString() => "TrackSource { [where it lives] }";
}

/// <summary>An episode's whereabouts: the address its feed gives for the audio.</summary>
public sealed record EpisodeSource(string Id, string Address) : SourceMessage
{
    public override string ToString() => "EpisodeSource { [where it lives] }";
}

/// <summary>Why Score names no whereabouts for an item.</summary>
public enum SourceRefusal
{
    /// <summary>It plays only through the phone (A62): the wrist asks the phone to play it instead.</summary>
    Phone,

    /// <summary>The phone has no such track or episode, or none it can say where to fetch from.</summary>
    Unknown,
}

/// <summary>Score's answer when it names no whereabouts: the item by its id, and why.</summary>
public sealed record NoSource(string Id, SourceRefusal Why) : SourceMessage;
