namespace Codex.Domain.Apps;

/// <summary>
/// How often the home screen asks the notification listener to say again which packages have a
/// notification (P14 follow-up: a bookmark lit by a notification the owner had already dealt with).
/// The listener broadcasts on every post or removal, but Home is unregistered whenever it is paused,
/// so a change that lands while another app is in front is missed; the resume request and this
/// timer bring the bookmarks back into step with the tray.
/// </summary>
public static class BookmarkRefresh
{
    /// <summary>Milliseconds between refresh requests while Home is in front.</summary>
    public const int IntervalMs = 15_000;
}
