using Codex.Domain.Timeline;

namespace Codex.Domain.Post;

/// <summary>One group as the Rolodex lists it: the correspondence it opens, its name, and who is in it.</summary>
/// <summary>A group in the Rolodex: its thread, its name, its members' names for a find, and their addresses (normalized) for a person's card.</summary>
public sealed record RolodexGroup(string ThreadKey, string Title, string Members, IReadOnlyList<string>? MemberKeys = null);

/// <summary>
/// The groups in the Rolodex (Phase 2, release 1): every group Google Messages has, the most recently active first,
/// under the same name the Mailbox gives it (<see cref="ThreadTitles"/>), so a group can be texted from the address book
/// like a person. The names come from the address book, which only the head can read, so it hands in the lookup.
/// </summary>
public static class RolodexGroups
{
    public static IReadOnlyList<RolodexGroup> Rows(KnownConversations known, GroupNames groupNames, Func<string, string> nameOf) =>
        known.Groups
            .Select(KnownConversations.ThreadFor)
            .Select(thread => new RolodexGroup(
                thread.ContactKey,
                ThreadTitles.ForRow(thread, groupNames, nameOf),
                string.Join(", ", thread.Participants.Select(nameOf)),
                thread.Participants))
            .ToList();

    /// <summary>The groups a find in the Rolodex matches: by the group's name or any member's.</summary>
    public static IReadOnlyList<RolodexGroup> Matching(IReadOnlyList<RolodexGroup> rows, string query)
    {
        var words = query.Trim();
        return words.Length == 0
            ? rows
            : rows.Where(row => row.Title.Contains(words, StringComparison.OrdinalIgnoreCase)
                || row.Members.Contains(words, StringComparison.OrdinalIgnoreCase)).ToList();
    }
}
