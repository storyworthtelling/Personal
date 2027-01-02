using Codex.Domain.Music;
using Storyworthtelling.Cast;
using Storyworthtelling.Time;

namespace Codex.Infrastructure.Casting;

/// <summary>Why the sound isn't on the speaker asked for.</summary>
public enum SpeakerTrouble
{
    /// <summary>It never answered, and the sound stayed where it was.</summary>
    NoAnswer,

    /// <summary>It was playing, and went quiet.</summary>
    Lost,

    /// <summary>Somebody put something else on it, or stopped it there.</summary>
    Taken,
}

/// <summary>What Score says about the speakers in the house (the owner's approved mock-ups, Jan 2027).</summary>
public static class SpeakerWords
{
    public const string ThisPhone = "This phone";

    /// <summary>Groups first, then the rest, each by name.</summary>
    public static IReadOnlyList<Speaker> InOrder(IEnumerable<Speaker> found) =>
        [.. found.OrderBy(speaker => speaker.Kind != SpeakerKind.Group).ThenBy(speaker => speaker.Name, StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>The quiet line under a name. A group says who is in it once it has answered.</summary>
    public static string Detail(Speaker speaker, IReadOnlyList<GroupMember>? members) => speaker.Kind switch
    {
        SpeakerKind.Group => members is { Count: > 0 } ? Members(members) : "Group",
        SpeakerKind.Display => "Nest Hub",
        SpeakerKind.Television => "Shows the cover while it plays",
        _ => "Speaker",
    };

    public static string Members(IReadOnlyList<GroupMember> members) =>
        members.Count == 2 ? $"{members[0].Name} and {members[1].Name}" : Quantities.Count(members.Count, "speaker");

    /// <param name="song">What was on, or null when nothing was.</param>
    public static (string Headline, string Detail) Trouble(SpeakerTrouble trouble, Speaker speaker, string? song, TimeSpan at) => (
        trouble switch
        {
            SpeakerTrouble.NoAnswer => $"{speaker.Name} didn’t answer.",
            SpeakerTrouble.Lost => $"{speaker.Name} stopped answering.",
            _ => $"Something else is on {speaker.Name} now.",
        },
        trouble == SpeakerTrouble.NoAnswer ? "The sound stayed on this phone."
        : string.IsNullOrWhiteSpace(song) ? "Nothing is playing on this phone."
        : $"“{song}” is paused on this phone at {PlaybackTimeline.Elapsed(at)}.");

    public static string TryAgain(Speaker speaker) => $"Try {speaker.Name} again";

    public static (string Headline, string Detail) PassedOver(int songs, string speaker, string service) => (
        $"{Quantities.Count(songs, "song")} wouldn’t play on {speaker}.",
        songs == 1 ? $"It comes from {service} and was passed over." : $"They come from {service} and were passed over.");

    /// <summary>What kind of thing, never its name: names are the household's.</summary>
    public static string Log(string what, Speaker speaker) => $"SPEAKER {what}: a {speaker.Kind.ToString().ToLowerInvariant()}"; // not copy: a log line
}
