using System.Text.RegularExpressions;
using Folio.Domain.Analysis;
using Folio.Domain.Report;

namespace Folio.Domain.Markup;

/// <summary>
/// The same point printed once (owner's ruling, Phase 2 release 1). Fourteen independent passes read one
/// book, so several of them often notice one thing: a pacing note, a prose note and a reader's finding
/// about the same passage, or two plan items for one problem. Each used to print, and the page read as
/// several problems where there was one.
///
/// <para>Two notes are <b>the same point</b> when they share most of their content words
/// (<see cref="SamePoint"/>), with any passage they quote set aside, since two notes quoting one sentence
/// may say quite different things about it. On the manuscript a fold needs the same place too: marks whose
/// passages overlap, a chapter's own list. The kept note is the most severe (on a tie, the one found
/// first), and it carries the folded notes' keys (<see cref="Mark.AlsoKeys"/>) so a plan item drawing on
/// any of them still links here.</para>
///
/// <para>The rule leans toward keeping: two notes that differ are both printed, because a finding that
/// vanishes is worse than one said twice. Nothing is fuzzy about <i>where</i> a note goes, only about
/// whether two notes at one place say one thing.</para>
/// </summary>
public static partial class NoteFold
{
    // Words too common to tell two notes apart.
    private static readonly HashSet<string> Common = new(StringComparer.Ordinal)
    {
        "this", "that", "with", "from", "have", "been", "more", "than", "into", "there", "their", "they",
        "what", "when", "which", "where", "would", "could", "should", "about", "just", "also", "very",
        "here", "does", "these", "those", "then", "them", "being", "were", "will", "your", "only", "over",
        "some", "such", "each", "like", "make", "makes", "every", "never", "before", "after", "rather",
        "most", "much", "many", "other", "while", "because", "still", "even", "both", "same",
    };

    /// <summary>Whether two notes make one point: most of the shorter one's content words are in the other.</summary>
    public static bool SamePoint(string? one, string? other)
    {
        var a = Words(one);
        var b = Words(other);
        var shorter = Math.Min(a.Count, b.Count);
        if (shorter < 3)
        {
            return false;
        }

        var shared = a.Count(b.Contains);
        return shared >= 3 && shared * 5 >= shorter * 3;
    }

    /// <summary>Marks in reading order, each point on each place once.</summary>
    public static IReadOnlyList<Mark> Marks(IEnumerable<Mark> marks)
    {
        var kept = new List<Mark>();
        foreach (var mark in marks)
        {
            var at = kept.FindIndex(held => Overlap(held, mark) && SamePoint(held.Reason, mark.Reason));
            if (at < 0)
            {
                kept.Add(mark);
                continue;
            }

            var held = kept[at];
            var (keep, fold) = mark.Severity < held.Severity ? (mark, held) : (held, mark);
            kept[at] = keep with { AlsoKeys = Keys(keep.AlsoKeys, fold.FindingKey, fold.AlsoKeys) };
        }

        return kept;
    }

    /// <summary>One chapter's list, each point once, in the order given.</summary>
    public static IReadOnlyList<ChapterNote> Notes(IEnumerable<ChapterNote> notes)
    {
        var kept = new List<ChapterNote>();
        foreach (var note in notes)
        {
            var at = kept.FindIndex(held => SamePoint(held.Text, note.Text));
            if (at < 0)
            {
                kept.Add(note);
                continue;
            }

            var held = kept[at];
            var (keep, fold) = note.Severity < held.Severity ? (note, held) : (held, note);
            kept[at] = keep with { AlsoKeys = Keys(keep.AlsoKeys, fold.FindingKey, fold.AlsoKeys) };
        }

        return kept;
    }

    /// <summary>The whole-book notes with no place, each point once, the first finder's kept.</summary>
    public static IReadOnlyList<UnplacedNote> Unplaced(IEnumerable<UnplacedNote> notes)
    {
        var kept = new List<UnplacedNote>();
        foreach (var note in notes)
        {
            if (!kept.Any(held => SamePoint(held.Text, note.Text)))
            {
                kept.Add(note);
            }
        }

        return kept;
    }

    /// <summary>
    /// The revision plan, each problem once: two items fold when they draw on a finding in common, or say
    /// one thing about chapters that overlap (or both name none). The kept item is the higher priority (on a tie, the earlier), and draws on both.
    /// </summary>
    public static IReadOnlyList<RevisionItem> Plan(IEnumerable<RevisionItem> plan)
    {
        var kept = new List<RevisionItem>();
        foreach (var item in plan ?? [])
        {
            var at = kept.FindIndex(held =>
                (held.Draws ?? []).Intersect(item.Draws ?? []).Any()
                || (SamePlace(held.Chapter, item.Chapter)
                    && SamePoint(Join(held.Issue, held.SuggestedFix), Join(item.Issue, item.SuggestedFix))));
            if (at < 0)
            {
                kept.Add(item);
                continue;
            }

            var held = kept[at];
            var (keep, fold) = Rank(item) < Rank(held) ? (item, held) : (held, item);
            kept[at] = keep with { Draws = [.. (keep.Draws ?? []).Concat(fold.Draws ?? []).Distinct(StringComparer.Ordinal)] };
        }

        return kept;
    }

    private static bool SamePlace(string? one, string? other) =>
        (ChapterCitation.Span(one), ChapterCitation.Span(other)) switch
        {
            (null, null) => true,
            ({ } a, { } b) => a.From <= b.To && b.From <= a.To,
            _ => false,
        };

    private static int Rank(RevisionItem item) => (int)ChapterCitation.Tier(item.Priority);

    // Two places overlap when their runs share a character, or a point sits inside (or at) a run.
    private static bool Overlap(Mark one, Mark other) =>
        one.IsPoint || other.IsPoint
            ? one.StartOffset <= Math.Max(other.EndOffset, other.StartOffset) && other.StartOffset <= Math.Max(one.EndOffset, one.StartOffset)
            : one.StartOffset < other.EndOffset && other.StartOffset < one.EndOffset;

    private static IReadOnlyList<string> Keys(IReadOnlyList<string> held, string folded, IReadOnlyList<string> also) =>
        [.. held.Concat([folded]).Concat(also).Where(key => !string.IsNullOrEmpty(key)).Distinct(StringComparer.Ordinal)];

    private static string Join(string? one, string? other) => $"{one} {other}";

    private static HashSet<string> Words(string? text)
    {
        var unquoted = Quotation().Replace(text ?? string.Empty, " ");
        var words = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in Word().Matches(unquoted.ToLowerInvariant()))
        {
            var word = match.Value.Replace("'", string.Empty).Replace("’", string.Empty);
            if (word.Length < 4 || Common.Contains(word))
            {
                continue;
            }

            words.Add(Stem(word));
        }

        return words;
    }

    // A rough stem, enough that "drags" and "dragged", "dramatised" and "dramatise" meet.
    private static string Stem(string word)
    {
        foreach (var ending in new[] { "ing", "ed", "es", "s", "ly", "e" })
        {
            if (word.EndsWith(ending, StringComparison.Ordinal) && word.Length - ending.Length >= 4)
            {
                return Stem(word[..^ending.Length]);
            }
        }

        return word;
    }

    [GeneratedRegex("[“\"][^”\"]*[”\"]")]
    private static partial Regex Quotation();

    [GeneratedRegex(@"[a-z][a-z'’]*")]
    private static partial Regex Word();
}
