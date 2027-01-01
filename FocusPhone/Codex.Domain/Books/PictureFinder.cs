namespace Codex.Domain.Books;

/// <summary>
/// Finds the drawings, maps and photographs on a page: a patch of ink, big enough to matter, with hardly any words the
/// phone could read in it. Handwriting in a margin is too narrow to be taken for one.
/// </summary>
public static class PictureFinder
{
    private const int CellsAcross = 100;
    private const double Inked = 0.82;
    private const double LeastWidth = 0.2;
    private const double LeastHeight = 0.07;
    private const double LeastFilled = 0.22;

    // A map or a diagram drawn in lines is mostly paper, so it has to be bigger to count.
    private const double DrawnWidth = 0.3;
    private const double DrawnHeight = 0.12;
    private const double DrawnFilled = 0.05;
    private const double MostWords = 0.3;
    private const int WordsBesideAMap = 30;
    private const double Edge = 0.02;
    private const double HandReach = 0.035;
    private const double LargestHand = 0.12;

    /// <summary>The page with its pictures found, and the words lettered on them left to the pictures.</summary>
    /// <param name="photo">The flat page before its light was evened, which would wash out the middle of a dark picture.</param>
    public static ReadPage With(ReadPage page, GreyPhoto photo)
    {
        var pictures = Find(page, photo);
        bool Inside(ReadLine line) => pictures.Any(picture => line.Box.Left >= picture.Left && line.Box.Right <= picture.Right && line.Box.Top >= picture.Top && line.Box.Bottom <= picture.Bottom);
        // A map's coasts and its frame needn't touch. Pieces on a page with hardly a word besides are one picture.
        if (pictures.Count > 1 && page.Lines.Where(line => !Inside(line)).Sum(line => line.Words.Count) < WordsBesideAMap)
        {
            pictures = [pictures.Aggregate((all, next) => all.With(next))];
        }
        return pictures.Count == 0 ? page : page with { Pictures = pictures, Lines = page.Lines.Where(line => !Inside(line)).ToList() };
    }

    public static IReadOnlyList<Box> Find(ReadPage page, GreyPhoto photo)
    {
        var size = Math.Max(4, photo.Width / CellsAcross);
        var (across, down) = (photo.Width / size, photo.Height / size);
        if (across < 10 || down < 10)
        {
            return [];
        }

        var light = Lightness(photo, size, across, down);
        var paper = PaperOf(light);
        var inked = new bool[across, down];
        for (var x = 0; x < across; x++)
        {
            for (var y = 0; y < down; y++)
            {
                inked[x, y] = light[x, y] < paper[x, y] * Inked;
            }
        }
        // Print is ink too, and what the phone read is print.
        foreach (var line in page.Lines)
        {
            var room = line.Size * 0.35;
            for (var x = Math.Max(0, (int)((line.Box.Left - room) / size)); x <= Math.Min(across - 1, (int)((line.Box.Right + room) / size)); x++)
            {
                for (var y = Math.Max(0, (int)((line.Box.Top - room) / size)); y <= Math.Min(down - 1, (int)((line.Box.Bottom + room) / size)); y++)
                {
                    inked[x, y] = false;
                }
            }
        }

        var found = new List<Box>();
        var seen = new bool[across, down];
        for (var x = 0; x < across; x++)
        {
            for (var y = 0; y < down; y++)
            {
                if (inked[x, y] && !seen[x, y] && Patch(inked, seen, x, y) is var (left, top, right, bottom, cells)
                    && (right - left + 1.0) / across is var wide && (bottom - top + 1.0) / down is var tall
                    && cells / ((right - left + 1.0) * (bottom - top + 1)) is var filled
                    && ((wide >= LeastWidth && tall >= LeastHeight && filled >= LeastFilled) || (wide >= DrawnWidth && tall >= DrawnHeight && filled >= DrawnFilled)))
                {
                    found.Add(new Box(left * size, top * size, (right + 1) * size, (bottom + 1) * size));
                }
            }
        }
        return Merged(found).Where(box => !IsHand(box, photo)).Where(box => page.Lines.Sum(line => Shared(line.Box, box)) < box.Width * box.Height * MostWords)
            .OrderBy(box => box.Top).ToList();
    }

    // A thumb holding the page open comes in over its edge. No picture that small does.
    private static bool IsHand(Box box, GreyPhoto photo)
    {
        var (across, down) = (photo.Width * HandReach, photo.Height * HandReach);
        return (box.Left < across || box.Right > photo.Width - across || box.Top < down || box.Bottom > photo.Height - down)
            && box.Width * box.Height < photo.Width * photo.Height * LargestHand;
    }

    private static double Shared(Box one, Box other) =>
        Math.Max(0, Math.Min(one.Right, other.Right) - Math.Max(one.Left, other.Left)) * Math.Max(0, Math.Min(one.Bottom, other.Bottom) - Math.Max(one.Top, other.Top));

    private static List<Box> Merged(List<Box> boxes)
    {
        for (var i = 0; i < boxes.Count; i++)
        {
            for (var j = i + 1; j < boxes.Count; j++)
            {
                if (Shared(boxes[i], boxes[j]) > 0)
                {
                    boxes[i] = boxes[i].With(boxes[j]);
                    boxes.RemoveAt(j);
                    j = i;
                }
            }
        }
        return boxes;
    }

    private static double[,] Lightness(GreyPhoto photo, int size, int across, int down)
    {
        var light = new double[across, down];
        for (var x = 0; x < across; x++)
        {
            for (var y = 0; y < down; y++)
            {
                var sum = 0;
                for (var dy = 0; dy < size; dy++)
                {
                    for (var dx = 0; dx < size; dx++)
                    {
                        sum += photo[x * size + dx, y * size + dy];
                    }
                }
                light[x, y] = sum / (double)(size * size);
            }
        }
        return light;
    }

    // What bare paper looks like down each column and along each row: a page curls into shadow toward its spine, and the
    // lightest things in a column of a picture are its own margins above and below.
    private static double[,] PaperOf(double[,] light)
    {
        var (across, down) = (light.GetLength(0), light.GetLength(1));
        static double Light(IEnumerable<double> values)
        {
            var sorted = values.Order().ToList();
            return sorted[(int)(sorted.Count * 0.93)];
        }
        var columns = Enumerable.Range(0, across).Select(x => Light(Enumerable.Range(0, down).Select(y => light[x, y]))).ToList();
        var rows = Enumerable.Range(0, down).Select(y => Light(Enumerable.Range(0, across).Select(x => light[x, y]))).ToList();
        var whole = Light(columns);
        // Only so much is shade: a picture that fills the page is still darker than any paper.
        var paper = new double[across, down];
        for (var x = 0; x < across; x++)
        {
            for (var y = 0; y < down; y++)
            {
                paper[x, y] = Math.Max(whole * 0.8, Math.Min(columns[x], rows[y]));
            }
        }
        return paper;
    }

    // Everything joined to this cell, across gaps of one.
    private static (int Left, int Top, int Right, int Bottom, int Cells) Patch(bool[,] inked, bool[,] seen, int x, int y)
    {
        var (across, down) = (inked.GetLength(0), inked.GetLength(1));
        var (left, top, right, bottom, cells) = (x, y, x, y, 0);
        var edge = (int)Math.Ceiling(across * Edge);
        var waiting = new Stack<(int X, int Y)>([(x, y)]);
        seen[x, y] = true;
        while (waiting.TryPop(out var at))
        {
            cells++;
            // The paper's own edge is no part of a picture, though a picture may run up to it.
            if (at.X >= edge && at.X < across - edge)
            {
                (left, right) = (Math.Min(left, at.X), Math.Max(right, at.X));
            }
            (top, bottom) = (Math.Min(top, at.Y), Math.Max(bottom, at.Y));
            for (var dx = -2; dx <= 2; dx++)
            {
                for (var dy = -2; dy <= 2; dy++)
                {
                    var (nx, ny) = (at.X + dx, at.Y + dy);
                    if (nx >= 0 && ny >= 0 && nx < across && ny < down && inked[nx, ny] && !seen[nx, ny])
                    {
                        seen[nx, ny] = true;
                        waiting.Push((nx, ny));
                    }
                }
            }
        }
        return (left, top, right, bottom, cells);
    }
}
