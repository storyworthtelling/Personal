using System.Text.Json;
using System.Text.Json.Serialization;
using Folio.Domain.Markup;
using Folio.Domain.Reading;
using Storyworthtelling.Time;

namespace Folio.Domain.Asking;

/// <summary>A passage a reader quoted in an answer, and the chapter it named.</summary>
public sealed record AskedQuote(string Text, string Chapter);

/// <summary>What a reader said back: the answer, and the passages it rests on.</summary>
public sealed record ReaderAnswer(string Answer, IReadOnlyList<AskedQuote> Quotes);

/// <summary>One question already put to a reader about a draft, with its answer.</summary>
public sealed record AskedTurn(string Question, ReaderAnswer Answer, DateTimeOffset AskedAt);

/// <summary>One message of the conversation sent back to the model: "user" or "assistant".</summary>
public sealed record ChatTurn(string Role, string Text);

/// <summary>
/// Asking one of the readers a question about a draft it has read (the Folio card, board 2).
///
/// <para><b>The reader is handed back its own review.</b> Claude keeps nothing between calls, so a
/// reader cannot be left running after the review. What comes close is replaying the reader's own
/// conversation from the review: the same system prompt (the manuscript first, then its brief), the
/// question it was asked, the review it wrote, then every question asked of it since and its answers.
/// It answers as the reader who read the book, and never writes its review again.</para>
///
/// <para><b>The book is kept open an hour.</b> The manuscript block is cached with the one-hour
/// lifetime, which costs twice a plain write, so that a second question after a pause of more than
/// five minutes reads it from the cache. Every reader of a draft shares that cache (they all read on
/// the strong model and the manuscript comes first), so <see cref="OpenUntil"/> counts every reader's
/// questions.</para>
/// </summary>
public static class ReaderAsk
{
    /// <summary>How long the book stays in the cache after a question starts.</summary>
    public static readonly TimeSpan OpenFor = TimeSpan.FromHours(1);

    /// <summary>The longest question the field takes.</summary>
    public const int MaxQuestionLength = 1000;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>
    /// The messages after the system prompt: the review's own question and the review, each earlier
    /// question and its answer, then the new question with how to answer it.
    /// </summary>
    public static IReadOnlyList<ChatTurn> Conversation(
        string reviewQuestion, string review, IReadOnlyList<AskedTurn> earlier, string question)
    {
        var turns = new List<ChatTurn> { new("user", reviewQuestion), new("assistant", review) };
        foreach (var turn in earlier)
        {
            turns.Add(new("user", turn.Question));
            turns.Add(new("assistant", Serialise(turn.Answer)));
        }
        turns.Add(new("user", AnswerInstruction(question)));
        return turns;
    }

    /// <summary>The new question, and how to answer it.</summary>
    public static string AnswerInstruction(string question) => AskInstructions.Reader(question);

    /// <summary>A reply, read as an answer. A reply with no answer in it throws: an empty letter is a failure.</summary>
    public static ReaderAnswer Parse(string reply)
    {
        var start = reply.IndexOf('{', StringComparison.Ordinal);
        var end = reply.LastIndexOf('}');
        if (start < 0 || end <= start)
            throw new InvalidOperationException("The reader replied with nothing that could be read as an answer.");

        Dto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<Dto>(reply[start..(end + 1)], Json);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException("The reader’s answer couldn’t be read.", exception);
        }

        if (string.IsNullOrWhiteSpace(dto?.Answer))
            throw new InvalidOperationException("The reader replied with an empty answer.");

        return new ReaderAnswer(dto.Answer.Trim(), [.. (dto.Quotes ?? [])
            .Where(quote => !string.IsNullOrWhiteSpace(quote.Text))
            .Select(quote => new AskedQuote(quote.Text!.Trim(), quote.Chapter?.Trim() ?? string.Empty))]);
    }

    /// <summary>
    /// The answer with only the quotes the manuscript really holds, by the same matching the report's
    /// marks use. A quote that isn't there is dropped rather than printed as the author's words.
    /// </summary>
    public static ReaderAnswer Checked(ReaderAnswer answer, string manuscript)
    {
        var index = ExcerptIndex.Of(manuscript);
        return answer with { Quotes = [.. answer.Quotes.Where(quote => index.Find(quote.Text) is not null)] };
    }

    /// <summary>When the book leaves the cache: an hour after the latest question to any reader of the draft.</summary>
    public static DateTimeOffset? OpenUntil(IEnumerable<DateTimeOffset> asked)
    {
        var latest = asked.DefaultIfEmpty(DateTimeOffset.MinValue).Max();
        return latest == DateTimeOffset.MinValue ? null : latest + OpenFor;
    }

    /// <summary>The line over the field: how long the book is open, or that the next question rereads it.</summary>
    public static string OpenLine(Persona reader, DateTimeOffset? openUntil, DateTimeOffset now, TimeZoneInfo zone)
    {
        var name = FirstName(reader);
        if (openUntil is { } until && until > now)
        {
            return $"{name} has the book open until {TimeFormats.Clock12(until, zone)}.";
        }
        return $"{name} rereads the book for your first question. This takes about a minute.";
    }

    /// <summary>The status line while an answer is being written.</summary>
    public static string Asking(Persona reader, bool rereading) => rereading
        ? $"{FirstName(reader)} is rereading the book. This takes about a minute."
        : $"{FirstName(reader)} is writing back.";

    /// <summary>"Hugo" for Hugo Hook; a title stays with its name ("Prof. Craft").</summary>
    public static string FirstName(Persona reader)
    {
        var name = reader.ReaderName ?? reader.Name;
        var space = name.IndexOf(' ', StringComparison.Ordinal);
        return space < 0 || name[..space].EndsWith('.') ? name : name[..space];
    }

    /// <summary>Why a question can't be sent, or null when it can.</summary>
    public static string? Refusal(string question) => question.Trim().Length switch
    {
        0 => "Write a question first.",
        > MaxQuestionLength => "That question is too long. Keep it under a thousand characters.",
        _ => null,
    };

    /// <summary>An answer as it is stored and replayed.</summary>
    public static string Serialise(ReaderAnswer answer) => JsonSerializer.Serialize(
        new Dto { Answer = answer.Answer, Quotes = [.. answer.Quotes.Select(q => new QuoteDto { Text = q.Text, Chapter = q.Chapter })] }, Json);

    /// <summary>A stored answer read back; null when it won't read.</summary>
    public static ReaderAnswer? Read(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
            return null;
        try
        {
            return Parse(stored);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private sealed class Dto
    {
        public string? Answer { get; set; }
        public List<QuoteDto>? Quotes { get; set; }
    }

    private sealed class QuoteDto
    {
        public string? Text { get; set; }
        public string? Chapter { get; set; }
    }
}
