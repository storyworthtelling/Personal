namespace Codex.Domain.Books;

/// <summary>What the printed page numbers say about the pages taken so far.</summary>
/// <param name="Numbers">Each page's printed number, worked out from its neighbors where its own can't be read.</param>
/// <param name="Missing">Numbers nobody photographed.</param>
/// <param name="Repeated">Pages, by their place in the run, that were photographed already.</param>
public sealed record PageCount(IReadOnlyList<int?> Numbers, IReadOnlyList<int> Missing, IReadOnlyList<int> Repeated);

/// <summary>
/// Reads the run of printed page numbers. One number alone proves nothing, since a year or a verse can stand at the edge of
/// a page; it counts once a page nearby agrees with it.
/// </summary>
public static class PageNumbers
{
    private const int Near = 4;

    // More than this many numbers skipped at once is a plate section or a misread number, not leaves turned together.
    private const int MostMissing = 24;

    /// <param name="seen">For each page in the order taken, the numbers standing where a page number might.</param>
    public static PageCount Of(IReadOnlyList<IReadOnlyList<int>> seen)
    {
        var numbers = new int?[seen.Count];
        for (var i = 0; i < seen.Count; i++)
        {
            foreach (var number in seen[i])
            {
                if (Agrees(seen, i, number))
                {
                    numbers[i] = number;
                    break;
                }
            }
        }

        // The same page taken twice running, which would otherwise pass for the one missing between them.
        for (var i = 0; i < numbers.Length; i++)
        {
            if (numbers[i] is null)
            {
                numbers[i] = i + 1 < numbers.Length && numbers[i + 1] is { } next && seen[i].Contains(next) ? next
                    : i > 0 && numbers[i - 1] is { } last && seen[i].Contains(last) ? last : null;
            }
        }

        FillBetween(numbers);

        var missing = new List<int>();
        var repeated = new List<int>();
        var taken = new HashSet<int>();
        int? highest = null;
        for (var i = 0; i < numbers.Length; i++)
        {
            if (numbers[i] is not { } number)
            {
                continue;
            }
            if (!taken.Add(number))
            {
                repeated.Add(i);
                continue;
            }
            if (highest is { } from && number > from + 1 && number - from - 1 <= MostMissing && numbers[i - 1] is not null)
            {
                missing.AddRange(Enumerable.Range(from + 1, number - from - 1));
            }
            highest = highest is null ? number : Math.Max(highest.Value, number);
        }
        missing.RemoveAll(taken.Contains);
        return new PageCount(numbers, missing, repeated);
    }

    private static bool Agrees(IReadOnlyList<IReadOnlyList<int>> seen, int at, int number)
    {
        for (var other = Math.Max(0, at - Near); other <= Math.Min(seen.Count - 1, at + Near); other++)
        {
            if (other != at && seen[other].Contains(number + other - at))
            {
                return true;
            }
        }
        return false;
    }

    // A page whose number can't be read takes it from its neighbors: from both when they agree, or carried on from one.
    private static void FillBetween(int?[] numbers)
    {
        for (var i = 0; i < numbers.Length; i++)
        {
            if (numbers[i] is not null)
            {
                continue;
            }
            var before = Array.FindLastIndex(numbers, i, i + 1, number => number is not null);
            var after = Array.FindIndex(numbers, i, number => number is not null);
            if (before >= 0 && (after < 0 || numbers[after] - numbers[before] == after - before))
            {
                numbers[i] = numbers[before] + i - before;
            }
            else if (before < 0 && after >= 0 && numbers[after] - (after - i) > 0)
            {
                numbers[i] = numbers[after] - (after - i);
            }
        }
    }
}
