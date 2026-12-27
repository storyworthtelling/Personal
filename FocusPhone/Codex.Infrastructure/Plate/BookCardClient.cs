using Codex.Domain.Books;
using Microsoft.Extensions.Options;
using Storyworthtelling.Voice;
using Storyworthtelling.Voice.Claude;
using Storyworthtelling.Voice.Health;

namespace Codex.Infrastructure.Plate;

/// <summary>
/// Asks Claude's fast tier what a book is from its cover and title page: title, author, genre and series. With no key, or
/// when the call fails, there is no answer and the owner fills the lines in.
/// </summary>
/// <param name="log">One line per failed call: the call and how it failed, never the book.</param>
public sealed class BookCardClient(HttpClient httpClient, IOptions<VoiceOptions> options, ICredentialHealthSink? health = null, Action<string>? log = null)
{
    private const int MaxTokens = 1000;

    private readonly ClaudeMessagesClient claude = new(httpClient, () => options.Value.ApiKey, health);

    /// <param name="jpegs">The cover, then the title page when there is one.</param>
    /// <param name="genres">The genres the owner's shelves already have.</param>
    public async Task<BookCard?> AskAsync(IReadOnlyList<byte[]> jpegs, IReadOnlyCollection<string> genres, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.Value.ApiKey) || jpegs.Count == 0)
        {
            return null;
        }

        try
        {
            var asked = jpegs.Select(jpeg => ClaudeBlock.Image("image/jpeg", Convert.ToBase64String(jpeg)))
                .Append(ClaudeBlock.Text(BookCardReply.Question(genres))).ToList();
            var reply = await claude.SendAsync(
                new ClaudeRequest(options.Value.FastModel, MaxTokens, [ClaudeBlock.Text(BookCardReply.Instruction)], asked), cancellationToken);
            return BookCardReply.Read(reply.Text);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log?.Invoke(ClaudeCallLine.Failed("book-card", e));
            return null;
        }
    }
}
