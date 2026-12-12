using System.Text.Json;
using System.Text.RegularExpressions;

namespace Codex.Domain.Post;

/// <summary>How a sender takes an unsubscribe.</summary>
public enum UnsubscribeKind
{
    /// <summary>An https address that takes a POST and asks nothing more (RFC 8058).</summary>
    OneClick,

    /// <summary>A message to a mail address.</summary>
    Mail,
}

/// <summary>
/// The one-tap way out of a sender's list (Phase 2, release 1), read from the mail's own List-Unsubscribe
/// (RFC 2369) and List-Unsubscribe-Post (RFC 8058) headers. Only what needs no page opened is offered: a
/// one-click address, else a mail address. <see cref="Stored"/> is what the cache keeps.
/// </summary>
public sealed partial record UnsubscribeRoute(UnsubscribeKind Kind, string Stored)
{
    private const string DefaultSubject = "Unsubscribe"; // not copy: the subject of a message to a machine

    [GeneratedRegex(@"<([^>]+)>")]
    private static partial Regex Bracketed();

    /// <summary>The mail address a <see cref="UnsubscribeKind.Mail"/> route writes to.</summary>
    public string? Address => Kind == UnsubscribeKind.Mail ? MailPart(Stored).Address : null;

    /// <summary>The subject a <see cref="UnsubscribeKind.Mail"/> route writes, the sender's own when it names one.</summary>
    public string? Subject => Kind == UnsubscribeKind.Mail ? MailPart(Stored).Subject : null;

    /// <summary>The route the headers offer, or null when nothing one tap can do is there.</summary>
    public static UnsubscribeRoute? Read(string? listUnsubscribe, string? listUnsubscribePost)
    {
        if (string.IsNullOrWhiteSpace(listUnsubscribe))
        {
            return null;
        }

        var targets = Bracketed().Matches(listUnsubscribe).Select(match => match.Groups[1].Value.Trim()).ToList();
        var oneClick = listUnsubscribePost?.Replace(" ", "", StringComparison.Ordinal)
            .Equals("List-Unsubscribe=One-Click", StringComparison.OrdinalIgnoreCase) == true;
        if (oneClick && targets.FirstOrDefault(IsHttps) is { } address)
        {
            return new UnsubscribeRoute(UnsubscribeKind.OneClick, address);
        }

        return targets.Select(Parse).FirstOrDefault(route => route?.Kind == UnsubscribeKind.Mail);
    }

    /// <summary>
    /// Who in a correspondence can be unsubscribed from, and by which route: each incoming email sender's newest mail
    /// that offers one, in the order of that mail, newest first.
    /// </summary>
    public static IReadOnlyList<(string Sender, string Route)> For(IEnumerable<Timeline.TimelineItem> items) =>
        items.Where(item => item.Kind == Timeline.TimelineItemKind.Email && item.Incoming && Parse(item.Unsubscribe) is not null)
            .OrderByDescending(item => item.TimestampUtc)
            .GroupBy(item => (item.FromAddress ?? item.ContactKey).Trim().ToLowerInvariant())
            .Select(group => (group.Key, group.First().Unsubscribe!))
            .ToList();

    /// <summary>A stored route read back; null for anything that isn't one.</summary>
    public static UnsubscribeRoute? Parse(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
        {
            return null;
        }
        if (IsHttps(stored))
        {
            return new UnsubscribeRoute(UnsubscribeKind.OneClick, stored);
        }
        if (stored.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) && MailPart(stored).Address is { Length: > 0 } address
            && address.Contains('@', StringComparison.Ordinal))
        {
            return new UnsubscribeRoute(UnsubscribeKind.Mail, stored);
        }
        return null;
    }

    private static bool IsHttps(string target) =>
        Uri.TryCreate(target, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

    private static (string Address, string Subject) MailPart(string stored)
    {
        var rest = stored["mailto:".Length..];
        var question = rest.IndexOf('?', StringComparison.Ordinal);
        var address = Uri.UnescapeDataString(question < 0 ? rest : rest[..question]).Trim();
        var subject = DefaultSubject;
        if (question >= 0)
        {
            foreach (var pair in rest[(question + 1)..].Split('&'))
            {
                var equals = pair.IndexOf('=', StringComparison.Ordinal);
                if (equals > 0 && pair[..equals].Equals("subject", StringComparison.OrdinalIgnoreCase))
                {
                    var value = Uri.UnescapeDataString(pair[(equals + 1)..].Replace('+', ' ')).Trim();
                    subject = value.Length > 0 ? value : DefaultSubject;
                }
            }
        }
        return (address, subject);
    }
}

/// <summary>One unsubscribe Post owes a sender, not asked before its undo window closes.</summary>
public sealed record OwedUnsubscribe(string Sender, string Route, DateTimeOffset OwedSinceUtc, DateTimeOffset NotBeforeUtc);

/// <summary>
/// The unsubscribes Post owes (Phase 2, release 1). The tap marks the sender's mail as marketing and deletes it at
/// once, undo-first; the request itself cannot be taken back, so it is owed here, held for the undo window, asked on
/// every sync until it lands, and let go after <see cref="GiveUpAfter"/>, which the Mailbox then says for a week.
/// Either way the sender's mail keeps going straight to the trash. Not thread-safe: the phone's store reads, changes
/// and writes it under one lock.
/// </summary>
public sealed class Unsubscribes
{
    /// <summary>How long an owed unsubscribe is tried before it is let go.</summary>
    public static readonly TimeSpan GiveUpAfter = TimeSpan.FromDays(7);

    private static readonly TimeSpan SaidFor = TimeSpan.FromDays(7);

    private readonly List<OwedUnsubscribe> owed = [];

    public IReadOnlyList<OwedUnsubscribe> Owed => owed;

    /// <summary>When an unsubscribe was last let go unanswered.</summary>
    public DateTimeOffset? GaveUpAt { get; private set; }

    public void Owe(string sender, string route, DateTimeOffset now, DateTimeOffset notBefore)
    {
        if (owed.All(entry => !Same(entry.Sender, sender)))
        {
            owed.Add(new OwedUnsubscribe(Key(sender), route, now, notBefore));
        }
    }

    public void Withdraw(string sender) => owed.RemoveAll(entry => Same(entry.Sender, sender));

    /// <summary>What is due now, oldest first.</summary>
    public IReadOnlyList<OwedUnsubscribe> Due(DateTimeOffset now) =>
        owed.Where(entry => entry.NotBeforeUtc <= now && now - entry.OwedSinceUtc <= GiveUpAfter)
            .OrderBy(entry => entry.OwedSinceUtc)
            .ToList();

    /// <summary>What one request came to. Landed: it is done. Refused: it waits for the next sync.</summary>
    public void Record(string sender, bool landed, DateTimeOffset now)
    {
        if (landed)
        {
            Withdraw(sender);
        }
    }

    /// <summary>Lets go of the requests owed past <see cref="GiveUpAfter"/>; how many.</summary>
    public int LetGo(DateTimeOffset now)
    {
        var gone = owed.RemoveAll(entry => now - entry.OwedSinceUtc > GiveUpAfter);
        if (gone > 0)
        {
            GaveUpAt = now;
        }
        return gone;
    }

    internal void Restore(IEnumerable<OwedUnsubscribe> entries, DateTimeOffset? gaveUpAt)
    {
        owed.AddRange(entries);
        GaveUpAt = gaveUpAt;
    }

    /// <summary>The dog-ear for an unsubscribe let go, for a week after.</summary>
    public static (string Title, string Detail)? Notice(DateTimeOffset? gaveUpAt, DateTimeOffset now) =>
        gaveUpAt is { } at && now - at <= SaidFor
            ? ("An unsubscribe didn’t go through.",
               "Post asked for a week and the sender didn’t answer. Their mail still goes straight to the trash.")
            : null;

    private static string Key(string sender) => sender.Trim().ToLowerInvariant();

    private static bool Same(string left, string right) => Key(left) == Key(right);
}

/// <summary>The book as JSON, for the phone's preferences. Unreadable text is an empty book.</summary>
public static class UnsubscribesCodec
{
    private sealed record Stored(List<OwedUnsubscribe> Owed, DateTimeOffset? GaveUpAt);

    public static string Write(Unsubscribes book) => JsonSerializer.Serialize(new Stored([.. book.Owed], book.GaveUpAt));

    public static Unsubscribes Read(string? json)
    {
        var book = new Unsubscribes();
        if (string.IsNullOrWhiteSpace(json))
        {
            return book;
        }
        try
        {
            if (JsonSerializer.Deserialize<Stored>(json) is { } stored)
            {
                book.Restore(stored.Owed ?? [], stored.GaveUpAt);
            }
        }
        catch (JsonException)
        {
            // An unreadable book is an empty one: the owner's marks already keep the sender's mail out.
        }
        return book;
    }
}
