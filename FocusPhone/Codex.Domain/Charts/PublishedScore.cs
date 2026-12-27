using System.Text.RegularExpressions;
using Codex.Domain.Music;

namespace Codex.Domain.Charts;

/// <summary>One typeset score Mutopia holds, as its own listing says it.</summary>
/// <param name="Opus">Its opus or catalog number as printed, "Op. 27, No. 2".</param>
/// <param name="Arranged">Whether it was written out for other instruments than the composer's.</param>
public sealed record PublishedScore(string Title, string Composer, string Opus, string Instruments, bool Arranged, Uri Pdf);

/// <summary>One question for Mutopia: a composer by its own code, and plain words that must all be there.</summary>
public sealed record ScoreSearch(string? Composer, string Words);

/// <summary>
/// A recording's title read as a published work's (the owner's approved board 14, Dec 2026): who wrote it, its opus or
/// catalog number, its form and number, its key and its movement. A score is offered only when it is plainly the one, since
/// a wrong score looks right on the page.
/// </summary>
public sealed partial class WorkName
{
    private const int LongestOrdinal = 10;

    private static readonly string[] Ordinals =
        ["first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth"];

    private readonly Reading reading;
    private readonly HashSet<string> players;

    private WorkName(string title, Composer? composer, Reading reading, HashSet<string> players)
    {
        (Title, Writer, this.reading, this.players) = (title, composer, reading, players);
    }

    private string Title { get; }

    private Composer? Writer { get; }

    /// <summary>The movement the recording is, from 1, or null when it doesn't say.</summary>
    public int? Movement => reading.Movement;

    /// <summary>Under the title: "Beethoven · first movement", or null when neither is known.</summary>
    public string? Line => (Writer?.Name, MovementWords(Movement)) switch
    {
        (null, null) => null,
        ({ } name, { } movement) => $"{name} · {movement}",
        var (name, movement) => name ?? movement,
    };

    /// <summary>"first movement", or null when there is none to say.</summary>
    public static string? MovementWords(int? movement) => movement is >= 1 and <= LongestOrdinal ? $"{Ordinals[movement.Value - 1]} movement" : null;

    /// <summary>IMSLP's own search for the whole work, for the person to pick an edition from.</summary>
    public string ImslpSearch
    {
        get
        {
            var work = MovementStarts().Split(Title)[0].Replace('“', '"').Replace('”', '"').Trim(' ', ':', '-', '–', '—', ',');
            var named = Writer is { } writer && !Composers.Folded(work).Contains(Composers.Folded(writer.Name), StringComparison.Ordinal) ? $"{writer.Name} {work}" : work;
            return "https://imslp.org/index.php?title=Special%3ASearch&search=" + Uri.EscapeDataString(named);
        }
    }

    /// <returns>The work, or null when the track doesn't read like one: no composer, no numbered title and not classical.</returns>
    public static WorkName? Of(Track track)
    {
        var reading = Reading.Of(track.Title, string.Empty);
        var classical = Classical().IsMatch(Composers.Folded(track.Genre));
        // One letter and a number, as "K. 331" is, could be anything until a composer is known.
        var likeAWork = classical || reading.Numbers.Any(number => number.Kind.Length > 1) || reading.FormNumber is not null;
        var composer = Composers.Named(track.Title, leads: true)
            ?? (likeAWork || reading.HasForm ? Composers.Named(track.Title, leads: false) : null)
            ?? Composers.Named(track.ArtistName, leads: false)
            ?? Composers.Named(track.AlbumArtist, leads: false)
            ?? (likeAWork ? Composers.Named(track.AlbumName, leads: false) : null);
        if (composer is null && !likeAWork)
        {
            return null;
        }

        var players = Reading.Of($"{track.Title} {track.AlbumName} {track.ArtistName}", string.Empty).Players;
        return new WorkName(track.Title, composer, reading.Without(composer), players);
    }

    /// <summary>What to ask Mutopia, the narrowest first. Its search never matches an accent, so only plain letters are sent.</summary>
    public IReadOnlyList<ScoreSearch> Searches
    {
        get
        {
            var words = reading.Named.Select(name => PlainRun(Title, name)).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
            if (Writer is not { } writer)
            {
                return words.Count >= 2 ? [new ScoreSearch(null, string.Join(' ', words))] : [];
            }
            if (writer.Code is not { } code)
            {
                return [];
            }

            var asked = new List<string>();
            foreach (var number in reading.Numbers)
            {
                if (number.Part is { } part)
                {
                    asked.Add($"{number.Number} {part}");
                }
                asked.Add($"{number.Number}");
            }
            if (words.Count > 0)
            {
                asked.Add(words.MaxBy(word => word.Length)!);
            }
            if (reading.FormStem is { } stem)
            {
                asked.Add(reading.FormNumber is { } at ? $"{stem} {at}" : stem);
            }
            asked.Add(string.Empty);
            return [.. asked.Distinct(StringComparer.Ordinal).Select(text => new ScoreSearch(code, text))];
        }
    }

    /// <returns>The score that is plainly this work, or null when none is or two fit as well as each other.</returns>
    public PublishedScore? Best(IEnumerable<PublishedScore> scores)
    {
        var fits = scores.DistinctBy(score => score.Pdf).Select(score => (Score: score, Read: Reading.Of(score.Title, score.Opus, score.Instruments)))
            .Where(one => Fits(one.Score, one.Read))
            .Select(one => (one.Score, one.Read, Rank: Rank(one.Read)))
            .OrderByDescending(one => one.Rank)
            .ToList();
        if (fits.Count == 0)
        {
            return null;
        }

        var top = fits.TakeWhile(one => one.Rank.CompareTo(fits[0].Rank) == 0).ToList();
        var same = top.All(one => one.Read.Tokens.SetEquals(top[0].Read.Tokens) && one.Read.Movement == top[0].Read.Movement);
        var oneComposer = Writer is not null || fits.Select(one => Composers.Folded(one.Score.Composer)).Distinct().Count() == 1;
        return same && oneComposer ? top[0].Score : null;
    }

    private bool Fits(PublishedScore score, Reading theirs)
    {
        if (Writer is { } writer && !writer.Wrote(score.Composer))
        {
            return false;
        }
        if (score.Arranged && !theirs.Players.Any(player => player != "piano" && players.Contains(player)))
        {
            return false;
        }
        if (Movement is { } mine && theirs.Movement is { } other && mine != other)
        {
            return false;
        }
        if (!Reading.KeysAgree(reading.Key, theirs.Key))
        {
            return false;
        }

        // A catalog number settles it, one way or the other.
        var numbered = false;
        foreach (var number in reading.Numbers)
        {
            var same = theirs.Numbers.Where(one => one.Kind == number.Kind).ToList();
            if (same.Count == 0)
            {
                continue;
            }
            if (!same.Any(one => one.Number == number.Number && PartsAgree(number.Part, one.Part, theirs)))
            {
                return false;
            }
            numbered = true;
        }
        if (numbered)
        {
            // One number can cover many pieces, so two that go by different names aren't the same one.
            return reading.Named.Count == 0 || theirs.Named.Count == 0 || reading.Named.Overlaps(theirs.Named) || reading.SharesForm(theirs);
        }

        if (reading.SharesForm(theirs))
        {
            if (reading.FormNumber is { } number && theirs.FormNumber is { } other2)
            {
                return number == other2 && theirs.TitlePlayers.IsSubsetOf(players)
                    && reading.TitlePlayers.All(player => theirs.Players.Contains(player));
            }
            if (reading.Key is not null && theirs.Key is not null)
            {
                return true;
            }
        }
        return Writer is null
            ? reading.Named.Count >= 2 && reading.Named.IsSubsetOf(theirs.Named)
            : (theirs.Named.Count > 0 && theirs.Named.IsSubsetOf(reading.Named)) || (reading.Named.Count > 0 && reading.Named.IsSubsetOf(theirs.Named));
    }

    // Of a set, only the one asked for: a score that doesn't say which it is may be any of them.
    private bool PartsAgree(int? mine, int? others, Reading theirs) =>
        mine is null || mine == others || (others is null && (theirs.FormNumber == mine || (reading.Key is not null && theirs.Key is not null)));

    // Written for the instruments heard, then the movement, the key and the words that agree, then the fewest it adds.
    private (int Players, int Movement, int Key, int Shared, int Added) Rank(Reading theirs) =>
    (
        theirs.Players.Contains("guitar") && !players.Contains("guitar") ? 0 : 1,
        Movement is not null && Movement == theirs.Movement ? 1 : 0,
        reading.Key is not null && theirs.Key is not null ? 1 : 0,
        theirs.Tokens.Count(reading.Tokens.Contains),
        -theirs.Named.Count(name => !reading.Named.Contains(name))
    );

    // The longest run of plain letters in the title's own spelling of a word.
    private static string? PlainRun(string title, string name) => Words().Matches(title)
        .Where(word => Reading.Canonical(Composers.Folded(word.Value)) == name)
        .SelectMany(word => PlainLetters().Matches(word.Value)).Select(run => run.Value).MaxBy(run => run.Length);

    [GeneratedRegex(@"\b(classical|classique|klassik|baroque|opera|chamber music|orchestral)\b")]
    private static partial Regex Classical();

    [GeneratedRegex(@"[:\-–—,(]\s*(?:(?:I|II|III|IV|V|VI|VII|VIII|IX|X)\.\s|(?:\d(?:st|nd|rd|th)|[Ff]irst|[Ss]econd|[Tt]hird|[Ff]ourth|[Ff]ifth) [Mm]ovement)")]
    private static partial Regex MovementStarts();

    [GeneratedRegex(@"[\p{L}\p{M}'’]+")]
    private static partial Regex Words();

    [GeneratedRegex("[A-Za-z]{4,}")]
    private static partial Regex PlainLetters();
}

/// <summary>The words of the page that offers a published score.</summary>
public static class PublishedWords
{
    /// <summary>Said wherever Mutopia couldn't be asked.</summary>
    public const string CouldNotAsk = "Score couldn’t reach Mutopia to look for one.";
    public const string RowDetail = "Score looks for a published score first";
    public const string OpenScore = "Open the score";
    public const string TheScore = "The score";
    public const string AllPages = "All pages";
    public const string Looking = "Looking for a published score";
    public const string Found = "There’s a published score of this.";
    public const string NotFound = "Mutopia hasn’t got a score of this.";
    public const string ImslpHint = "IMSLP’s library may have scanned editions. You pick one there.";
    public const string Opening = "Opening the score";
    public const string WontOpen = "This score couldn’t be opened.";
    public const string NoBrowser = "Nothing on this phone opens a web page.";
    public const string Opens = "How it opens";
    public const string Imslp = "Look on IMSLP";
    public const string Listen = "Listen and write it down instead";
    public const string FromFile = "Write it down from your file instead";
    public const string OnTheTablet = "The score is on the reMarkable";
    public const string TapAPage = "Tap a page to see it up close.";

    /// <summary>"Mutopia · typeset, free to use · piano", with the movement when it is only one of a whole work's.</summary>
    public static string From(PublishedScore score, WorkName work)
    {
        var instruments = score.Instruments.Split(':')[0].Trim().ToLowerInvariant();
        var movement = work.Movement is null ? WorkName.MovementWords(Reading.Of(score.Title, score.Opus).Movement) : null;
        return string.Join(" · ", new[] { "Mutopia", "typeset, free to use", instruments, movement }.Where(part => !string.IsNullOrEmpty(part)));
    }

    public static string PageOf(int page, int of) => $"Page {page} of {of}";

    public static string NotSent(string title) => $"The score of {title} didn’t reach the reMarkable.";

    /// <summary>The send's line in the log.</summary>
    public static string LogSent(long bytes) => $"SCORE sent to the reMarkable: {bytes / 1024} KB";

    /// <summary>The log's line: never the piece.</summary>
    public static string Log(bool asked, bool found, int searches, int seen, long bytes) =>
        $"SCORE LOOK {(!asked ? "couldn’t ask" : found ? $"found, {bytes / 1024} KB" : "none")}: {searches} searches, {seen} seen";
}
