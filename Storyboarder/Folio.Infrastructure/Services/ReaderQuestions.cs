using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Folio.Domain.Analysis;
using Folio.Domain.Asking;
using Folio.Domain.External;
using Folio.Domain.Model;
using Folio.Domain.Reading;
using Folio.Domain.Time;
using Folio.Infrastructure.External;
using Folio.Infrastructure.Persistence;
using Folio.Infrastructure.Pipeline;

namespace Folio.Infrastructure.Services;

/// <summary>One reader's conversation about one draft, and when the book leaves the cache.</summary>
public sealed record ReaderConversation(Persona Reader, IReadOnlyList<AskedTurn> Turns, DateTimeOffset? OpenUntil);

/// <summary>
/// Asking a reader, or the series bible, a question from the phone (the Folio card, boards 2 and 3).
///
/// <para>A reader is asked with its own review replayed (<see cref="ReaderAsk"/>), framed exactly as the
/// reads are framed (<see cref="ReviewProcessor.Frame"/>), so it answers as the reader that read the book.
/// The answer's quotes are checked against the manuscript before it is kept, and only a whole answer is
/// kept: a question that fails leaves the conversation as it was.</para>
///
/// <para>One log line a question, the reader's id, counts and seconds only. The question and the answer
/// are the owner's and the reader's words and never reach a log.</para>
/// </summary>
public sealed class ReaderQuestions(
    IDbContextFactory<FolioDbContext> dbContextFactory, IClaudeAnalysisClient claude, IClock clock,
    ILogger<ReaderQuestions>? logger = null)
{
    public async Task<ReaderConversation> LoadAsync(Guid draftId, string personaId, CancellationToken cancellationToken)
    {
        var reader = PersonaCatalogue.ById(personaId);
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await db.ReaderExchanges.Where(exchange => exchange.NovelId == draftId)
            .OrderBy(exchange => exchange.AskedAtUtc).ToListAsync(cancellationToken);
        return new ReaderConversation(reader, Turns(rows, personaId), ReaderAsk.OpenUntil(rows.Select(row => row.AskedAtUtc)));
    }

    public async Task<ReaderAnswer> AskAsync(Guid draftId, string personaId, string question, CancellationToken cancellationToken)
    {
        if (ReaderAsk.Refusal(question) is { } refusal)
            throw new InvalidOperationException(refusal);

        var reader = PersonaCatalogue.ById(personaId);
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var novel = await db.Novels.FirstOrDefaultAsync(n => n.Id == draftId, cancellationToken)
            ?? throw new InvalidOperationException("This draft isn’t on this phone any more.");

        var stored = await db.PassReads.Where(pass => pass.NovelId == draftId && pass.PassId == personaId && pass.Json != null)
            .Select(pass => pass.Json).FirstOrDefaultAsync(cancellationToken);
        var review = stored is null ? null : JsonSerializer.Deserialize<Review>(stored, JsonResponse.CaseInsensitive);
        if (review is null)
            throw new InvalidOperationException($"{ReaderAsk.FirstName(reader)} hasn’t read this draft yet.");

        var manuscript = await ReviewProcessor.Manuscript(db, draftId, cancellationToken);
        var analysis = await db.BookAnalyses.FirstOrDefaultAsync(a => a.NovelId == draftId, cancellationToken)
            ?? new BookAnalysis { NovelId = draftId };
        var frame = await ReviewProcessor.Frame(db, novel, analysis, cancellationToken);

        var rows = await db.ReaderExchanges.Where(exchange => exchange.NovelId == draftId)
            .OrderBy(exchange => exchange.AskedAtUtc).ToListAsync(cancellationToken);
        var asked = clock.UtcNow;
        var open = ReaderAsk.OpenUntil(rows.Select(row => row.AskedAtUtc)) is { } until && until > asked;

        var started = Stopwatch.GetTimestamp();
        var reply = await claude.AskReader(reader, manuscript, frame, review, Turns(rows, personaId), question.Trim(), cancellationToken);
        var answer = ReaderAsk.Checked(reply, manuscript);

        db.ReaderExchanges.Add(new ReaderExchange
        {
            NovelId = draftId,
            PersonaId = personaId,
            Question = question.Trim(),
            AnswerJson = ReaderAsk.Serialise(answer),
            AskedAtUtc = asked,
        });
        await db.SaveChangesAsync(cancellationToken);

        logger?.LogInformation(
            "ASK reader {Reader}: answered in {Seconds:F0} s, {Kept} of {Quoted} quotes found in the book, book {Book}",
            personaId, Stopwatch.GetElapsedTime(started).TotalSeconds, answer.Quotes.Count, reply.Quotes.Count,
            open ? "open" : "reopened");
        return answer;
    }

    public async Task<BibleAnswer> AskBibleAsync(Guid draftId, string question, CancellationToken cancellationToken)
    {
        if (ReaderAsk.Refusal(question) is { } refusal)
            throw new InvalidOperationException(refusal);

        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var novel = await db.Novels.FirstOrDefaultAsync(n => n.Id == draftId, cancellationToken)
            ?? throw new InvalidOperationException("This draft isn’t on this phone any more.");

        var (readable, bible) = await ReviewProcessor.LoadSeriesBible(db, novel, cancellationToken);
        if (!readable)
            throw new InvalidOperationException("The series bible on this phone couldn’t be read.");
        if (bible.Entries.Count == 0)
            throw new InvalidOperationException("The series bible is written once a book in the series has been read.");

        var answer = await claude.AskBible(bible, question.Trim(), cancellationToken);
        logger?.LogInformation("ASK bible: {Found}, {Evidence} passages", answer.Found ? "found" : "not in the bible", answer.Evidence.Count);
        return answer;
    }

    private static List<AskedTurn> Turns(IEnumerable<ReaderExchange> rows, string personaId) =>
        [.. rows.Where(row => row.PersonaId == personaId)
            .Select(row => (Row: row, Answer: ReaderAsk.Read(row.AnswerJson)))
            .Where(item => item.Answer is not null)
            .Select(item => new AskedTurn(item.Row.Question, item.Answer!, item.Row.AskedAtUtc))];
}
