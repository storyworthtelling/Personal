namespace Codex.Domain.Books;

public readonly record struct Spot(double X, double Y);

/// <summary>An open book, or one page of it, found in a photo.</summary>
/// <param name="Sideways">Set when its lines run up or down the photo, the phone having been turned to fill the frame.</param>
/// <param name="Pages">Its pages, left to right or top to bottom as the photo has them.</param>
public sealed record FoundSpread(bool Sideways, IReadOnlyList<PageShape> Pages);

/// <summary>
/// Finds the pages of an open book in a photo. The paper is the biggest bright thing in it. The spine is the widest band
/// near the middle with no print in it, and the fold is the darkest line there. The darkest line of all won't do: a column of
/// small print beside the spine is darker than the fold.
/// </summary>
public static class SpreadFinder
{
    // Shrunk to about this many dots on its long side, a photo still tells print from paper and takes a moment to look at.
    private const int LongSide = 1000;

    private const double LeastPaper = 0.12;
    private const double InkUnderPaper = 0.88;
    private const int PrintReach = 5;

    // Where along an open book its spine can be, and how far it can lean.
    private const double SpineFrom = 0.33;
    private const double SpineTo = 0.67;
    private const double MostLean = 0.08;
    private const double LeanStep = 0.01;

    // The share of a line's length that is ink: next to none down the white by the spine, nearly all down the fold. The
    // light comes from one side, so the fold's shadow is wider than the fold.
    private const double White = 0.03;
    private const double FoldInk = 0.8;
    private const int FoldWidth = 14;

    /// <param name="two">Whether both pages are wanted, or only one.</param>
    /// <returns>Null when nothing in the photo looks like paper.</returns>
    public static FoundSpread? Find(GreyPhoto photo, bool two)
    {
        var shrink = (Math.Max(photo.Width, photo.Height) + LongSide - 1) / LongSide;
        var small = photo.Shrunk(shrink);
        var paperLevel = small.Reach(PrintReach, lightest: true);
        var plain = paperLevel.Reach(PrintReach * 2, lightest: false);
        if (PaperPatch.Largest(plain) is not { } paper || paper.Count < LeastPaper * small.Width * small.Height)
        {
            return null;
        }

        // Two pages side by side are wider than they are tall, and one page is taller than it is wide.
        var tall = paper.Bottom - paper.Top > paper.Right - paper.Left;
        var sideways = tall == two;
        if (!two)
        {
            return new FoundSpread(sideways, [Page(paper, null, sideways, shrink)]);
        }

        var fold = Spine(small, paperLevel, paper, down: !tall);
        return new FoundSpread(sideways, [Page(paper, fold with { PageIsPast = false }, sideways, shrink), Page(paper, fold with { PageIsPast = true }, sideways, shrink)]);
    }

    private static Fold Spine(GreyPhoto small, GreyPhoto paperLevel, PaperPatch paper, bool down)
    {
        var (start, end) = down ? (paper.Left, paper.Right) : (paper.Top, paper.Bottom);
        var (head, foot) = down ? (paper.Top, paper.Bottom) : (paper.Left, paper.Right);
        // The page's own edge and what lies past it would count as ink.
        var from = head + (foot - head) / 8;
        var to = foot - (foot - head) / 8;
        var halfway = (from + to) / 2.0;
        var first = start + (int)((end - start) * SpineFrom);
        var last = start + (int)((end - start) * SpineTo);
        // The dots along a line at this place and lean, as the photo has them and as they are against their paper.
        IEnumerable<(byte Dot, byte Paper)> Along(double place, double lean)
        {
            for (var along = from; along < to; along++)
            {
                var at = (int)Math.Round(place + lean * (along - halfway));
                var (x, y) = down ? (at, along) : (along, at);
                if (x >= 0 && y >= 0 && x < small.Width && y < small.Height)
                {
                    yield return (small[x, y], paperLevel[x, y]);
                }
            }
        }

        var band = (Width: 0.0, From: first, To: last, Lean: 0.0);
        foreach (var lean in Leans(0, MostLean, LeanStep))
        {
            var ink = Enumerable.Range(first, last - first + 1)
                .Select(place => Along(place, lean).Count(item => item.Dot < item.Paper * InkUnderPaper) / (double)(to - from)).ToList();
            for (var i = 0; i < ink.Count; i++)
            {
                if (ink[i] >= White)
                {
                    continue;
                }
                // The fold and its shadow lie down the middle of the band, and don't end it.
                var (until, folded) = (i, false);
                for (var at = i; at < ink.Count && at - until <= FoldWidth; at++)
                {
                    folded |= ink[at] > FoldInk;
                    if (ink[at] < White && (folded || at == until + 1 || at == i))
                    {
                        (until, folded) = (at, false);
                    }
                }
                // Of two leans that find the same band, the straighter one.
                var width = until - i + 1 - Math.Abs(lean) * 10;
                if (width > band.Width)
                {
                    band = (width, first + i, first + until, lean);
                }
                i = until;
            }
        }

        // The fold is the band's darkest line from top to bottom, and stays inside it all the way.
        var fold = Leans(band.Lean, LeanStep * 2, LeanStep / 4)
            .SelectMany(lean => Enumerable.Range(band.From, band.To - band.From + 1).Select(place => (Place: place, Lean: lean)))
            .Where(line => Math.Abs(line.Lean - band.Lean) * (to - from) / 2 is var strays && line.Place - strays >= band.From && line.Place + strays <= band.To)
            .MinBy(line => Along(line.Place, line.Lean).Average(item => (double)item.Dot));
        return new Fold(fold.Place + 0.5, fold.Lean, halfway, false);
    }

    private static IEnumerable<double> Leans(double about, double most, double step) =>
        Enumerable.Range(0, (int)Math.Round(2 * most / step) + 1).Select(i => about - most + i * step);

    private static PageShape Page(PaperPatch paper, Fold? fold, bool sideways, int shrink)
    {
        var part = fold is { } spine
            ? paper.Where((x, y) => (sideways ? y > spine.Place(x) : x > spine.Place(y)) == spine.PageIsPast) : paper;
        var (near, far) = part.Edges(sideways);
        var (from, to) = sideways ? (part.Top, part.Bottom) : (part.Left, part.Right);
        return new PageShape(sideways, from * shrink, (to + 1) * shrink,
            near.Select(side => side * shrink).ToList(), far.Select(side => (side + 1) * shrink).ToList(),
            fold is { } line ? line with { At = line.At * shrink, Halfway = line.Halfway * shrink } : null);
    }
}
