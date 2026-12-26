using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Folio.Domain.Asking;
using Folio.Domain.External;
using Folio.Domain.Model;
using Folio.Domain.Outlines;
using Folio.Domain.Reading;
using Folio.Domain.Time;
using Folio.Infrastructure.Persistence;

namespace Folio.Infrastructure.Services;

/// <summary>
/// Asking a reader about an outline (board 9), as <see cref="ReaderQuestions"/> asks one about a draft. The
/// answer's quotes are checked against the outline, only a whole answer is kept, and the log line holds the
/// reader's id, counts and seconds, never the words.
/// </summary>
public sealed class OutlineQuestions(
    IDbContextFactory<FolioDbContext> dbContextFactory, IClaudeAnalysisClient claude, IClock clock,
    ILogger<OutlineQuestions>? logger = null)
{
    public async Task<ReaderConversation> LoadAsync(Guid outlineId, string personaId, CancellationToken cancellationToken)
    {
        var reader = PersonaCatalogue.ById(personaId);
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return new ReaderConversation(reader, await Turns(db, outlineId, personaId, cancellationToken), OpenUntil: null);
    }

    public async Task<ReaderAnswer> AskAsync(Guid outlineId, string personaId, string question, CancellationToken cancellationToken)
    {
        if (ReaderAsk.Refusal(question) is { } refusal)
            throw new InvalidOperationException(refusal);

        var reader = PersonaCatalogue.ById(personaId);
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var outline = await db.Outlines.FirstOrDefaultAsync(o => o.Id == outlineId, cancellationToken)
            ?? throw new InvalidOperationException("This outline isn’t on this phone any more.");

        var asked = clock.UtcNow;
        var started = Stopwatch.GetTimestamp();
        var reply = await claude.AskAboutOutline(
            reader, outline.Title, outline.Text, OutlineReadingCodec.Read(outline.ReadingJson),
            await Turns(db, outlineId, personaId, cancellationToken), question.Trim(), cancellationToken);
        var answer = ReaderAsk.Checked(reply, outline.Text);

        db.OutlineExchanges.Add(new OutlineExchange
        {
            OutlineId = outlineId,
            PersonaId = personaId,
            Question = question.Trim(),
            AnswerJson = ReaderAsk.Serialise(answer),
            AskedAtUtc = asked,
        });
        await db.SaveChangesAsync(cancellationToken);
        logger?.LogInformation("ASK reader {Reader} about an outline: answered in {Seconds:F0} s, {Kept} of {Quoted} quotes found in it",
            personaId, Stopwatch.GetElapsedTime(started).TotalSeconds, answer.Quotes.Count, reply.Quotes.Count);
        return answer;
    }

    private static async Task<IReadOnlyList<AskedTurn>> Turns(
        FolioDbContext db, Guid outlineId, string personaId, CancellationToken cancellationToken)
    {
        var rows = await db.OutlineExchanges.Where(e => e.OutlineId == outlineId && e.PersonaId == personaId)
            .OrderBy(e => e.AskedAtUtc).ToListAsync(cancellationToken);
        return [.. rows.Select(row => (row, Answer: ReaderAsk.Read(row.AnswerJson))).Where(pair => pair.Answer is not null)
            .Select(pair => new AskedTurn(pair.row.Question, pair.Answer!, pair.row.AskedAtUtc))];
    }
}
