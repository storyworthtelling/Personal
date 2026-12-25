using Codex.Domain.Plate;

namespace Codex.Domain.Post;

/// <summary>
/// The groups Post lists for Plate (the Plate card's board 10, <see cref="PostSend.GroupsUri"/>): every group Google
/// Messages has, named as the Mailbox and the Rolodex name it, with its members' names from the address book, their
/// numbers for faces, and when it last moved.
/// </summary>
public static class PlateGroups
{
    public static IReadOnlyList<PostGroup> From(
        KnownConversations known, GroupNames groupNames, Func<string, string> nameOf, TimeZoneInfo zone) =>
        known.Groups
            .Select(group =>
            {
                var thread = KnownConversations.ThreadFor(group);
                // Messages' own name stands in until the group's is learned; the owner's name still wins.
                var names = groupNames.Learn(thread.ContactKey, KnownConversations.NameOf(group));
                return new PostGroup(
                    group.ConversationId,
                    ThreadTitles.ForRow(thread, names, nameOf),
                    thread.Participants.Select(nameOf).ToList(),
                    thread.ParticipantAddresses.ToList(),
                    group.LastTimestamp <= 0 ? null : TimeZoneInfo.ConvertTime(BridgeTimestamp.ToInstant(group.LastTimestamp), zone).DateTime);
            })
            .ToList();

    /// <summary>When it last moved, as the provider carries it: milliseconds since 1970, or 0 for never said.</summary>
    public static long Stamp(DateTime? lastActiveLocal, TimeZoneInfo zone) =>
        lastActiveLocal is { } last
            ? new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(last, DateTimeKind.Unspecified), zone)).ToUnixTimeMilliseconds()
            : 0;

    /// <summary>A row read back from the provider, its time in <paramref name="zone"/>.</summary>
    public static PostGroup Read(string conversationId, string title, string? members, string? numbers, long stamp, TimeZoneInfo zone) =>
        new(conversationId, title, PostSend.Split(members), PostSend.Split(numbers),
            stamp <= 0 ? null : TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(stamp), zone).DateTime);
}
