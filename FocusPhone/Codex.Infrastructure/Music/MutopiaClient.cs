using System.Net;
using System.Text.RegularExpressions;
using Codex.Domain.Charts;

namespace Codex.Infrastructure.Music;

/// <summary>What came of looking for a published score.</summary>
/// <param name="Asked">Whether Mutopia answered: with none found, "it hasn't got one" is only true if it did.</param>
/// <param name="Searches">How many searches it took, and <paramref name="Seen"/> how many scores they listed.</param>
public sealed record ScoreLook(bool Asked, PublishedScore? Score, byte[]? Pdf, int Searches, int Seen);

/// <summary>
/// Mutopia's typeset scores, public domain or openly licensed (the owner's approved board 14, Dec 2026). It has no API, so
/// its search page is read; the choosing is <see cref="WorkName.Best"/>'s. Only its own PDFs are ever fetched.
/// </summary>
public sealed partial class MutopiaClient(HttpClient http)
{
    private const string Host = "www.mutopiaproject.org";
    private const string Results = "result-table";
    private const string NoneFound = "no matches were found";
    private const int PageSize = 10;
    private const int MostPages = 3;
    private const int LongestPdf = 30 * 1024 * 1024;

    public async Task<ScoreLook> FindAsync(WorkName work, CancellationToken cancellationToken)
    {
        var (searches, seen) = (0, new List<PublishedScore>());
        try
        {
            foreach (var search in work.Searches)
            {
                searches++;
                for (var page = 0; page < MostPages; page++)
                {
                    var html = await http.GetStringAsync(Address(search, page * PageSize), cancellationToken);
                    if (!html.Contains(NoneFound, StringComparison.Ordinal) && !html.Contains(Results, StringComparison.OrdinalIgnoreCase))
                    {
                        return new ScoreLook(false, null, null, searches, seen.Count);
                    }
                    seen.AddRange(Read(html));
                    if (!html.Contains("Next 10", StringComparison.Ordinal))
                    {
                        break;
                    }
                }

                if (work.Best(seen) is { } score)
                {
                    var pdf = await FetchAsync(score.Pdf, cancellationToken);
                    return new ScoreLook(pdf is not null, pdf is null ? null : score, pdf, searches, seen.Count);
                }
            }
            return new ScoreLook(true, null, null, searches, seen.Count);
        }
        catch (Exception e) when (e is HttpRequestException or IOException || (e is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return new ScoreLook(false, null, null, searches, seen.Count);
        }
    }

    private static string Address(ScoreSearch search, int from) =>
        $"https://{Host}/cgibin/make-table.cgi?Composer={Uri.EscapeDataString(search.Composer ?? string.Empty)}&searchingfor={Uri.EscapeDataString(search.Words)}&startat={from}";

    /// <summary>The scores a page of results lists, but for those with no single set of pages.</summary>
    internal static IReadOnlyList<PublishedScore> Read(string html)
    {
        var scores = new List<PublishedScore>();
        foreach (Match entry in Entries().Matches(html))
        {
            var cells = Cells().Matches(entry.Value).Select(cell => WebUtility.HtmlDecode(Tags().Replace(cell.Groups[1].Value, " ")).Trim()).ToList();
            var by = cells.FindIndex(cell => cell.StartsWith("by ", StringComparison.Ordinal));
            var instruments = cells.FirstOrDefault(cell => cell.StartsWith("for ", StringComparison.Ordinal));
            if (by < 1 || by + 1 >= cells.Count || instruments is null
                || !Uri.TryCreate(WebUtility.HtmlDecode(Pdfs().Match(entry.Value).Groups[1].Value), UriKind.Absolute, out var pdf) || !IsMutopias(pdf))
            {
                continue;
            }

            var arranged = cells.Any(cell => cell.StartsWith("Arr:", StringComparison.Ordinal) && !cell.EndsWith("n/a", StringComparison.Ordinal))
                || instruments.Contains("transcribed", StringComparison.OrdinalIgnoreCase);
            scores.Add(new PublishedScore(cells[by - 1], Dates().Replace(cells[by][3..], string.Empty).Trim(), cells[by + 1], instruments[4..].Trim(), arranged, pdf));
        }
        return scores;
    }

    private async Task<byte[]?> FetchAsync(Uri address, CancellationToken cancellationToken)
    {
        using var answer = await http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        answer.EnsureSuccessStatusCode();
        if (answer.Content.Headers.ContentLength > LongestPdf || (answer.RequestMessage?.RequestUri is { } from && !IsMutopias(from)))
        {
            return null;
        }

        using var held = new MemoryStream();
        await using var body = await answer.Content.ReadAsStreamAsync(cancellationToken);
        var part = new byte[81920];
        int read;
        while ((read = await body.ReadAsync(part, cancellationToken)) > 0)
        {
            held.Write(part, 0, read);
            if (held.Length > LongestPdf)
            {
                return null;
            }
        }
        var pdf = held.ToArray();
        return pdf.AsSpan().StartsWith("%PDF"u8) ? pdf : null;
    }

    private static bool IsMutopias(Uri address) => address.Scheme == Uri.UriSchemeHttps && address.Host == Host;

    [GeneratedRegex(@"<table class=""[^""]*result-table[^""]*"">.*?</table>", RegexOptions.Singleline)]
    private static partial Regex Entries();

    [GeneratedRegex("<td[^>]*>(.*?)</td>", RegexOptions.Singleline)]
    private static partial Regex Cells();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"href=""([^""]+-a4\.pdf)""")]
    private static partial Regex Pdfs();

    [GeneratedRegex(@"\([^)]*\)\s*$")]
    private static partial Regex Dates();
}
