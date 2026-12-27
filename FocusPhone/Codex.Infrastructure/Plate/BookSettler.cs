using Codex.Domain.Books;
using Microsoft.Extensions.Options;
using Storyworthtelling.Voice;
using Storyworthtelling.Voice.Claude;
using Storyworthtelling.Voice.Health;

namespace Codex.Infrastructure.Plate;

public enum SettleOutcome
{
    /// <summary>Every doubt has been asked about as often as it is worth.</summary>
    Done,
    NoKey,

    /// <summary>The key or the account behind it was refused.</summary>
    Refused,

    /// <summary>No network, or Claude was too busy. What was settled before that is kept.</summary>
    Unreachable,
}

/// <param name="Requests">How many requests were answered.</param>
public sealed record SettleRun(SettleOutcome Outcome, int Doubts, int Left, int Requests, int TokensRead, int TokensWritten);

/// <summary>
/// Has Claude settle what the phone couldn't in a scanned book: the fast tier first, and the everyday one for what that
/// leaves (owner's ruling: only the doubtful places are sent). Every answer is kept as it comes.
/// </summary>
/// <param name="log">One line per failed call: how it failed, never a word of the book.</param>
public sealed class BookSettler(HttpClient httpClient, IOptions<VoiceOptions> options, ICredentialHealthSink? health = null, Action<string>? log = null)
{
    private const int MaxTokens = 6000;
    private const int AtOnce = 3;

    private readonly ClaudeMessagesClient claude = new(httpClient, () => options.Value.ApiKey, health);

    /// <param name="read">The pages as the phone read them.</param>
    /// <param name="picture">Cuts what a request needs to see out of a page, as a JPEG.</param>
    /// <param name="memory">What earlier drafts of this book found.</param>
    /// <param name="keep">Keeps the answers so far, so a run cut short is never paid for twice.</param>
    public async Task<SettleRun> RunAsync(
        IReadOnlyList<string> ids, IReadOnlyList<ReadPage> read, BookMaking making, Func<AskPicture, byte[]> picture, Action<BookMaking> keep, CancellationToken cancellationToken, BookMemory? memory = null)
    {
        memory ??= new BookMemory();
        var draft = BookDraft.Of(ids, read, making, memory);
        var doubts = draft.Doubts.Count;
        if (draft.NotAsked(BookAsks.Models).Count == 0)
        {
            return new SettleRun(SettleOutcome.Done, doubts, draft.Doubts.Count, 0, 0, 0);
        }
        if (string.IsNullOrWhiteSpace(options.Value.ApiKey))
        {
            return new SettleRun(SettleOutcome.NoKey, doubts, doubts, 0, 0, 0);
        }

        var (outcome, requests, tokensRead, tokensWritten) = (SettleOutcome.Done, 0, 0, 0);
        var gate = new Lock();
        for (var models = 1; models <= BookAsks.Models && outcome == SettleOutcome.Done; models++)
        {
            var model = models == 1 ? options.Value.FastModel : ClaudeModels.Standard;
            var (asked, last) = (models, models == BookAsks.Models);
            await Parallel.ForEachAsync(BookAsks.Of(draft.NotAsked(models), draft.Pages), new ParallelOptions { MaxDegreeOfParallelism = AtOnce, CancellationToken = cancellationToken }, async (ask, token) =>
            {
                if (outcome != SettleOutcome.Done)
                {
                    return;
                }
                try
                {
                    var reply = await claude.SendAsync(new ClaudeRequest(model, MaxTokens, [ClaudeBlock.Text(BookAsks.Instruction)], Blocks(ask, picture)), token);
                    var fixes = BookAsks.Read(reply.Text, ask, ids, draft.Pages, last);
                    if (fixes is null)
                    {
                        log?.Invoke($"BOOK a reply about {ask.Doubts.Count} doubts couldn’t be read (stopped: {reply.StopReason})");
                    }
                    lock (gate)
                    {
                        requests++;
                        tokensRead += reply.Usage.InputTokens;
                        tokensWritten += reply.Usage.OutputTokens;
                        making = making.With(fixes ?? []).HavingAsked(ask.Doubts.Select(draft.KeyOf), asked);
                        keep(making);
                    }
                }
                catch (Exception e) when (e is not OperationCanceledException || !token.IsCancellationRequested)
                {
                    outcome = e is ClaudeRequestException { Failure: ClaudeFailure.KeyRejected or ClaudeFailure.QuotaExhausted } ? SettleOutcome.Refused : SettleOutcome.Unreachable;
                    log?.Invoke(ClaudeCallLine.Failed("book-doubts", e));
                }
            });
            draft = BookDraft.Of(ids, read, making, memory);
        }
        return new SettleRun(outcome, doubts, draft.Doubts.Count, requests, tokensRead, tokensWritten);
    }

    private static List<ClaudeBlock> Blocks(BookAsk ask, Func<AskPicture, byte[]> picture)
    {
        ClaudeBlock Seen(AskPicture place) => ClaudeBlock.Image("image/jpeg", Convert.ToBase64String(picture(place)));
        var questions = ask.Doubts.Select((doubt, i) => ClaudeBlock.Text(BookAsks.Question(doubt, i + 1))).ToList();
        return ask.OfWords
            ? ask.Pictures.Zip(questions, (place, question) => new[] { Seen(place), question }).SelectMany(pair => pair).ToList()
            : [.. ask.Pictures.Select(Seen), .. questions];
    }
}
