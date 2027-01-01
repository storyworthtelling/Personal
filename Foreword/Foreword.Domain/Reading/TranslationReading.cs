using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Foreword.Domain.Interfaces;

namespace Foreword.Domain.Reading;

/// <summary>What Claude is asked about the owner's translation, and what its reply means.</summary>
public static partial class TranslationReading
{
    // not copy: what the model is told
    public const string Instruction = """
        You are given pictures of one person's handwriting. Each picture holds that person's own English translation of one verse of the Bible, written with a pen on a tablet.
        Type out what is written, word for word.
        - It is their own translation, so it will differ from every published one. Never correct it, finish it or bring it closer to a translation you know. Keep their spelling, punctuation and capitals.
        - Leave out what is struck through. Where something is written above the line or joined by a caret or an arrow, put it where it belongs.
        - Run the lines together into one paragraph, joining a word broken at a line's end.
        - Put double square brackets around any word you aren't sure you read rightly, with your best reading inside: the dark he called [[night]]. Mark only the words in doubt, and say nothing about them.
        - With a picture there can be an earlier reading that the writer has since put right. Trust it for the writing it covers, and add or change only what the picture shows is different now.
        - If a picture holds no words, give "" for it.
        Use curly quotation marks. Reply with JSON alone: {"verses":[{"picture":1,"words":"what is written"}]}, one entry for each picture.
        """;

    /// <param name="picture">Counted from 1.</param>
    public static string Ask(int picture, HandwrittenVerse verse) => string.Create(CultureInfo.InvariantCulture,
        $"Picture {picture}: {verse.Place}{(verse.Corrected is { Length: > 0 } corrected ? $"\nThe writer put an earlier reading of it right to: {corrected}" : "")}"); // not copy: what the model is told

    /// <summary>By picture, counted from 0. Anything that isn't a reading is left out.</summary>
    public static IReadOnlyDictionary<int, TypedWords> Parse(string reply, int pictures)
    {
        var read = new Dictionary<int, TypedWords>();
        var (from, to) = (reply.IndexOf('{'), reply.LastIndexOf('}'));
        if (from < 0 || to < from)
        {
            return read;
        }

        try
        {
            using var document = JsonDocument.Parse(reply[from..(to + 1)]);
            if (document.RootElement.TryGetProperty("verses", out var verses) && verses.ValueKind == JsonValueKind.Array)
            {
                foreach (var verse in verses.EnumerateArray())
                {
                    if (verse.ValueKind == JsonValueKind.Object
                        && verse.TryGetProperty("picture", out var number) && number.ValueKind == JsonValueKind.Number && number.TryGetInt32(out var picture) && picture >= 1 && picture <= pictures
                        && verse.TryGetProperty("words", out var words) && words.ValueKind == JsonValueKind.String)
                    {
                        read[picture - 1] = Words(words.GetString()!);
                    }
                }
            }
        }
        catch (JsonException)
        {
            read.Clear();
        }

        return read;
    }

    private static TypedWords Words(string marked)
    {
        marked = Spaces().Replace(marked, " ").Trim();
        var (words, unsure, done) = (new StringBuilder(), new List<WordSpan>(), 0);
        foreach (Match match in Marked().Matches(marked))
        {
            words.Append(marked, done, match.Index - done);
            unsure.Add(new WordSpan(words.Length, match.Groups[1].Length));
            words.Append(match.Groups[1].Value);
            done = match.Index + match.Length;
        }

        return new TypedWords(words.Append(marked, done, marked.Length - done).ToString(), unsure);
    }

    [GeneratedRegex(@"\[\[\s*(.+?)\s*\]\]")]
    private static partial Regex Marked();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
