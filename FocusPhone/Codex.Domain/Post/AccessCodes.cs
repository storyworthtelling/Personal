using System.Text.RegularExpressions;
using Codex.Domain.Timeline;

namespace Codex.Domain.Post;

/// <summary>
/// One-time access codes (a sign-in, verification or security code sent by text) are deleted ten minutes after they
/// arrive and never filed (owner's ruling, Dec 2026): a code is spent once it is typed, and a kept one is only a key
/// lying about. The rule leans toward keeping a text: a person's text needs one of the phrases a code message uses
/// ("verification code", "don't share"), so "the door code is 4521" stays; a short-code or named sender, which only
/// sends automated messages, needs the word "code" or "PIN" beside a number.
/// </summary>
public static class AccessCodes
{
    /// <summary>How long a code stays before it is deleted.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    // Four to eight digits, a 3-3 pair ("482-913"), or Google's "G-482913"; never part of a longer run of digits.
    private static readonly Regex Number = new(
        @"(?<![\w-])(?:[A-Za-z]-)?(?:\d{3}[- ]\d{3}|\d{4,8})(?![\w-])", RegexOptions.CultureInvariant);

    // Phrases only a code message uses, whoever sends it.
    private static readonly string[] CodePhrases =
    [
        "verification code", "security code", "authentication code", "access code", "login code", "log-in code",
        "sign-in code", "sign in code", "one-time", "one time pass", "one time code", "passcode", "otp",
        "don't share", // not copy: matched against a sender's words, with the curly apostrophe made straight first
        "do not share", "never share", "is your code", "your code is", "to log in", "to sign in", "will never call",
    ];

    // Enough from a sender that only sends automated messages.
    private static readonly Regex AutomatedWord = new(@"\b(?:code|pin)\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>Whether a text is a one-time access code: incoming, one-to-one, a number beside a code's words.</summary>
    public static bool IsCode(TimelineItem item)
    {
        if (item.Kind != TimelineItemKind.Message || !item.Incoming || item.IsGroup)
        {
            return false;
        }

        var words = (item.Snippet ?? string.Empty).Replace('’', '\'');
        if (!Number.IsMatch(words))
        {
            return false;
        }

        var lower = words.ToLowerInvariant();
        if (CodePhrases.Any(phrase => Regex.IsMatch(lower, $@"(?<!\w){Regex.Escape(phrase)}(?!\w)", RegexOptions.CultureInvariant)))
        {
            return true;
        }
        return IsAutomatedSender(item.ContactKey) && AutomatedWord.IsMatch(words);
    }

    /// <summary>Whether a text is a code whose ten minutes are up: gone from the Mailbox even before its delete lands.</summary>
    public static bool IsSpent(TimelineItem item, DateTimeOffset now) => now - item.TimestampUtc >= Lifetime && IsCode(item);

    /// <summary>The codes whose ten minutes are up.</summary>
    public static IReadOnlyList<TimelineItem> Due(IEnumerable<TimelineItem> items, DateTimeOffset now) =>
        items.Where(item => IsSpent(item, now)).ToList();

    /// <summary>When the next waiting code comes due, or null with none waiting.</summary>
    public static DateTimeOffset? NextDue(IEnumerable<TimelineItem> items, DateTimeOffset now)
    {
        DateTimeOffset? next = null;
        foreach (var item in items)
        {
            var due = item.TimestampUtc + Lifetime;
            if (due > now && IsCode(item) && (next is null || due < next))
            {
                next = due;
            }
        }
        return next;
    }

    // A short code (at most six digits) or a named sender ("examplebank"): neither is a person's number.
    private static bool IsAutomatedSender(string contactKey) =>
        !contactKey.Contains('@')
        && (contactKey.All(char.IsAsciiDigit) ? contactKey.Length is > 0 and <= 6 : contactKey.Any(char.IsLetter));
}
