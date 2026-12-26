using Codex.Domain.Design;

namespace Codex.Domain.Music;

/// <summary>How Score asked TIDAL's own app for a song.</summary>
public enum TidalAppRequest
{
    /// <summary>The song's link, handed to TIDAL's media session.</summary>
    Link,

    /// <summary>The song's name, handed to TIDAL's media session the way a voice request is.</summary>
    Search,

    /// <summary>The song's link opened on the screen, with Score brought back over it.</summary>
    InFront,
}

/// <summary>What one request came to.</summary>
public enum TidalAppOutcome
{
    /// <summary>Nothing played.</summary>
    Ignored,

    /// <summary>TIDAL played, but something else.</summary>
    WrongSong,

    /// <summary>The song started and didn't get past a preview's length.</summary>
    CutShort,

    /// <summary>The song played on past a preview's length.</summary>
    Whole,
}

/// <summary>What TIDAL's media session says right now.</summary>
public sealed record TidalAppReading(string? Title, bool Playing, double PositionSeconds, double? LengthSeconds);

/// <summary>
/// Watches TIDAL's own app after one request for one song. The song has started once its title is playing and the position
/// has moved, and it is the whole song once it has played for longer than a preview lasts. Pure: the caller hands in each
/// reading and the time.
/// </summary>
public sealed class TidalAppWatch(string wanted, DateTimeOffset askedAt)
{
    /// <summary>How long TIDAL has to start the song. Not evidenced on a device.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    /// <summary>Longer than the half minute a preview lasts.</summary>
    public static readonly TimeSpan PastAPreview = TimeSpan.FromSeconds(35);

    // Time over PastAPreview for a song that buffers on the way.
    private static readonly TimeSpan Slack = TimeSpan.FromSeconds(20);

    private const double MovedSeconds = 0.5;

    public DateTimeOffset? StartedAt { get; private set; }

    /// <summary>Where in the song it was first heard.</summary>
    public double StartedFrom { get; private set; }

    public double? Length { get; private set; }

    /// <summary>How long TIDAL took to start, or null while it hasn't.</summary>
    public TimeSpan? Took => StartedAt - askedAt;

    /// <summary>The outcome, or null while there is more to see.</summary>
    public TidalAppOutcome? Observe(TidalAppReading? reading, DateTimeOffset now)
    {
        var rightSong = reading is not null && IsTheSong(wanted, reading.Title);
        if (StartedAt is not { } started)
        {
            if (rightSong && reading!.Playing && reading.PositionSeconds >= MovedSeconds)
            {
                StartedAt = now;
                StartedFrom = reading.PositionSeconds;
                Length = reading.LengthSeconds;
                return null;
            }

            return now - askedAt < Patience ? null
                : reading is { Playing: true } && !rightSong ? TidalAppOutcome.WrongSong
                : TidalAppOutcome.Ignored;
        }

        Length = rightSong ? reading!.LengthSeconds ?? Length : Length;
        if (!rightSong)
        {
            // A session can say nothing for a moment while it changes; another title is another song.
            return reading?.Title is null && now - started < PastAPreview + Slack ? null : TidalAppOutcome.CutShort;
        }

        if (reading!.Playing && now - started >= PastAPreview && reading.PositionSeconds >= PastAPreview.TotalSeconds)
        {
            return TidalAppOutcome.Whole;
        }

        return now - started >= PastAPreview + Slack ? TidalAppOutcome.CutShort : null;
    }

    /// <summary>Whether a title TIDAL shows is the one asked for, ignoring case, accents and an added "(feat. …)".</summary>
    public static bool IsTheSong(string wanted, string? shown)
    {
        var asked = FilterMatch.Fold(wanted.Trim());
        var playing = FilterMatch.Fold((shown ?? string.Empty).Trim());
        return asked.Length > 0 && playing.Length > 0
            && (asked == playing || Extends(asked, playing) || Extends(playing, asked));
    }

    private static bool Extends(string whole, string start) =>
        whole.StartsWith(start + " (", StringComparison.Ordinal) || whole.StartsWith(start + " - ", StringComparison.Ordinal);
}

/// <summary>One finished request. <see cref="Covered"/> is whether something came up over Score while it ran.</summary>
public sealed record TidalAppAttempt(
    TidalAppRequest Request,
    TidalAppOutcome Outcome,
    bool Covered,
    TimeSpan? Took = null,
    double StartedFrom = 0,
    double? Length = null,
    bool CameBack = true)
{
    /// <summary>What Score is hoping for: the whole song, with TIDAL never seen.</summary>
    public bool IsOutOfSight => Request != TidalAppRequest.InFront && Outcome == TidalAppOutcome.Whole && !Covered;
}

/// <summary>Whether Score can reach TIDAL's app at all.</summary>
public enum TidalAppReach
{
    /// <summary>TIDAL let Score connect to it.</summary>
    Direct,

    /// <summary>Through notification access, over the session TIDAL has open.</summary>
    Session,

    NotInstalled,

    /// <summary>The phone's rules have it suspended.</summary>
    Suspended,

    /// <summary>TIDAL turned Score away and Score has no notification access.</summary>
    NoAccess,

    /// <summary>Score has access, and TIDAL has no session open.</summary>
    NothingOpen,
}

/// <summary>The test's words on the screen and its log lines, which never name the song.</summary>
public static class TidalAppTest
{
    private const string TrackPrefix = "tidal:"; // not copy: the prefix of a TIDAL track's id in Score

    /// <summary>The song to test with: the last TIDAL one saved that can play and is well over a preview's length.</summary>
    public static Track? Choose(IReadOnlyList<Track> saved) => saved.LastOrDefault(track =>
        track.IsPlayable && track.Id.StartsWith(TrackPrefix, StringComparison.Ordinal)
        && !string.IsNullOrWhiteSpace(track.Title) && track.Duration >= TidalAppWatch.PastAPreview * 2);

    /// <summary>The song's own page on TIDAL, which TIDAL's app opens.</summary>
    public static string Link(Track track) => "https://tidal.com/track/" + track.Id[TrackPrefix.Length..];

    public static bool IsReached(TidalAppReach reach) => reach is TidalAppReach.Direct or TidalAppReach.Session;

    /// <summary>Why the test can't go on, or null when it can.</summary>
    public static string? Problem(TidalAppReach reach) => reach switch
    {
        TidalAppReach.NotInstalled => "TIDAL’s app isn’t on this phone. Install it, sign in, then run the test again.",
        TidalAppReach.Suspended => "TIDAL’s app is blocked on this phone. Approve it in Flyleaf, then run the test again.",
        TidalAppReach.NoAccess =>
            "TIDAL didn’t let Score connect to it directly. Turn on notification access for Score, then run the test again.",
        TidalAppReach.NothingOpen =>
            "TIDAL has nothing open for Score to control. Play any song in TIDAL, pause it, then run the test again.",
        _ => null,
    };

    /// <summary>What one request came to, as a sentence.</summary>
    public static string Words(TidalAppAttempt attempt)
    {
        var asked = attempt.Request switch
        {
            TidalAppRequest.Link => "Asked for by its link",
            TidalAppRequest.Search => "Asked for by its name",
            _ => "Opened in TIDAL",
        };
        var came = attempt.Outcome switch
        {
            TidalAppOutcome.Whole => "the song played on past a preview’s length",
            TidalAppOutcome.CutShort => "the song started but stopped early",
            TidalAppOutcome.WrongSong => "TIDAL played a different song",
            _ => "TIDAL played nothing",
        };
        var seen = attempt.Request == TidalAppRequest.InFront
            ? attempt.CameBack ? "Score came back by itself." : "Score didn’t come back by itself."
            : attempt.Covered ? "Something came up over Score." : "Nothing came up over Score.";
        return $"{asked}, {came}. {seen}";
    }

    /// <summary>What it all means for playing TIDAL behind Score.</summary>
    public static string Verdict(IReadOnlyList<TidalAppAttempt> attempts) =>
        attempts.Any(attempt => attempt.IsOutOfSight)
            ? "It works. Score can play TIDAL songs with TIDAL out of sight."
            : attempts.Any(attempt => attempt.Outcome == TidalAppOutcome.Whole)
                ? "TIDAL plays the song for Score, but doesn’t stay out of sight."
                : attempts.Any(attempt => attempt.Request == TidalAppRequest.InFront)
                    ? "TIDAL didn’t play the song for Score, even when opened."
                    : "TIDAL didn’t play the song from behind Score. You can still test it by opening TIDAL.";

    public static string ReachLine(TidalAppReach reach, bool takesLinks, bool takesSearches, bool seeks) =>
        "TIDAL APP " + reach switch
        {
            TidalAppReach.Direct => "reached directly", // not copy: a log line
            TidalAppReach.Session => "reached by its session", // not copy: a log line
            TidalAppReach.NotInstalled => "not installed", // not copy: a log line
            TidalAppReach.Suspended => "suspended", // not copy: a log line
            TidalAppReach.NoAccess => "not reached: no notification access", // not copy: a log line
            _ => "not reached: no session open", // not copy: a log line
        }
        + (IsReached(reach) ? $" (links {Yes(takesLinks)}, searches {Yes(takesSearches)}, seeking {Yes(seeks)})" : string.Empty);

    public static string AttemptLine(TidalAppAttempt attempt) =>
        $"TIDAL APP {attempt.Request switch
        {
            TidalAppRequest.Link => "link", // not copy: a log word
            TidalAppRequest.Search => "search", // not copy: a log word
            _ => "in front", // not copy: a log word
        }}: {attempt.Outcome switch
        {
            TidalAppOutcome.Whole => "whole", // not copy: a log word
            TidalAppOutcome.CutShort => "cut short", // not copy: a log word
            TidalAppOutcome.WrongSong => "another song", // not copy: a log word
            _ => "ignored", // not copy: a log word
        }}"
        + (attempt.Took is { } took
            ? $", started after {(int)took.TotalSeconds} s at {(int)attempt.StartedFrom} s of "
              + (attempt.Length is { } length ? $"{(int)length} s" : "an unknown length")
            : string.Empty)
        + (attempt.Request == TidalAppRequest.InFront
            ? $", came back {Yes(attempt.CameBack)}"
            : $", covered {Yes(attempt.Covered)}");

    private static string Yes(bool value) => value ? "yes" : "no";
}
