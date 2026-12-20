using Codex.Domain.Timeline;

namespace Codex.Domain.Post;

/// <summary>A text group a letter may belong to: its group id, and everyone in it but the owner (keys and their own spellings).</summary>
public sealed record LetterGroup(string GroupId, IReadOnlyList<string> Members, IReadOnlyList<string> MemberAddresses);

/// <summary>Answering a group's letters: everyone else on the newest one, its subject as a reply, and what it answers.</summary>
public sealed record GroupReply(IReadOnlyList<string> To, string Subject, string? InReplyTo);

/// <summary>
/// A letter from one member of a text group to all the others lies in that group's correspondence, beside its texts
/// (Release 2, the owner's approved board 12 and ruling): the people on it (sender, To and Cc, the owner set aside) are
/// matched to the group's members through the same identity links that put a person's texts and mail together, and it
/// is threaded only when they are exactly the group, the owner is on it, and one group alone fits. Anything less stays
/// with the person, as it always did.
/// </summary>
public static class GroupLetters
{
    /// <summary>The groups the bridge knows, as letters see them.</summary>
    public static IReadOnlyList<LetterGroup> From(KnownConversations known)
    {
        ArgumentNullException.ThrowIfNull(known);
        return known.Groups.Select(group =>
        {
            var (keys, addresses) = BridgeMessageMapper.Members(group);
            return new LetterGroup(BridgeMessageMapper.GroupPrefix + group.ConversationId, keys, addresses);
        }).ToList();
    }

    /// <summary>The items, each letter to a whole group carrying that group's id and members; everything else as it was.</summary>
    public static IReadOnlyList<TimelineItem> Thread(
        IEnumerable<TimelineItem> items, IReadOnlyList<LetterGroup> groups, IIdentityResolver resolver, string? ownAddress)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(resolver);
        if (groups.Count == 0 || string.IsNullOrWhiteSpace(ownAddress))
        {
            return items.ToList();
        }
        var own = ContactKeyNormalizer.NormalizeEmail(ownAddress);
        var people = groups
            .Where(group => group.Members.Count > 1)
            .Select(group => (Group: group, Keys: group.Members.Select(resolver.ResolveThreadKey).ToHashSet(StringComparer.Ordinal)))
            .ToList();
        return items.Select(item => GroupOf(item, people, resolver, own) is { } group
            ? item with { GroupId = group.GroupId, Participants = group.Members, ParticipantAddresses = group.MemberAddresses }
            : item).ToList();
    }

    /// <summary>Whether a piece is a letter to a whole group, signed "to everyone".</summary>
    public static bool IsToEveryone(TimelineItem item) => item.Kind == TimelineItemKind.Email && item.IsGroup;

    /// <summary>Everyone on a letter but the owner, sender first, then To and Cc, each once in the spelling first seen.</summary>
    public static IReadOnlyList<string> Others(TimelineItem letter, string? ownAddress)
    {
        var own = ownAddress is null ? null : ContactKeyNormalizer.NormalizeEmail(ownAddress);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var others = new List<string>();
        foreach (var address in Everyone(letter))
        {
            var key = ContactKeyNormalizer.NormalizeEmail(address);
            if (key.Length > 0 && key != own && seen.Add(key))
            {
                others.Add(address.Trim());
            }
        }
        return others;
    }

    /// <summary>Email all: everyone else on the group's newest letter, in reply to it. Null with no letter.</summary>
    public static GroupReply? ReplyAll(IEnumerable<TimelineItem> threadItems, string? ownAddress)
    {
        var newest = threadItems.Where(IsToEveryone).OrderBy(item => item.TimestampUtc).LastOrDefault();
        if (newest is null)
        {
            return null;
        }
        var to = Others(newest, ownAddress);
        return to.Count == 0 ? null : new GroupReply(to, ReplySubject(newest.Subject), newest.MessageId);
    }

    /// <summary>"Re: …" once, however many times it was answered.</summary>
    public static string ReplySubject(string? subject)
    {
        var trimmed = (subject ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return "Re:"; // not copy: the mail convention, a header
        }
        return trimmed.StartsWith("Re:", StringComparison.OrdinalIgnoreCase) ? trimmed : $"Re: {trimmed}"; // not copy: the mail convention, a header
    }

    private static LetterGroup? GroupOf(
        TimelineItem item, IReadOnlyList<(LetterGroup Group, HashSet<string> Keys)> people, IIdentityResolver resolver, string own)
    {
        if (item.Kind != TimelineItemKind.Email || item.GroupId is not null)
        {
            return null;
        }
        var everyone = Everyone(item).Select(ContactKeyNormalizer.NormalizeEmail).Where(key => key.Length > 0).ToList();
        if (!everyone.Contains(own))
        {
            return null;
        }
        var others = everyone.Where(key => key != own).Select(resolver.ResolveThreadKey).ToHashSet(StringComparer.Ordinal);
        var fits = people.Where(candidate => candidate.Keys.SetEquals(others)).Take(2).ToList();
        return fits.Count == 1 ? fits[0].Group : null;
    }

    private static IEnumerable<string> Everyone(TimelineItem letter) =>
        new[] { letter.FromAddress ?? string.Empty }.Concat(letter.Recipients).Concat(letter.CarbonCopy);
}
