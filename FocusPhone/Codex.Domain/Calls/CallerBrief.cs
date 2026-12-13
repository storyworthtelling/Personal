using System.Globalization;
using System.Text;
using Codex.Domain.Timeline;

namespace Codex.Domain.Calls;

/// <summary>
/// The answer screen's ask of Post (Phase 2, release 1, round four): Flyleaf names the caller, Post answers twice, first with
/// the caller's photo and the last hour's words, then with a short summary of the week's correspondence. An explicit
/// broadcast each way under one signature permission, with a version, and a request id so a late answer for an earlier ring
/// is dropped. Every name here is pinned by RepoGuards' ContractPermissionsTests and by Codex.Tests.
/// </summary>
public static class CallerBriefContract
{
    public const string PostPackage = "com.storyworthtelling.focusphone.communication";
    public const string FlyleafPackage = "com.storyworthtelling.focusphone.launcher";

    /// <summary>Held by both apps: Flyleaf asks under it, Post answers under it, and each receiver is guarded by it.</summary>
    public const string Permission = PostPackage + ".CALLER_BRIEF";

    public const string RequestAction = PostPackage + ".CALLER_BRIEF_REQUEST";
    public const string RequestReceiver = PostPackage + ".CallerBriefReceiver";
    public const string ReplyAction = FlyleafPackage + ".CALLER_BRIEF_REPLY";
    public const string ReplyReceiver = FlyleafPackage + ".CallerBriefReplyReceiver";

    public const string RequestIdExtra = "requestId"; // not copy: wire names
    public const string CallerExtra = "caller";
    public const string NumberExtra = "number";
    public const string StageExtra = "stage";
    public const string PhotoExtra = "photo";
    public const string SummaryExtra = "summary";
    public const string WordsExtra = "words";
    public const string SentAtExtra = "sentAt";
    public const string RoutesExtra = "routes";
    public const string WeekExtra = "week";

    /// <summary>The first answer: who they are, their photo and the last hour's words, sent at once.</summary>
    public const string StageFound = "found";

    /// <summary>The second answer: the week's summary, or none.</summary>
    public const string StageSummary = "summary";
}

/// <summary>One message with the caller, from the Mailbox or filed.</summary>
public sealed record CallerMessage(
    TimelineItemKind Kind,
    bool Incoming,
    DateTimeOffset SentAtUtc,
    string? Subject,
    string? Text,
    bool Filed);

/// <summary>The caller's own words from the last hour, exactly, with when and how they came.</summary>
public sealed record LastHourWords(string Words, DateTimeOffset SentAtUtc, string Route);

public enum CallerBriefOutcome
{
    None,
    Written,
    NoKey,
    Failed,
}

/// <summary>
/// What the answer screen says about a caller (the owner's approved round four). <b>This week</b>: two or three sentences by
/// Claude over the last seven days of texts and mail with them, both ways, filed messages included, since what was already
/// dealt with is often why they are calling. <b>Last hour</b>: their exact words, newest last. Pure: Post gathers the
/// messages, Flyleaf draws the screen.
/// </summary>
public static class CallerBrief
{
    public static readonly TimeSpan Week = TimeSpan.FromDays(7);
    public static readonly TimeSpan Hour = TimeSpan.FromHours(1);

    /// <summary>The most last-hour messages shown, newest kept.</summary>
    public const int MostLastHour = 4;

    /// <summary>A last-hour message longer than this is cut at a word with an ellipsis.</summary>
    public const int MostLastHourChars = 280;

    /// <summary>The week as sent to Claude, newest kept when it runs over.</summary>
    public const int MostPromptChars = 12_000;

    /// <summary>A summary longer than this is cut at its last whole sentence.</summary>
    public const int MostSummaryChars = 420;

    private const int MostLineChars = 600;

    public const string Instruction =
        "You help someone decide whether to answer a phone call that is ringing now. You are given their texts and emails with the " +
        "caller over the last seven days, both ways, oldest first; some were already dealt with and filed. In two or three plain " +
        "sentences, at most sixty words, say what is going on between them and what the caller is likely calling about. Call the " +
        "caller by their first name and the reader “you”. Use only what the messages say; never guess at anything they " +
        "do not. Reply with the sentences alone.";

    /// <summary>The week's messages with the caller, oldest first: texts, mail and voicemail (never a call), each once.</summary>
    /// <summary>One Mailbox or filed item as the brief reads it: an email's body, else what the row shows.</summary>
    public static CallerMessage Message(TimelineItem item, bool filed) =>
        new(item.Kind, item.Incoming, item.TimestampUtc, item.Subject,
            string.IsNullOrWhiteSpace(item.Body) ? item.Snippet : item.Body, filed);

    /// <summary>
    /// The caller's week from what the Mailbox holds and what was filed, matched as the Mailbox merges a person (the contact
    /// card's numbers and addresses and the owner's links, through <paramref name="resolver"/>), so a filed email from the
    /// caller counts beside their texts.
    /// </summary>
    public static IReadOnlyList<CallerMessage> Gather(
        IIdentityResolver resolver, string threadKey, IEnumerable<TimelineItem> live, IEnumerable<TimelineItem> filed, DateTimeOffset now)
    {
        bool Theirs(TimelineItem item) =>
            !string.IsNullOrWhiteSpace(item.ContactKey) && resolver.ResolveThreadKey(item.ContactKey) == threadKey;

        return InWeek(
            live.Where(Theirs).Select(item => Message(item, filed: false))
                .Concat(filed.Where(Theirs).Select(item => Message(item, filed: true))),
            now);
    }

    public static IReadOnlyList<CallerMessage> InWeek(IEnumerable<CallerMessage> messages, DateTimeOffset now) =>
        messages
            .Where(message => message.Kind != TimelineItemKind.Call)
            .Where(message => message.SentAtUtc <= now && now - message.SentAtUtc <= Week)
            .Where(message => !string.IsNullOrWhiteSpace(message.Text) || !string.IsNullOrWhiteSpace(message.Subject))
            .GroupBy(message => (message.SentAtUtc, message.Kind, message.Incoming, message.Subject, message.Text))
            .Select(group => group.First())
            .OrderBy(message => message.SentAtUtc)
            .ToList();

    /// <summary>What the caller sent in the last hour, word for word (an email as its subject and opening), newest last.</summary>
    public static IReadOnlyList<LastHourWords> LastHour(IReadOnlyList<CallerMessage> week, DateTimeOffset now) =>
        week
            .Where(message => message.Incoming && now - message.SentAtUtc <= Hour)
            .TakeLast(MostLastHour)
            .Select(message => new LastHourWords(Cut(Words(message), MostLastHourChars), message.SentAtUtc, Route(message.Kind)))
            .ToList();

    public static string Route(TimelineItemKind kind) => kind switch
    {
        TimelineItemKind.Email => "email",
        TimelineItemKind.Voicemail => "voicemail",
        _ => "text",
    };

    /// <summary>The week as Claude reads it: one line a message, newest kept within <see cref="MostPromptChars"/>.</summary>
    public static string Prompt(string caller, IReadOnlyList<CallerMessage> week, DateTimeOffset now)
    {
        var lines = new List<string>();
        var length = 0;
        foreach (var message in week.Reverse())
        {
            var line = Line(message);
            if (length + line.Length > MostPromptChars)
            {
                break;
            }
            lines.Add(line);
            length += line.Length + 1;
        }
        lines.Reverse();

        var prompt = new StringBuilder();
        prompt.Append("Caller: ").AppendLine(caller.Trim());
        prompt.Append("Now: ").AppendLine(now.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture));
        prompt.AppendLine("Messages:");
        foreach (var line in lines)
        {
            prompt.AppendLine(line);
        }
        return prompt.ToString();
    }

    /// <summary>The reply as the screen shows it: trimmed, unquoted, ending at a whole sentence within the limit.</summary>
    public static string? Summary(string? reply)
    {
        var text = reply?.Trim().Trim('"', '“', '”').Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }
        if (text.Length <= MostSummaryChars)
        {
            return text;
        }
        var cut = text[..MostSummaryChars];
        var end = cut.LastIndexOfAny(['.', '!', '?']);
        return end > 0 ? cut[..(end + 1)] : Cut(text, MostSummaryChars - 1);
    }

    /// <summary>A caller with no photo: the initials of their first and last names, or a question mark for a number.</summary>
    public static string Initials(string caller)
    {
        var words = caller.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(word => char.IsLetter(word[0]))
            .ToList();
        if (words.Count == 0 || caller.Trim() == AnswerScreen.UnknownCaller)
        {
            return "?";
        }
        var named = words.Where(word => char.IsUpper(word[0])).ToList();
        var first = (named.Count > 0 ? named : words)[0];
        var last = named.Count > 1 ? named[^1] : null;
        return (char.ToUpperInvariant(first[0]) + (last is null ? string.Empty : char.ToUpperInvariant(last[0]).ToString()));
    }

    /// <summary>The caller's number: CallStyle's person address when it is a <c>tel:</c>, else the title when it is a number.</summary>
    public static string? NumberFrom(string? personUri, string? title = null)
    {
        if (personUri is not null && personUri.StartsWith("tel:", StringComparison.OrdinalIgnoreCase))
        {
            var number = Uri.UnescapeDataString(personUri[4..]).Trim();
            return number.Length > 0 ? number : null;
        }
        var trimmed = title?.Trim();
        return !string.IsNullOrEmpty(trimmed) && trimmed.Any(char.IsDigit) && !trimmed.Any(char.IsLetter) ? trimmed : null;
    }

    /// <summary>One line for the log loop: counts and outcomes, never a name or a word of a message.</summary>
    public static string Line(bool found, int weekCount, int lastHourCount, CallerBriefOutcome summary, bool photo)
    {
        if (!found)
        {
            return "CALLER BRIEF not found";
        }
        var words = summary switch
        {
            CallerBriefOutcome.Written => "summary written",
            CallerBriefOutcome.NoKey => "no summary (no key)",
            CallerBriefOutcome.Failed => "no summary (the call failed)",
            _ => "no summary (nothing this week)",
        };
        return $"CALLER BRIEF found, {weekCount} this week, {lastHourCount} in the last hour, {(photo ? "photo" : "no photo")}, {words}";
    }

    private static string Line(CallerMessage message)
    {
        var how = $"{Route(message.Kind)} from {(message.Incoming ? "them" : "you")}{(message.Filed ? ", filed" : string.Empty)}";
        var when = message.SentAtUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        var words = Cut(Words(message).ReplaceLineEndings(" "), MostLineChars);
        return $"[{when}, {how}] {words}";
    }

    private static string Words(CallerMessage message)
    {
        var text = message.Text?.Trim() ?? string.Empty;
        var subject = message.Subject?.Trim();
        return string.IsNullOrEmpty(subject) ? text
            : string.IsNullOrEmpty(text) ? subject
            : $"{subject}: {text}";
    }

    private static string Cut(string text, int most)
    {
        if (text.Length <= most)
        {
            return text;
        }
        var cut = text[..most];
        var space = cut.LastIndexOf(' ');
        return (space > most / 2 ? cut[..space] : cut).TrimEnd() + "…";
    }
}

/// <summary>What the week's part of the answer screen shows.</summary>
public enum WeekShows
{
    /// <summary>Nothing: no messages this week, Post didn't answer, or no summary could be written.</summary>
    Nothing,

    /// <summary>The status line: Post is still reading the week.</summary>
    Reading,

    /// <summary>The summary.</summary>
    Summary,
}

/// <summary>
/// What Flyleaf holds for the ringing call's brief: asked, then Post's two answers as they come. Kept in memory only, and
/// only for the request it names, so a late answer for an earlier ring changes nothing.
/// </summary>
public sealed record CallerBriefState(
    string RequestId,
    DateTimeOffset AskedAtUtc,
    bool Found,
    int WeekCount,
    IReadOnlyList<LastHourWords> LastHour,
    byte[]? Photo,
    string? Summary,
    bool SummaryDone)
{
    /// <summary>How long the screen says it is reading before it gives up on Post's answer.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    public static CallerBriefState Asked(string requestId, DateTimeOffset now) =>
        new(requestId, now, false, 0, [], null, null, false);

    public CallerBriefState WithFound(int weekCount, IReadOnlyList<LastHourWords> lastHour, byte[]? photo) =>
        this with { Found = true, WeekCount = weekCount, LastHour = lastHour, Photo = photo };

    public CallerBriefState WithSummary(string? summary) =>
        this with { Summary = CallerBrief.Summary(summary), SummaryDone = true };

    public WeekShows Week(DateTimeOffset now) =>
        Summary is not null ? WeekShows.Summary
        : SummaryDone || (Found && WeekCount == 0) || now - AskedAtUtc > Patience ? WeekShows.Nothing
        : WeekShows.Reading;
}

/// <summary>The answer screen's words (the owner's approved round four).</summary>
public static class CallerBriefWords
{
    public const string ThisWeek = "This week";
    public const string LastHour = "Last hour";
    public const string OpenPhoneApp = "Open the phone app";

    /// <summary>"Reading this week’s messages with Robin…", or without a name when the caller is a number.</summary>
    public static string Reading(string caller)
    {
        var first = FirstName(caller);
        return first is null ? "Reading this week’s messages…" : $"Reading this week’s messages with {first}…";
    }

    /// <summary>"12m ago · text": when the words came, the suite's relative time, and how.</summary>
    public static string When(LastHourWords words, DateTimeOffset now, TimeZoneInfo zone) =>
        $"{Storyworthtelling.Time.RelativeTime.Format(words.SentAtUtc, now, zone)} · {words.Route}";

    public static string? FirstName(string caller)
    {
        var trimmed = caller.Trim();
        if (trimmed.Length == 0 || trimmed == AnswerScreen.UnknownCaller || !trimmed.Any(char.IsLetter))
        {
            return null;
        }
        return trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
    }
}
