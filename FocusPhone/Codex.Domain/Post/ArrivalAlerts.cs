using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Codex.Domain.Timeline;

namespace Codex.Domain.Post;

/// <summary>A text Post has already alerted for: who sent it, a fingerprint of its words, and when it was sent.</summary>
public sealed record ArrivalHeard(string SenderKey, string Fingerprint, DateTimeOffset SentAt);

/// <summary>
/// One buzz per text, whichever route brought it in (Phase 2, release 1). A text reaches Post
/// through the Messages-for-Web bridge and through Google Messages' own notification, and
/// only the notification route used to alert — so while the bridge delivered on time and the
/// listener was not bound (its access is granted by hand, and a factory reset takes it away),
/// a text arrived with no buzz on the phone or the wrist. Both routes now ask
/// <see cref="ShouldAlert"/>, and the second copy of one text, matched by sender, words and
/// moment, stays quiet.
/// </summary>
public static class ArrivalAlerts
{
    /// <summary>How far apart two routes' copies of one text may be stamped.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(3);

    /// <summary>The most texts remembered; more than arrive inside <see cref="Forget"/> on any real day.</summary>
    public const int Cap = 50;

    /// <summary>How long a text is remembered: past <see cref="TextAlerts.Fresh"/> and the window, nothing can match it.</summary>
    public static readonly TimeSpan Forget = TextAlerts.Fresh + Window + Window;

    /// <summary>True when this arriving item is a fresh incoming text no route has alerted for yet.</summary>
    public static bool ShouldAlert(TimelineItem item, IReadOnlyList<ArrivalHeard> heard, DateTimeOffset now)
    {
        if (item.Kind != TimelineItemKind.Message || !item.Incoming || item.TimestampUtc <= now - TextAlerts.Fresh)
        {
            return false;
        }
        var fingerprint = Fingerprint(item.Snippet);
        return !heard.Any(earlier =>
            earlier.Fingerprint == fingerprint
            && (earlier.SentAt - item.TimestampUtc).Duration() <= Window
            && SameSender(earlier.SenderKey, item.ContactKey));
    }

    /// <summary>
    /// The alert for a text the bridge brought: shaped as <see cref="TextAlerts.Decide"/> shapes a
    /// notification's, so the phone and the wrist say the same whichever route came first.
    /// </summary>
    public static TextAlert AlertFor(TimelineItem item, string senderName, string? groupTitle)
    {
        var words = string.IsNullOrWhiteSpace(item.Snippet) ? "New message" : item.Snippet.Trim();
        return item.GroupId is null
            ? new TextAlert(item.ContactKey, senderName, words, 1, item.TimestampUtc, senderName)
            : new TextAlert(TimelineMerger.GroupThreadKey(item.GroupId), groupTitle ?? "Group",
                $"{senderName}: {words}", 1, item.TimestampUtc, senderName);
    }

    /// <summary>The memory with this item added, the forgotten dropped and the oldest past <see cref="Cap"/> let go.</summary>
    public static IReadOnlyList<ArrivalHeard> Remember(IReadOnlyList<ArrivalHeard> heard, TimelineItem item, DateTimeOffset now)
    {
        var kept = heard
            .Where(earlier => earlier.SentAt > now - Forget)
            .Append(new ArrivalHeard(item.ContactKey, Fingerprint(item.Snippet), item.TimestampUtc))
            .ToList();
        return kept.Count > Cap ? kept[^Cap..] : kept;
    }

    /// <summary>A short fingerprint of a text's words, so the memory never holds the words themselves.</summary>
    public static string Fingerprint(string? words)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes((words ?? string.Empty).Trim()));
        return Convert.ToHexString(bytes, 0, 8);
    }

    /// <summary>The memory as one stored string: a line per text, its parts separated by tabs.</summary>
    public static string Write(IReadOnlyList<ArrivalHeard> heard) =>
        string.Join('\n', heard.Select(earlier => string.Join('\t',
            Uri.EscapeDataString(earlier.SenderKey),
            earlier.Fingerprint,
            earlier.SentAt.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture))));

    /// <summary>The memory read back; a line that does not read is skipped, so a damaged memory costs at most a repeat buzz.</summary>
    public static IReadOnlyList<ArrivalHeard> Read(string? stored)
    {
        if (string.IsNullOrEmpty(stored))
        {
            return [];
        }
        var heard = new List<ArrivalHeard>();
        foreach (var line in stored.Split('\n'))
        {
            var parts = line.Split('\t');
            if (parts.Length == 3
                && long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var sent))
            {
                heard.Add(new ArrivalHeard(Uri.UnescapeDataString(parts[0]), parts[1], DateTimeOffset.FromUnixTimeMilliseconds(sent)));
            }
        }
        return heard;
    }

    // Two numbers must be the same number. A notification can name the sender rather than
    // give a number (a name the reverse lookup did not find), and then the words and the
    // moment are what match.
    private static bool SameSender(string earlier, string arriving) =>
        string.Equals(earlier, arriving, StringComparison.Ordinal) || !IsNumber(earlier) || !IsNumber(arriving);

    private static bool IsNumber(string key) => key.Length > 0 && key.All(char.IsAsciiDigit);
}
