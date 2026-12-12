namespace Codex.Domain.Timeline;

/// <summary>
/// Collapses the same real-world event captured by two sources into one item.
/// An incoming text lands in both the SMS provider (SourceId sms:/mms:) and
/// the notification listener (SourceId {key}:{millis}), and a voicemail lands
/// in both the call log (raw row id) and the dialer notification (SourceId
/// vm:...), so (kind, source id) dedup cannot catch them. The provider wins
/// for texts (the listener's remaining job is RCS, which never reaches the
/// provider); the notification wins for voicemails (it carries the
/// transcription). Notification items may be keyed by display name rather
/// than number, so a non-numeric key matches across contact keys.
/// </summary>
public static class NearDuplicateCollapser
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(3);

    // Separators Fi puts between its wrapper ("Voicemail from …") and the transcript.
    private static readonly char[] WrapperSeparators = [':', '—', '–', '-'];

    public static IReadOnlyList<TimelineItem> Collapse(IReadOnlyList<TimelineItem> items)
    {
        // Each candidate is compared only with the items inside its three-minute window, found by a search over a
        // time-sorted copy, rather than with every provider text on the phone (efficiency audit §23).
        var providerTexts = new WindowIndex(items.Where(item => IsProviderText(item) || IsBridgeText(item) || IsFiVoicemail(item)));
        var voicemailNotifications = new WindowIndex(items
            .Where(item => item.Kind == TimelineItemKind.Voicemail && HasPrefix(item, "vm:")));

        var groupNotifications = new WindowIndex(items.Where(IsGroupNotificationText));

        return items
            .Where(item => !IsShadowedNotificationText(item, providerTexts))
            .Where(item => !IsOneToOneFallbackOfGroupText(item, groupNotifications))
            .Where(item => !IsShadowedCallLogVoicemail(item, voicemailNotifications))
            .ToList();
    }

    /// <summary>
    /// The items the merge was hiding only because of <paramref name="removed"/> — a copy of the
    /// same message that yielded to one the owner has now filed. Filing hides what the Mailbox
    /// showed, so these must be hidden with it, or they step into the gap and the correspondence
    /// comes back under another face (a group text as a list of numbers).
    /// </summary>
    public static IReadOnlyList<TimelineItem> Twins(
        IReadOnlyList<TimelineItem> pool, IReadOnlyCollection<TimelineItem> removed)
    {
        var distinct = pool.DistinctBy(item => (item.Kind, item.SourceId)).ToList();
        var gone = removed.Select(item => (item.Kind, item.SourceId)).ToHashSet();
        var shown = Collapse(distinct).Select(item => (item.Kind, item.SourceId)).ToHashSet();
        return Collapse(distinct.Where(item => !gone.Contains((item.Kind, item.SourceId))).ToList())
            .Where(item => !shown.Contains((item.Kind, item.SourceId)))
            .ToList();
    }

    private static bool IsProviderText(TimelineItem item) =>
        item.Kind == TimelineItemKind.Message && (HasPrefix(item, "sms:") || HasPrefix(item, "mms:"));

    // A Fi voicemail is the transcript SMS, read as a voicemail (FiVoicemail.TryParse). It is
    // the provider's record of that message, so it shadows the notification copy the same way
    // a provider text does — but its snippet is only the transcript, not the wrapped body the
    // notification shows, so the text must end with it rather than equal it.
    private static bool IsFiVoicemail(TimelineItem item) =>
        item.Kind == TimelineItemKind.Voicemail && HasPrefix(item, "fivm:");

    // A message from the Messages-for-Web bridge: Google Messages' own record of it, so it
    // shadows a notification copy the same way a provider row does.
    private static bool IsBridgeText(TimelineItem item) =>
        item.Kind == TimelineItemKind.Message && HasPrefix(item, "gm:");

    private static bool IsShadowedNotificationText(TimelineItem item, WindowIndex providerTexts)
    {
        if (item.Kind != TimelineItemKind.Message || IsProviderText(item) || IsBridgeText(item))
        {
            return false;
        }
        return providerTexts.Near(item).Any(provider =>
            // A group's notification copy yields only to the provider's own group copy;
            // against a one-to-one fallback it is the one that knows where the message belongs.
            (!item.IsGroup || provider.IsGroup)
            && provider.Incoming == item.Incoming
            && (IsFiVoicemail(provider) ? IsWrappedTranscript(item.Snippet, provider.Snippet) : SnippetsMatch(provider, item))
            && WithinWindow(provider, item)
            && KeysCompatible(item, provider));
    }

    /// <summary>
    /// Whether <paramref name="source"/> (a provider or bridge text) is the same message as the
    /// notification copy <paramref name="copy"/>, by the rule the merge itself uses. For a copy
    /// the owner already filed or deleted, whose twin arrives later (<see cref="Codex.Domain.Post.MessagesDeletes"/>).
    /// </summary>
    public static bool Shadows(TimelineItem source, TimelineItem copy) =>
        source.Kind == TimelineItemKind.Message
        && (IsProviderText(source) || IsBridgeText(source))
        && copy.Kind == TimelineItemKind.Message
        && !IsProviderText(copy) && !IsBridgeText(copy)
        && (!copy.IsGroup || source.IsGroup)
        && source.Incoming == copy.Incoming
        && SnippetsMatch(source, copy)
        && WithinWindow(source, copy)
        && KeysCompatible(copy, source);

    private static bool IsGroupNotificationText(TimelineItem item) =>
        item.Kind == TimelineItemKind.Message && item.IsGroup && !IsProviderText(item) && !IsBridgeText(item);

    /// <summary>
    /// An RCS group message another phone gave up on comes in a second time as a plain SMS
    /// from just its sender. When Google Messages' notification still has it as the group's,
    /// the one-to-one provider copy steps aside, so the message reads in its group rather than
    /// under one member. The provider row itself is untouched — only the merge view changes.
    /// </summary>
    private static bool IsOneToOneFallbackOfGroupText(TimelineItem item, WindowIndex groupNotifications) =>
        IsProviderText(item)
        && !item.IsGroup
        && groupNotifications.Near(item).Any(notification =>
            notification.Incoming == item.Incoming
            && SnippetsMatch(notification, item)
            && WithinWindow(notification, item)
            && KeysCompatible(notification, item));

    private static bool IsShadowedCallLogVoicemail(TimelineItem item, WindowIndex notifications)
    {
        if (item.Kind != TimelineItemKind.Voicemail || HasPrefix(item, "vm:"))
        {
            return false;
        }
        return notifications.Near(item).Any(notification =>
            WithinWindow(notification, item) && KeysCompatible(notification, item));
    }

    private static bool HasPrefix(TimelineItem item, string prefix) =>
        item.SourceId.StartsWith(prefix, StringComparison.Ordinal);

    private static bool SnippetsMatch(TimelineItem a, TimelineItem b) =>
        (a.Snippet ?? "").Trim() == (b.Snippet ?? "").Trim();

    /// <summary>
    /// True when <paramref name="notificationText"/> is the wrapped form of the Fi voicemail
    /// whose shown words are <paramref name="transcript"/>. With words, the transcript must sit
    /// after a wrapper separator (Fi's own "(0:04):" or a colon); the separator is what stops a
    /// reply like "Oh, hi" from matching a transcript of "hi". With no words the shown label is
    /// "Voicemail", and only Fi's own footer identifies its notification copy.
    /// </summary>
    private static bool IsWrappedTranscript(string? notificationText, string? transcript)
    {
        var text = (notificationText ?? "").Trim();
        var words = (transcript ?? "").Trim();
        if (words.Length == 0 || text.Length == 0)
        {
            return false;
        }
        if (words == "Voicemail")
        {
            return text.Contains(VoicemailTranscript.ListenFooter, StringComparison.OrdinalIgnoreCase);
        }

        var at = text.IndexOf(words, StringComparison.Ordinal);
        if (at <= 0)
        {
            return false;
        }
        var wrapper = text[..at].TrimEnd();
        return wrapper.Length > 0 && WrapperSeparators.Contains(wrapper[^1]);
    }

    private static bool WithinWindow(TimelineItem a, TimelineItem b) =>
        (a.TimestampUtc - b.TimestampUtc).Duration() <= Window;

    /// <summary>
    /// The notification key matches when equal, or when it is a display name
    /// (non-numeric) that could not be resolved to the provider's number.
    /// </summary>
    private static bool KeysCompatible(TimelineItem notification, TimelineItem other) =>
        notification.ContactKey == other.ContactKey
        || !notification.ContactKey.All(char.IsAsciiDigit);

    /// <summary>Items sorted by time, so those within <see cref="Window"/> of one are found by a binary search.</summary>
    private sealed class WindowIndex
    {
        private readonly TimelineItem[] sorted;

        public WindowIndex(IEnumerable<TimelineItem> items) =>
            sorted = items.OrderBy(item => item.TimestampUtc.UtcTicks).ToArray();

        public IEnumerable<TimelineItem> Near(TimelineItem item)
        {
            var from = (item.TimestampUtc - Window).UtcTicks;
            var to = (item.TimestampUtc + Window).UtcTicks;
            for (var index = FirstAtOrAfter(from); index < sorted.Length && sorted[index].TimestampUtc.UtcTicks <= to; index++)
            {
                yield return sorted[index];
            }
        }

        private int FirstAtOrAfter(long ticks)
        {
            var low = 0;
            var high = sorted.Length;
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (sorted[middle].TimestampUtc.UtcTicks < ticks)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }
            return low;
        }
    }
}
