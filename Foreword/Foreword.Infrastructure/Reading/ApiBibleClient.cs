using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Foreword.Domain.Health;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Reading;
using Microsoft.Extensions.Logging;
using Storyworthtelling.Voice.Health;

namespace Foreword.Infrastructure.Reading;

/// <summary>
/// The NLT's words from API.Bible (docs.api.bible): a chapter, a verse or a run of verses at a time, as its JSON content. A
/// passage is kept on the phone for under the thirty days its terms allow, so a morning tried twice asks once.
/// </summary>
public sealed partial class ApiBibleClient(
    HttpClient http, Func<string> key, string cachePath, Func<DateTimeOffset> now, ILogger<ApiBibleClient> logger, ICredentialHealthSink? health = null) : IScriptureText
{
    public const string CacheFileName = "bible-text.json"; // not copy: a file on the phone

    // not copy: the New Living Translation's id there
    private const string Translation = "d6e14a625393b4da-01";

    private const string Address = $"https://rest.api.bible/v1/bibles/{Translation}/";

    private const string Shape = "?content-type=json&include-notes=false&include-titles=false&include-chapter-numbers=false&include-verse-numbers=true"; // not copy: a query

    private static readonly TimeSpan KeepFor = TimeSpan.FromDays(28);

    // not copy: the books' codes, in the Bible's order
    private static readonly string[] Codes =
    [
        "GEN", "EXO", "LEV", "NUM", "DEU", "JOS", "JDG", "RUT", "1SA", "2SA", "1KI", "2KI", "1CH", "2CH", "EZR", "NEH", "EST", "JOB", "PSA", "PRO", "ECC", "SNG",
        "ISA", "JER", "LAM", "EZK", "DAN", "HOS", "JOL", "AMO", "OBA", "JON", "MIC", "NAM", "HAB", "ZEP", "HAG", "ZEC", "MAL",
        "MAT", "MRK", "LUK", "JHN", "ACT", "ROM", "1CO", "2CO", "GAL", "EPH", "PHP", "COL", "1TH", "2TH", "1TI", "2TI", "TIT", "PHM", "HEB", "JAS", "1PE", "2PE",
        "1JN", "2JN", "3JN", "JUD", "REV",
    ];

    private sealed record Kept(DateTimeOffset At, IReadOnlyList<ScriptureParagraph> Paragraphs, string Copyright);

    public async Task<ScriptureText> ReadAsync(BiblePassage passage, CancellationToken cancellationToken)
    {
        var paragraphs = new List<ScriptureParagraph>();
        var copyright = string.Empty;
        foreach (var span in passage.Spans)
        {
            var read = await ReadAsync(span, cancellationToken);
            if (read.Problem != ScriptureProblem.None)
            {
                return read;
            }

            paragraphs.AddRange(read.Paragraphs);
            copyright = read.Copyright;
        }

        return new ScriptureText(ScriptureProblem.None, paragraphs, copyright);
    }

    /// <summary>The path a run of verses is asked for by.</summary>
    public static string PathOf(VerseSpan span)
    {
        var book = Codes[span.Book];
        var from = string.Create(CultureInfo.InvariantCulture, $"{book}.{span.FromChapter}.{span.FromVerse}");
        return span.FromChapter == span.ToChapter && span.IsWholeChapters ? string.Create(CultureInfo.InvariantCulture, $"chapters/{book}.{span.FromChapter}") // not copy: a path
            : span.Verses == 1 ? $"verses/{from}" // not copy: a path
            : string.Create(CultureInfo.InvariantCulture, $"passages/{from}-{book}.{span.ToChapter}.{span.ToVerse}"); // not copy: a path
    }

    private async Task<ScriptureText> ReadAsync(VerseSpan span, CancellationToken cancellationToken)
    {
        var path = PathOf(span);
        var cache = LoadCache();
        if (cache.TryGetValue(path, out var kept))
        {
            return new ScriptureText(ScriptureProblem.None, kept.Paragraphs, kept.Copyright);
        }

        if (key() is not { Length: > 0 } apiKey)
        {
            return ScriptureText.Missing(ScriptureProblem.NoKey);
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Address + path + Shape);
            request.Headers.TryAddWithoutValidation("api-key", apiKey);
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("BIBLE TEXT refused ({Status})", (int)response.StatusCode);
                if (response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    health?.MarkFailing(CredentialIds.ApiBible, "401 Unauthorized"); // not copy: a status
                    return ScriptureText.Missing(ScriptureProblem.KeyRefused);
                }

                // A 403 is the translation missing from the key's plan, which entering the key again wouldn't mend.
                return ScriptureText.Missing(response.StatusCode == HttpStatusCode.Forbidden ? ScriptureProblem.NotOnThePlan : ScriptureProblem.NotReached);
            }

            health?.MarkOk(CredentialIds.ApiBible);
            var (paragraphs, copyright) = Parse(await response.Content.ReadAsStringAsync(cancellationToken), span.FromChapter);
            if (paragraphs.Count == 0)
            {
                logger.LogWarning("BIBLE TEXT answered with no words");
                return ScriptureText.Missing(ScriptureProblem.NotReached);
            }

            cache[path] = new Kept(now(), paragraphs, copyright);
            SaveCache(cache);
            return new ScriptureText(ScriptureProblem.None, paragraphs, copyright);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or IOException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning("BIBLE TEXT not read ({Kind})", ex.GetType().Name);
            return ScriptureText.Missing(ScriptureProblem.NotReached);
        }
    }

    /// <summary>The reply's paragraphs. A verse that opens another chapter than the first is numbered with its chapter.</summary>
    internal static (IReadOnlyList<ScriptureParagraph> Paragraphs, string Copyright) Parse(string json, int firstChapter)
    {
        using var document = JsonDocument.Parse(json);
        var data = document.RootElement.GetProperty("data");
        var copyright = data.TryGetProperty("copyright", out var notice) && notice.ValueKind == JsonValueKind.String ? Spaces().Replace(notice.GetString()!, " ").Trim() : string.Empty;
        var paragraphs = new List<ScriptureParagraph>();
        var chapter = firstChapter;
        var spaced = false;
        foreach (var para in data.GetProperty("content").EnumerateArray())
        {
            var style = Attribute(para, "style");
            if (style == "b") // not copy: a stanza's blank line
            {
                spaced = true;
                continue;
            }

            if (StyleOf(style) is not { } set)
            {
                continue;
            }

            var pieces = new List<(string? Number, StringBuilder Text)>();
            Walk(para, pieces, ref chapter);
            var verses = pieces
                .Select(piece => new VersePiece(piece.Number, Spaces().Replace(piece.Text.ToString(), " ")))
                .Where(piece => piece.Number is not null || !string.IsNullOrWhiteSpace(piece.Text))
                .ToList();
            if (verses.Count > 0)
            {
                paragraphs.Add(new ScriptureParagraph(set, verses, spaced && paragraphs.Count > 0));
                spaced = false;
            }
        }

        return (paragraphs, copyright);
    }

    private static void Walk(JsonElement tag, List<(string? Number, StringBuilder Text)> pieces, ref int chapter)
    {
        if (!tag.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var item in items.EnumerateArray())
        {
            var name = item.TryGetProperty("name", out var named) ? named.GetString() : null;
            if (name == "verse")
            {
                var number = Attribute(item, "number");
                // "GEN 2:1"
                if (Sid().Match(Attribute(item, "sid")) is { Success: true } sid && int.Parse(sid.Groups[1].Value, CultureInfo.InvariantCulture) is var now && now != chapter)
                {
                    chapter = now;
                    number = string.Create(CultureInfo.InvariantCulture, $"{now}:{number}");
                }

                pieces.Add((number, new StringBuilder()));
            }
            else if (item.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String)
            {
                if (pieces.Count == 0)
                {
                    pieces.Add((null, new StringBuilder()));
                }

                pieces[^1].Text.Append(text.GetString());
            }
            else if (name != "note")
            {
                Walk(item, pieces, ref chapter);
            }
        }
    }

    private static string Attribute(JsonElement tag, string name) =>
        tag.TryGetProperty("attrs", out var attributes) && attributes.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : string.Empty;

    // The markers are USX's. A section heading, a parallel reference or a speaker's label is the translators', not the text.
    private static ScriptureStyle? StyleOf(string marker) => marker switch
    {
        "d" => ScriptureStyle.Heading,
        "q2" or "q3" or "q4" or "qm2" or "qm3" => ScriptureStyle.PoetryInner,
        ['q', 'a'] => null,
        ['q', ..] => ScriptureStyle.Poetry,
        ['s', ..] or ['m', 's', ..] or ['m', 't', ..] or ['m', 'r'] or "r" or "sr" or "c" or "cl" or "cd" => null,
        _ => ScriptureStyle.Prose,
    };

    private Dictionary<string, Kept> LoadCache()
    {
        try
        {
            var all = File.Exists(cachePath) ? JsonSerializer.Deserialize<Dictionary<string, Kept>>(File.ReadAllText(cachePath)) ?? [] : [];
            return all.Where(entry => now() - entry.Value.At < KeepFor).ToDictionary(StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return [];
        }
    }

    private void SaveCache(Dictionary<string, Kept> cache)
    {
        var temporary = cachePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(cache));
        File.Move(temporary, cachePath, overwrite: true);
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"(\d+):\d+")]
    private static partial Regex Sid();
}
