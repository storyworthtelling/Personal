namespace Foreword.Infrastructure.Nyt;

/// <summary>
/// The sentences NYT's page shows while it is still checking who is reading, and when it decides the
/// reader is not a subscriber. They arrive in the article's own markup, so unrecognised they print as
/// the last paragraphs of the story, where they look like the story ending in the middle.
/// </summary>
public static class PaywallNotice
{
    private static readonly string[] Phrases =
    [
        "trouble retrieving the article content",
        "enable javascript in your browser",
        "verify access",
        "exit and log into your times account", // not copy: NYT's own wording, matched against its page
        "already a subscriber",
        "want all of the times",
    ];

    public static bool IsNotice(string text) =>
        Phrases.Any(phrase => text.Contains(phrase, StringComparison.OrdinalIgnoreCase));
}
