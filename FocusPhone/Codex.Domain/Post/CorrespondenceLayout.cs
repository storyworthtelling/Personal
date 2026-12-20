using System.Globalization;
using System.Text.RegularExpressions;
using Codex.Domain.Timeline;
using Storyworthtelling.Time;

namespace Codex.Domain.Post;

/// <summary>
/// One piece of a correspondence as it lies on the desk: its kind of paper, a heading (a mail's subject, a voicemail's
/// length, how a call went), its words, whether its own page reads on, who wrote it and when.
/// </summary>
public sealed record CorrespondencePiece(
    TimelineItem Item,
    PieceKind Kind,
    string? Heading,
    string Words,
    bool ReadsOn,
    string From,
    string When,
    bool Outgoing,
    bool HasPicture);

/// <summary>A line of an open correspondence: a pencilled day label, or a piece.</summary>
public sealed record CorrespondenceLine(string? Day, CorrespondencePiece? Piece)
{
    public static CorrespondenceLine DayOf(string day) => new(day, null);

    public static CorrespondenceLine Of(CorrespondencePiece piece) => new(null, piece);
}

/// <summary>A way to reach the person a correspondence is with.</summary>
public enum ReachWay
{
    Call,
    Email,
    Text,
}

/// <summary>Every way the owner can reach them, in the bar's order, and the one that leads.</summary>
public sealed record CorrespondenceReach(IReadOnlyList<ReachWay> Ways, ReachWay? Primary);

/// <summary>
/// A correspondence opened on the desk (Phase 2 design, the owner's approved mock-up): the pieces in the order they came
/// with a pencilled day label before each day; a text a postcard (a picture text half picture), a mail a letter or parcel
/// showing its subject and first lines, a call or voicemail a manila envelope with how it went, its length and its
/// transcript. The bar offers every way the owner has to reach them (owner's ruling).
/// </summary>
public static class CorrespondenceLayout
{
    /// <summary>How much of a letter's opening shows before "Read the whole letter".</summary>
    public const int LetterOpening = 180;

    // A leading length such as "(0:42)" or "2:05:", as Fi writes it before a transcript.
    private static readonly Regex LeadingLength = new(
        @"^\(?\s*\d{1,2}:\d{2}\s*\)?\s*[:\-–—]?\s*", RegexOptions.CultureInvariant);

    /// <summary>
    /// The lines of a correspondence. <paramref name="nameOf"/> names a contact key: a person's pieces are signed with
    /// their first name, a group's with its sender's whole name, the owner's own with "You".
    /// </summary>
    public static IReadOnlyList<CorrespondenceLine> Lay(
        IEnumerable<TimelineItem> items, bool isGroup, DateTimeOffset now, TimeZoneInfo zone, Func<string, string> nameOf)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var nowLocal = TimeZoneInfo.ConvertTime(now, zone).DateTime;
        var lines = new List<CorrespondenceLine>();
        DateTime? day = null;
        foreach (var item in items.OrderBy(item => item.TimestampUtc))
        {
            var local = TimeZoneInfo.ConvertTime(item.TimestampUtc, zone).DateTime;
            if (day != local.Date)
            {
                day = local.Date;
                lines.Add(CorrespondenceLine.DayOf(DayLabel(local.Date, nowLocal)));
            }
            lines.Add(CorrespondenceLine.Of(PieceOf(item, isGroup, local, nowLocal, nameOf)));
        }
        return lines;
    }

    /// <summary>A day's pencilled label: Today, Yesterday, its weekday within the week, then its date.</summary>
    public static string DayLabel(DateTime day, DateTime nowLocal)
    {
        var today = nowLocal.Date;
        if (day.Date == today)
        {
            return "Today";
        }
        if (day.Date == today.AddDays(-1))
        {
            return "Yesterday";
        }
        if (day.Date > today.AddDays(-7) && day.Date < today)
        {
            return day.ToString("dddd", CultureInfo.InvariantCulture);
        }
        return day.Year == today.Year
            ? TimeFormats.DateLong(day)
            : day.ToString("dddd, MMMM d, yyyy", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Every way to reach them, in the bar's order (Call, Email, Text), with Text leading where there is a number and
    /// Email where there is only an address. A group is texted only once every member is known, and emailed all once it
    /// has a letter to everyone (board 12): Email all, then Text all leading.
    /// </summary>
    public static CorrespondenceReach Reach(bool isGroup, bool groupKnown, bool hasPhone, bool hasEmail)
    {
        if (isGroup)
        {
            var groupWays = new List<ReachWay>();
            if (hasEmail)
            {
                groupWays.Add(ReachWay.Email);
            }
            if (groupKnown && hasPhone)
            {
                groupWays.Add(ReachWay.Text);
            }
            ReachWay? groupPrimary = groupWays.Contains(ReachWay.Text) ? ReachWay.Text : groupWays.Count > 0 ? groupWays[0] : null;
            return new CorrespondenceReach(groupWays, groupPrimary);
        }
        var ways = new List<ReachWay>();
        if (hasPhone)
        {
            ways.Add(ReachWay.Call);
        }
        if (hasEmail)
        {
            ways.Add(ReachWay.Email);
        }
        if (hasPhone)
        {
            ways.Add(ReachWay.Text);
        }
        ReachWay? primary = hasPhone ? ReachWay.Text : hasEmail ? ReachWay.Email : null;
        return new CorrespondenceReach(ways, primary);
    }

    /// <summary>A way's words on the bar: Call, Email, Text; a group's Email all and Text all.</summary>
    public static string Label(ReachWay way, bool isGroup) => isGroup && way != ReachWay.Call ? $"{way} all" : way.ToString();

    private static CorrespondencePiece PieceOf(
        TimelineItem item, bool isGroup, DateTime local, DateTime nowLocal, Func<string, string> nameOf)
    {
        var kind = MailboxBundles.KindOf(item);
        var when = local.Date == nowLocal.Date ? RelativeTime.Format(local, nowLocal) : TimeFormats.Clock12(local);
        var from = !item.Incoming ? "You" : isGroup ? nameOf(item.ContactKey) : FirstName(nameOf(item.ContactKey));
        if (isGroup && GroupLetters.IsToEveryone(item))
        {
            from += " · to everyone";
        }
        var (heading, words, readsOn) = item.Kind switch
        {
            TimelineItemKind.Email => (MailboxBundles.WordsOf(item), Opening(item.Snippet), true),
            TimelineItemKind.Voicemail => (MailboxBundles.WordsOf(item), Quoted(Transcript(item.Snippet)), false),
            TimelineItemKind.Call => (MailboxBundles.WordsOf(item), string.Empty, false),
            _ => ((string?)null, MailboxBundles.WordsOf(item), false),
        };
        return new CorrespondencePiece(
            item, kind, heading, words, readsOn, from, when, !item.Incoming, MailboxBundles.HasPicture(item));
    }

    // A letter's first lines, cut between words.
    private static string Opening(string? snippet)
    {
        var words = (snippet ?? string.Empty).Trim();
        if (words.Length <= LetterOpening)
        {
            return words;
        }
        var cut = words.LastIndexOf(' ', LetterOpening);
        return words[..(cut > 0 ? cut : LetterOpening)].TrimEnd(' ', ',', ';', ':') + "…";
    }

    private static string? Transcript(string? snippet)
    {
        var words = LeadingLength.Replace((snippet ?? string.Empty).Trim(), string.Empty).Trim();
        return words.Length == 0 || words.Equals("Voicemail", StringComparison.OrdinalIgnoreCase) ? null : words; // not copy: Fi's word for a message it couldn't transcribe
    }

    private static string Quoted(string? words) => words is null ? string.Empty : $"“{words}”";

    // A name is signed by its first word; a number, or a single word, is signed whole.
    private static string FirstName(string name)
    {
        var trimmed = name.Trim();
        var space = trimmed.IndexOf(' ');
        return space > 0 && trimmed.Any(char.IsLetter) ? trimmed[..space] : trimmed;
    }
}
