using Codex.Domain.Calls;
using Codex.Domain.Policy;
using Codex.Domain.Post;
using Storyworthtelling.Time;

namespace Codex.Domain.Plate;

/// <summary>Where the Darkroom's Send puts what was chosen (board 9).</summary>
public enum SendPlace
{
    /// <summary>The camera roll, as Send always has.</summary>
    CameraRoll,

    /// <summary>One of the groups Post knows, into its conversation in Messages.</summary>
    Group,

    /// <summary>Someone in the Rolodex, by their number.</summary>
    Person,
}

/// <summary>A group as Post lists it for Plate: its Messages conversation, its name, its members and when it was last written in.</summary>
public sealed record PostGroup(
    string ConversationId, string Title, IReadOnlyList<string> Members, IReadOnlyList<string> Numbers, DateTime? LastActive);

/// <summary>
/// Plate sends straight to Post (the Plate card's approved boards 9 to 11). Two doors, both behind one signature
/// permission that only the suite's keystore can hold: Post lists its groups for Plate at <see cref="GroupsUri"/>, one row
/// of <see cref="Columns"/> each; and Plate starts <see cref="Activity"/> with the pictures (a <c>SEND_MULTIPLE</c> whose
/// streams Plate grants Post to read), the group's conversation in <see cref="ConversationExtra"/> or a person's number in
/// <see cref="ToExtra"/>, and <see cref="VersionExtra"/>. Post sends them by the road a reply with a photo takes and answers
/// OK with <see cref="SentExtra"/>, or cancelled with <see cref="ProblemExtra"/>, a plain sentence.
/// </summary>
public static class PostSend
{
    public const string Permission = PolicyContext.CommunicationPackage + ".SEND_FROM_PLATE";

    public const string Activity = PolicyContext.CommunicationPackage + ".PlateSendActivity";

    public const string GroupsAuthority = PolicyContext.CommunicationPackage + ".plategroups";

    public const string GroupsUri = "content://" + GroupsAuthority + "/groups";

    public const string VersionExtra = "v";

    /// <summary>The group's Messages conversation id.</summary>
    public const string ConversationExtra = "conversation";

    /// <summary>A person's number, for a send to one person.</summary>
    public const string ToExtra = "to";

    /// <summary>On OK, how many went.</summary>
    public const string SentExtra = "sent";

    /// <summary>On cancelled, why, in a sentence.</summary>
    public const string ProblemExtra = "problem";

    public const int Version = 1;

    public const string ConversationColumn = "conversation_id";
    public const string TitleColumn = "title";
    public const string MembersColumn = "members";
    public const string NumbersColumn = "numbers";
    public const string LastActiveColumn = "last_active";

    public static readonly IReadOnlyList<string> Columns =
        [ConversationColumn, TitleColumn, MembersColumn, NumbersColumn, LastActiveColumn];

    private const char Separator = '\n';

    public static bool Reads(int version) => version is > 0 and <= Version;

    /// <summary>A list in one column: one entry a line, blanks dropped.</summary>
    public static string Join(IEnumerable<string> entries) =>
        string.Join(Separator, entries.Select(entry => entry.Trim()).Where(entry => entry.Length > 0));

    public static IReadOnlyList<string> Split(string? column) =>
        (column ?? string.Empty).Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

/// <summary>The group card (board 10): newest first, found by name or member, three faces and a quiet line each.</summary>
public static class PostGroups
{
    public const int FacesShown = 3;

    public static IReadOnlyList<PostGroup> Newest(IEnumerable<PostGroup> groups) =>
        groups.OrderByDescending(group => group.LastActive ?? DateTime.MinValue).ToList();

    public static IReadOnlyList<PostGroup> Matching(IReadOnlyList<PostGroup> groups, string query)
    {
        var words = query.Trim();
        return words.Length == 0
            ? groups
            : groups.Where(group => group.Title.Contains(words, StringComparison.OrdinalIgnoreCase)
                || group.Members.Any(member => member.Contains(words, StringComparison.OrdinalIgnoreCase))).ToList();
    }

    /// <summary>The first three members' initials, for a group whose faces aren't in the address book.</summary>
    public static IReadOnlyList<string> Faces(PostGroup group) =>
        group.Members.Take(FacesShown).Select(CallerBrief.Initials).ToList();

    /// <summary>"4 people · last wrote today".</summary>
    public static string Line(PostGroup group, DateTime nowLocal)
    {
        var people = Quantities.Count(group.Members.Count, "person", "people");
        return group.LastActive is { } last
            ? $"{people} · last wrote {Day(CorrespondenceLayout.DayLabel(last, nowLocal))}"
            : people;
    }

    // Today and Yesterday are words in the line; a weekday or a date keeps its capital.
    private static string Day(string label) => label is "Today" or "Yesterday" ? label.ToLowerInvariant() : label;
}

/// <summary>What the send says: the where card's heading, the status line while and after, and a failure's dog-ear.</summary>
public static class SendWords
{
    public const string CameraRoll = "To the camera roll";
    public const string CameraRollDetail = "As now: kept on the phone, backed up by Photos";
    public const string Group = "To a group in Post";
    public const string GroupDetail = "Into its conversation in Messages";
    public const string Person = "To someone in Post";
    public const string PersonDetail = "Find them in the Rolodex";
    public const string GroupHeading = "Send to a group";
    public const string PersonHeading = "Send to someone";
    public const string FindHint = "Find a group or a member";
    public const string KeepCopy = "Keep a copy in the camera roll";
    public const string KeepCopyDetail = "On until you untick it";
    public const string NoGroups = "Post hasn’t heard of a group yet. Once Google Messages is connected in Post, its groups are here.";
    public const string NoPost = "Post isn’t installed, so they’re still here.";
    public const string NoNumber = "has no number to send them to.";

    /// <summary>Only what Post can carry asks where: a scan goes on to where it was meant for.</summary>
    public static bool AsksWhere(IReadOnlyList<DarkroomItem> items) => items.Any(item => item.Kind != DarkroomKind.Scan);

    /// <summary>"Send 2 pictures", a burst counting its frames.</summary>
    public static string Heading(IReadOnlyList<DarkroomItem> items)
    {
        var sent = Sendable(items);
        var videos = sent.Count(item => item.Kind == DarkroomKind.Video);
        var noun = videos == 0 ? Quantities.Count(sent.Count, "picture")
            : videos == sent.Count ? Quantities.Count(sent.Count, "video")
            : $"{Quantities.Number(sent.Count)} pictures and videos";
        return $"Send {noun}";
    }

    /// <summary>What goes: every picture and video, a burst as its frames, never a scan.</summary>
    public static IReadOnlyList<DarkroomItem> Sendable(IReadOnlyList<DarkroomItem> items) =>
        items.Where(item => item.Kind != DarkroomKind.Scan)
            .SelectMany(item => item.Kind == DarkroomKind.Burst ? item.FramesAsPhotos() : [item])
            .ToList();

    public static string Sending(int count, string to) => $"sending {Quantities.Number(count)} to {to}…";

    public static string Sent(int count, string to) => $"sent {Quantities.Number(count)} to {to}";

    public static string NotSent(int count, string to) => $"Post couldn’t send {Quantities.Count(count, "picture")} to {to}.";

    /// <summary>Post's own sentence, or that it gave none.</summary>
    public static string Why(string? problem) =>
        string.IsNullOrWhiteSpace(problem) ? "Post didn’t say why. They’re still here." : problem.Trim();
}
