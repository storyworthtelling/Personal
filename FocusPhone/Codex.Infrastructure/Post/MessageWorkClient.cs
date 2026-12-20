using Codex.Domain.Post;
using Microsoft.Extensions.Options;
using Storyworthtelling.Voice;
using Storyworthtelling.Voice.Claude;
using Storyworthtelling.Voice.Health;

namespace Codex.Infrastructure.Post;

/// <summary>
/// Reads one message as a task, an event or a chore (Release 2, the owner's approved board 9): Claude's fast tier with
/// <see cref="MessageWork.Instruction"/>. No key, a refusal or any failure gives the message's own first words to change,
/// never an exception, so the read-back always opens.
/// </summary>
public sealed class MessageWorkClient
{
    private const int MaxTokens = 200;

    private readonly ClaudeMessagesClient claude;
    private readonly IOptions<VoiceOptions> optionsAccessor;
    private readonly Action<string>? log;

    public MessageWorkClient(HttpClient httpClient, IOptions<VoiceOptions> options, ICredentialHealthSink? health = null, Action<string>? log = null)
    {
        claude = new ClaudeMessagesClient(httpClient, () => options.Value.ApiKey, health);
        optionsAccessor = options;
        this.log = log;
    }

    public async Task<WorkReading> ReadAsync(WorkKind kind, string from, string words, DateOnly today, CancellationToken cancellation = default)
    {
        var options = optionsAccessor.Value;
        if (string.IsNullOrWhiteSpace(options.ApiKey) || string.IsNullOrWhiteSpace(words))
        {
            return MessageWork.Read(kind, null, words, today);
        }

        try
        {
            var request = ClaudeRequest.Plain(options.FastModel, MaxTokens, MessageWork.Instruction, MessageWork.Prompt(kind, from, words, today));
            var reply = await claude.SendAsync(request, cancellation);
            return MessageWork.Read(kind, reply.Text, words, today);
        }
        catch (Exception e)
        {
            log?.Invoke(ClaudeCallLine.Failed("message-work", e));
            return MessageWork.Read(kind, null, words, today);
        }
    }
}
