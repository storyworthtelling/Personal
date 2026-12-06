using System.Text.RegularExpressions;

namespace Watch.Domain.Wave.Logs;

/// <summary>
/// What a phone refuses to write of the wrist's log, whatever the wrist promised (P14 C4; shared since the release D fix round,
/// part 2, so Score's intake for Wave and Constitution's for Beat drop the same shapes): an address, a host (a bare one too:
/// lowercase labels ending in a known top-level domain, or three labels or more; a stack frame's package always runs on into a
/// class, so it isn't one), a bearer word, a Google token's prefix, or a run long enough to be a Drive id.
/// </summary>
public static partial class WristLogShapes
{
    public static bool CarriesPayload(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Contains("://", StringComparison.Ordinal)
            || text.Contains("www.", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Bearer", StringComparison.OrdinalIgnoreCase)
            || text.Contains("ya29.", StringComparison.Ordinal)
            || Host().IsMatch(text)
            || LongRun().Matches(text).Any(run => run.Value.Any(char.IsAsciiDigit));
    }

    // A bare host: lowercase labels joined by dots, not running on into another word or dot-and-word (so java.io.IOException and
    // androidx.media3.exoplayer.ExoPlayerImpl stay frames), ending in a known top-level domain or three labels or more long.
    [GeneratedRegex(@"(?<![\w.-])(?:[a-z0-9](?:[a-z0-9-]*[a-z0-9])?\.)+(?:com|net|org|io|dev|app|co|uk|us|me|fm|tv|info|biz|edu|gov|cloud|ai|example)(?![\w-])(?!\.[\w-])|(?<![\w.-])[a-z0-9](?:[a-z0-9-]*[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]*[a-z0-9])?){2,}(?![\w-])(?!\.[\w-])")]
    private static partial Regex Host();

    // A run of 25 or more id characters: a Drive id is 28 to 44 of them.
    [GeneratedRegex("[A-Za-z0-9_-]{25,}")]
    private static partial Regex LongRun();
}
