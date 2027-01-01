using System.Globalization;

namespace Codex.Domain.Books;

/// <summary>
/// A page just scanned and waiting to be read. Its file's name says all of this, so pages are read in their order and put
/// where they were meant to go even after Android has closed Plate.
/// </summary>
/// <param name="Id">The page's name from now on.</param>
/// <param name="Over">The page it was scanned to replace.</param>
/// <param name="Before">The page it goes before when its own number doesn't say, having been scanned to fill a gap.</param>
public sealed record PageScan(string Id, string? Over = null, string? Before = null)
{
    public const string Ending = ".shot.jpg"; // not copy: a file ending

    private const string OverWord = "over-"; // not copy: part of a file name
    private const string BeforeWord = "before-"; // not copy: part of a file name

    public string FileName => string.Concat(Id, Over is null ? "" : $".{OverWord}{Over}", Before is null ? "" : $".{BeforeWord}{Before}", Ending);

    /// <summary>One run of the scanner, in the order its pages were taken. Only the first can replace a page.</summary>
    public static IReadOnlyList<PageScan> Run(DateTime now, int count, string? over = null, string? before = null) =>
        [.. Enumerable.Range(0, count).Select(at => new PageScan(
            string.Create(CultureInfo.InvariantCulture, $"{now:yyyyMMddHHmmssfff}-{at:000}"), at == 0 ? over : null, before))];

    public static PageScan Read(string fileName)
    {
        var parts = (fileName.EndsWith(Ending, StringComparison.Ordinal) ? fileName[..^Ending.Length] : fileName).Split('.');
        string? After(string word) => parts.Skip(1).FirstOrDefault(part => part.StartsWith(word, StringComparison.Ordinal))?[word.Length..];
        return new PageScan(parts[0], After(OverWord), After(BeforeWord));
    }
}
