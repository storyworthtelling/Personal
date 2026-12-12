using System.Security.Cryptography;
using System.Text;
using Codex.Domain.Timeline;

namespace Codex.Domain.Post;

/// <summary>
/// Post's newsletters for Foreword's next morning brief. An explicit receiver, a signature permission and an integer version,
/// as every contract between the apps is; the names are copied from Foreword's own identity file, and a guard reads both. The
/// broadcast is ordered, and Foreword's receiver answers <see cref="Kept"/> once the newsletter is on its shelf: only then
/// does Post file it.
/// </summary>
public static class NewsletterContract
{
    public const string Package = "com.storyworthtelling.dailyloader";
    public const string Receiver = Package + ".NewsletterReceiver";
    public const string Action = Package + ".action.NEWSLETTER";
    public const string Permission = Package + ".RECEIVE_NEWSLETTERS";

    // not copy: the wire names of the extras
    public const string IdExtra = "id";
    public const string TitleExtra = "title";
    public const string FromExtra = "from";
    public const string ReceivedExtra = "received";
    public const string BodyExtra = "body";

    /// <summary>The result code Foreword answers when it kept the newsletter (Android's RESULT_OK).</summary>
    public const int Kept = -1;

    /// <summary>The most characters of a newsletter's words that cross, well inside a broadcast's size.</summary>
    public const int MaxBody = 60_000;

    public const int MaxTitle = 200;
}

/// <summary>One newsletter as it crosses to Foreword. <see cref="Id"/> is a digest, never Post's source id.</summary>
public sealed record NewsletterPayload(string Id, string Title, string From, DateTimeOffset Received, string Body);

/// <summary>
/// Newsletters go to the next morning's brief and file themselves (Phase 2, release 1). The pure half: what crosses, and when
/// Foreword's refusals have gone on long enough to say so.
/// </summary>
public static class NewsletterHandoff
{
    /// <summary>The newsletter to hand over, or null when this mail is not a newsletter or has no words.</summary>
    public static NewsletterPayload? For(TimelineItem item, string? senderName)
    {
        var words = item.Body ?? item.Snippet;
        if (item.Kind != TimelineItemKind.Email || item.MailClass != MailClass.Newsletter || string.IsNullOrWhiteSpace(words))
        {
            return null;
        }

        var title = string.IsNullOrWhiteSpace(item.Subject) ? "A newsletter" : Cut(item.Subject.Trim(), NewsletterContract.MaxTitle);
        var from = string.IsNullOrWhiteSpace(senderName) ? (item.FromAddress ?? item.ContactKey) : senderName.Trim();
        return new NewsletterPayload(Id(item.SourceId), title, from, item.TimestampUtc, Cut(words.Trim(), NewsletterContract.MaxBody));
    }

    /// <summary>The dog-ear once Foreword has refused newsletters for a day; Foreword not installed is ordinary and never counts.</summary>
    public static (string Title, string Detail)? Notice(DateTimeOffset? failingSince, DateTimeOffset now) =>
        failingSince is { } since && now - since >= JunkMail.QuietFor
            ? ("Newsletters aren’t reaching Foreword.",
               "They wait in the Mailbox and Post offers them again on every sync. Diagnostics has the details.")
            : null;

    private static string Id(string sourceId) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("newsletter:" + sourceId)))[..16]; // not copy: a digest's salt

    private static string Cut(string text, int most) => text.Length <= most ? text : text[..(most - 1)] + "…";
}
