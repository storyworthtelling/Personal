namespace Codex.Domain.Books;

/// <summary>A verse and the mark it was found at.</summary>
/// <param name="Mark">The mark, by its place among those given.</param>
public readonly record struct FoundVerse(int Mark, int Chapter, int Verse);

/// <summary>
/// Numbers one book's verses. The numbers are among the smallest print on the page and many are misread or lost, but what
/// must come next is always known, so everything that may be a number is laid beside the book's whole run of chapters and
/// verses, and the arrangement that explains most wins.
/// </summary>
public static class VerseRun
{
    private const double Missing = 1.6;
    private const double PagesNotTaken = 14;
    private const double HeadSaysSo = 3;
    private const double LandsNearItsHead = 0.3;
    private const int OnThePage = 40;
    private const double Beginning = 1;
    private const double OneFigureLost = 1.2;
    private const double OneFigureWrong = 2;
    private const double NotAChapter = 0.8;
    private const double FarFromItsHead = 6;
    private const double EachVerseAway = 0.03;
    private const int NearItsHead = 60;

    // Verses the older translations have and the newer leave out, their numbers and all.
    private static readonly HashSet<(string Book, int Chapter, int Verse)> LeftOut =
    [
        ("Matthew", 17, 21), ("Matthew", 18, 11), ("Matthew", 23, 14), ("Mark", 7, 16), ("Mark", 9, 44), ("Mark", 9, 46), ("Mark", 11, 26), ("Mark", 15, 28),
        ("Luke", 17, 36), ("Luke", 23, 17), ("John", 5, 4), ("Acts", 8, 37), ("Acts", 15, 34), ("Acts", 24, 7), ("Acts", 28, 29), ("Romans", 16, 24),
    ];

    private sealed record Step(int Mark, int Place, Step? Before);

    /// <summary>Every verse a book can have, in order, with whether its number may be nowhere in the text.</summary>
    public static IReadOnlyList<(int Chapter, int Verse, bool MayBeMissing)> Verses(int book)
    {
        var held = BibleCanon.Books[book];
        return held.Verses.SelectMany((count, i) => Enumerable.Range(1, count + 1).Select(verse =>
            (i + 1, verse, verse > count || (held.Verses.Count == 1 && verse == 1) || LeftOut.Contains((held.Name, i + 1, verse))))).ToList();
    }

    /// <param name="heads">For each mark, the place its page's head gives, or null.</param>
    public static List<FoundVerse> Of(int book, IReadOnlyList<VerseMark> marks, IReadOnlyList<BibleHead?> heads)
    {
        var verses = Verses(book);
        var places = verses.Select((verse, i) => (verse, i)).ToDictionary(item => (item.verse.Chapter, item.verse.Verse), item => item.i);
        var before = new double[verses.Count + 1];
        for (var i = 0; i < verses.Count; i++)
        {
            before[i + 1] = before[i] + (verses[i].MayBeMissing ? 0 : Missing);
        }

        // The least it can cost so far for the last verse found to be the one before each place; 0 is none found yet.
        var best = new double[verses.Count + 1];
        Array.Fill(best, double.PositiveInfinity, 1, verses.Count);
        var steps = new Step?[verses.Count + 1];
        var highest = verses.Max(verse => Math.Max(verse.Chapter, verse.Verse));
        var readings = marks.Select(mark => mark.Figures).Distinct().ToDictionary(figures => figures, figures => Enumerable.Range(0, highest + 1).Select(number => Reading(figures, number)).ToArray());
        for (var m = 0; m < marks.Count; m++)
        {
            var head = heads[m] is { Chapter: { } chapter } said && places.TryGetValue((chapter, said.Verse ?? 1), out var place) ? place : (int?)null;
            var (goingOn, goingOnFrom) = (double.PositiveInfinity, 0);
            var (leaping, leapingFrom) = (double.PositiveInfinity, 0);
            var none = best[0];
            var reads = readings[marks[m].Figures];
            var found = new List<(int Place, double Cost, int From)>();
            for (var at = 0; at < verses.Count; at++)
            {
                if (best[at] - before[at] < goingOn)
                {
                    (goingOn, goingOnFrom) = (best[at] - before[at], at);
                }
                if (best[at] < leaping)
                {
                    (leaping, leapingFrom) = (best[at], at);
                }
                if (Reading(marks[m], reads, verses[at].Chapter, verses[at].Verse) is not { } reading)
                {
                    continue;
                }
                var far = head is not { } near ? 0 : Math.Abs(at - near) is var away && away > NearItsHead ? FarFromItsHead : away * EachVerseAway;
                // A page's head can vouch for where the page begins, and not for a leap from one line of it to another.
                var vouched = head is { } top && Math.Abs(at - top) <= OnThePage && (steps[leapingFrom] is not { } last || heads[last.Mark] != heads[m]);
                var (on, leap) = (goingOn + before[at], leaping + (vouched ? HeadSaysSo + Math.Abs(at - head!.Value) * LandsNearItsHead : PagesNotTaken));
                var (cost, from) = on <= leap ? (on, goingOnFrom) : (leap, leapingFrom);
                // The first verse found may be any at all, since the pages may start anywhere.
                (cost, from) = none + Beginning < cost ? (none + Beginning, 0) : (cost, from);
                found.Add((at, cost + reading + far, from));
            }

            var taken = found.Select(item => (item.Place, item.Cost, Step: new Step(m, item.Place, steps[item.From]))).ToList();
            for (var at = 0; at < best.Length; at++)
            {
                best[at] += marks[m].Skipped;
            }
            foreach (var (at, cost, step) in taken.Where(item => item.Cost < best[item.Place + 1]))
            {
                (best[at + 1], steps[at + 1]) = (cost, step);
            }
        }

        var run = new List<FoundVerse>();
        for (var step = steps[Array.IndexOf(best, best.Min())]; step is not null; step = step.Before)
        {
            run.Add(new FoundVerse(step.Mark, verses[step.Place].Chapter, verses[step.Place].Verse));
        }
        run.Reverse();
        return run;
    }

    // What it costs to take a mark for this verse, or null when it can't be. A verse's number can measure as big as a chapter's.
    private static double? Reading(VerseMark mark, double?[] reads, int chapter, int verse) =>
        mark.IsChapter ? verse == 1 ? reads[chapter] : reads[verse] is 0 ? NotAChapter : null : reads[verse] + mark.Taken;

    private static double? Reading(string figures, int number)
    {
        var wanted = $"{number}";
        if (figures == wanted)
        {
            return 0;
        }
        return figures.Length == wanted.Length ? wanted.Length > 1 && wanted.Zip(figures, (one, other) => one == other).Count(same => !same) == 1 ? OneFigureWrong : null
            : figures.Length == wanted.Length - 1 && Holds(wanted, figures) ? OneFigureLost
            : figures.Length == wanted.Length + 1 && Holds(figures, wanted) ? OneFigureWrong
            : null;
    }

    // Whether a number is another with one figure gone.
    private static bool Holds(string longer, string shorter) => Enumerable.Range(0, longer.Length).Any(i => longer.Remove(i, 1) == shorter);
}
