using System.Globalization;
using System.Text.RegularExpressions;
using Codex.Domain.Timeline;
using Storyworthtelling.Time;

namespace Codex.Domain.Post;

/// <summary>What a piece of correspondence is on the desk (the owner's approved Mailbox, Phase 2 design).</summary>
public enum PieceKind
{
    /// <summary>A text.</summary>
    Postcard,

    /// <summary>A mail.</summary>
    Letter,

    /// <summary>A call or a voicemail.</summary>
    Envelope,

    /// <summary>A mail carrying a file.</summary>
    Parcel,
}

/// <summary>The piece on top of a bundle: its kind, who sent it (a group's only), its words, and whether it carries a picture.</summary>
public sealed record MailboxPiece(PieceKind Kind, string? From, string Words, DateTimeOffset When, bool HasPicture);

/// <summary>
/// One correspondence as a bundle on the desk: the kinds waiting in it, newest first; the newest piece in full; how many
/// older pieces show a corner behind it.
/// </summary>
public sealed record MailboxBundle(
    string ContactKey,
    IReadOnlyList<PieceKind> Marks,
    MailboxPiece Top,
    int CornersBehind,
    DateTimeOffset Newest,
    bool IsGroup);

/// <summary>The Mailbox's two piles: the people, then the businesses and lists, each in the order it came.</summary>
public sealed record MailboxPiles(IReadOnlyList<ContactThread> People, IReadOnlyList<ContactThread> Businesses);

/// <summary>
/// The Mailbox as bundles on the desk (Phase 2 design, the owner's approved mock-up 1). One bundle a correspondence: the
/// newest piece shown in full (a text's whole words, a mail's subject, a voicemail's length), the kinds waiting as marks,
/// at most two older corners behind it. People come first; mail from businesses and lists lies in a quieter pile below.
/// </summary>
public static class MailboxBundles
{
    /// <summary>How many older pieces show a corner behind the top one.</summary>
    public const int MostCornersBehind = 2;

    // A leading length such as "(0:42):" or "2:05:", as Fi writes it before a transcript.
    private static readonly Regex LeadingLength = new(
        @"^\(?\s*(\d{1,2}):(\d{2})\s*\)?", RegexOptions.CultureInvariant);

    /// <summary>What a piece is: a text a postcard, a call or voicemail an envelope, a mail a letter or, with a file, a parcel.</summary>
    public static PieceKind KindOf(TimelineItem item) => item.Kind switch
    {
        TimelineItemKind.Message => PieceKind.Postcard,
        TimelineItemKind.Call or TimelineItemKind.Voicemail => PieceKind.Envelope,
        _ => item.Attachments.Any(attachment => !attachment.IsImage) ? PieceKind.Parcel : PieceKind.Letter,
    };

    /// <summary>Whether a piece is a picture postcard: a text carrying a photo or a clip.</summary>
    public static bool HasPicture(TimelineItem item) =>
        item.Kind == TimelineItemKind.Message
        && item.Attachments.Any(attachment => attachment.IsImage
            || attachment.MimeType.StartsWith("video/", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The words a piece shows on top: a text's whole words (or what it carries, when it has none), a mail's subject,
    /// a voicemail's length, and how a call went.
    /// </summary>
    public static string WordsOf(TimelineItem item)
    {
        var snippet = (item.Snippet ?? string.Empty).Trim();
        switch (item.Kind)
        {
            case TimelineItemKind.Message:
                return snippet.Length == 0 || snippet == "[MMS]" // not copy: the provider's placeholder for a wordless MMS
                    ? AttachmentSummary.Describe(item.Attachments)
                    : snippet;
            case TimelineItemKind.Email:
                var subject = (item.Subject ?? string.Empty).Trim();
                return subject.Length == 0 ? "No subject" : subject;
            case TimelineItemKind.Voicemail:
                var length = LeadingLength.Match(snippet);
                return length.Success
                    ? $"Voicemail · {Length(TimeSpan.FromSeconds(
                        int.Parse(length.Groups[1].Value, CultureInfo.InvariantCulture) * 60
                        + int.Parse(length.Groups[2].Value, CultureInfo.InvariantCulture)))}"
                    : "Voicemail";
            default:
                return item.CallRow switch
                {
                    { Type: 3 } => "Missed call",
                    { Type: 5 } => "Declined call",
                    { } row => $"Call · {Length(row.Connected)}",
                    null => snippet,
                };
        }
    }

    /// <summary>
    /// A correspondence as a bundle. <paramref name="nameOf"/> names a contact key; it is asked only for a group's
    /// sender, since a person's bundle carries their name on its band.
    /// </summary>
    public static MailboxBundle For(ContactThread thread, Func<string, string> nameOf)
    {
        var newestFirst = thread.Items.OrderByDescending(item => item.TimestampUtc).ToList();
        var top = newestFirst[0];
        var from = thread.IsGroup ? (top.Incoming ? nameOf(top.ContactKey) : "You") : null;
        return new MailboxBundle(
            thread.ContactKey,
            newestFirst.Select(KindOf).Distinct().ToList(),
            new MailboxPiece(KindOf(top), from, WordsOf(top), top.TimestampUtc, HasPicture(top)),
            Math.Min(newestFirst.Count - 1, MostCornersBehind),
            top.TimestampUtc,
            thread.IsGroup);
    }

    /// <summary>
    /// Whether a correspondence belongs in the businesses-and-lists pile: one sender, nothing but mail, and every mail
    /// judged a newsletter, bill, receipt or marketing, or offering a way off its list. Unsorted mail waits with the people.
    /// </summary>
    public static bool IsBusiness(ContactThread thread) =>
        !thread.IsGroup
        && thread.Items.Count > 0
        && thread.Items.All(item => item.Kind == TimelineItemKind.Email
            && (item.MailClass is MailClass.Newsletter or MailClass.Bill or MailClass.Transactional or MailClass.Marketing
                || !string.IsNullOrWhiteSpace(item.Unsubscribe)));

    /// <summary>The people first, then the businesses and lists, each keeping the order it was given in.</summary>
    public static MailboxPiles PeopleFirst(IEnumerable<ContactThread> ordered)
    {
        var people = new List<ContactThread>();
        var businesses = new List<ContactThread>();
        foreach (var thread in ordered)
        {
            (IsBusiness(thread) ? businesses : people).Add(thread);
        }
        return new MailboxPiles(people, businesses);
    }

    private static string Length(TimeSpan span) =>
        span.TotalSeconds < 60 ? Quantities.Count((long)span.TotalSeconds, "second") : Quantities.Duration(span);
}
