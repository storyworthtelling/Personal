using System.Text;
using System.Text.Json;
using Folio.Domain.Series;

namespace Folio.Domain.Asking;

/// <summary>A passage of the bible an answer rests on: the book that said it and its words.</summary>
public sealed record BibleEvidence(string Book, string Quote);

/// <summary>
/// The bible's answer: what it says, whether the bible held it at all, the passages it rests on and
/// the entry it is mostly about (so the card can open it for correcting).
/// </summary>
public sealed record BibleAnswer(string Answer, bool Found, IReadOnlyList<BibleEvidence> Evidence, BibleEntry? Entry);

/// <summary>
/// Asking the series bible a question (the Folio card, board 3).
///
/// <para>It reads the bible alone, never a manuscript, so it is quick and costs about a cent on the
/// fast model. The bible is sent numbered so the answer can name its entry by number; evidence is kept
/// only where the quote is one a book in the bible really gave for that entry, so the card never
/// prints words a book didn't say. When the bible doesn't hold the answer, it says so and the card
/// offers a reader instead.</para>
/// </summary>
public static class BibleAsk
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    /// <summary>What the bible is told before the question.</summary>
    public static string Instruction => AskInstructions.Bible;

    /// <summary>The bible as it is sent: every entry numbered, with every book's word and quote.</summary>
    public static string Text(SeriesBible bible)
    {
        var text = new StringBuilder("SERIES BIBLE (")
            .Append(string.Join(", ", bible.Books.OrderBy(book => book.Written).Select(book => $"{book.Title}, book {book.Written}")))
            .Append(")\n");

        for (var i = 0; i < bible.Entries.Count; i++)
        {
            var entry = bible.Entries[i];
            text.Append('\n').Append('[').Append(i + 1).Append("] ").Append(entry.Kind).Append(": ").Append(entry.Name);
            if (entry.Aliases.Count > 0)
                text.Append(" (also ").Append(string.Join(", ", entry.Aliases)).Append(')');
            text.Append('\n');

            foreach (var state in entry.States)
            {
                text.Append("  - ").Append(state.Book).Append(" (book ").Append(Written(bible, state.BookId)).Append(')');
                if (state.Era.Length > 0)
                    text.Append(", ").Append(state.Era);
                text.Append(": ").Append(state.Text);
                if (state.Quote.Length > 0)
                    text.Append(" — “").Append(state.Quote).Append('”');
                text.Append('\n');
            }

            if (entry.Correction.Length > 0)
                text.Append("  - The author’s correction, which wins: ").Append(entry.Correction).Append('\n');
        }
        return text.ToString();
    }

    /// <summary>A reply, read against the bible it was asked of. A reply with no answer in it throws.</summary>
    public static BibleAnswer Parse(string reply, SeriesBible bible)
    {
        var start = reply.IndexOf('{', StringComparison.Ordinal);
        var end = reply.LastIndexOf('}');
        if (start < 0 || end <= start)
            throw new InvalidOperationException("The bible’s answer couldn’t be read.");

        Dto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<Dto>(reply[start..(end + 1)], Json);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException("The bible’s answer couldn’t be read.", exception);
        }

        if (string.IsNullOrWhiteSpace(dto?.Answer))
            throw new InvalidOperationException("The bible’s answer came back empty.");

        var evidence = (dto.Evidence ?? [])
            .Select(item => (Entry: EntryAt(bible, item.Entry), item.Quote))
            .Where(item => item.Entry is not null && !string.IsNullOrWhiteSpace(item.Quote))
            .Select(item => item.Entry!.States.FirstOrDefault(state =>
                state.Quote.Length > 0 && string.Equals(state.Quote.Trim(), item.Quote!.Trim(), StringComparison.Ordinal)))
            .Where(state => state is not null)
            .Select(state => new BibleEvidence(state!.Book, state.Quote))
            .Distinct()
            .ToList();

        var found = dto.Found ?? true;
        return new BibleAnswer(dto.Answer.Trim(), found, evidence, found ? EntryAt(bible, dto.Entry) : null);
    }

    private static BibleEntry? EntryAt(SeriesBible bible, int? number) =>
        number is { } n && n >= 1 && n <= bible.Entries.Count ? bible.Entries[n - 1] : null;

    private static int Written(SeriesBible bible, Guid bookId) =>
        bible.Books.FirstOrDefault(book => book.BookId == bookId)?.Written ?? 0;

    private sealed class Dto
    {
        public string? Answer { get; set; }
        public bool? Found { get; set; }
        public int? Entry { get; set; }
        public List<EvidenceDto>? Evidence { get; set; }
    }

    private sealed class EvidenceDto
    {
        public int? Entry { get; set; }
        public string? Book { get; set; }
        public string? Quote { get; set; }
    }
}
