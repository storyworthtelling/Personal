using Codex.Domain.Post;
using Microsoft.Extensions.Options;
using Storyworthtelling.Voice;
using Storyworthtelling.Voice.Claude;
using Storyworthtelling.Voice.Health;

namespace Codex.Infrastructure.Post;

/// <summary>
/// Reads one message for a request or an invitation (Release 2, the owner's approved board 10): Claude's fast tier with
/// <see cref="FoundAsks.Instruction"/>. Read is false only when the call failed, so the message is tried again on a later
/// pass; a message that asks nothing is read, with no ask.
/// </summary>
public sealed class FoundAskClient
{
    private const int MaxTokens = 220;

    private readonly ClaudeMessagesClient claude;
    private readonly IOptions<VoiceOptions> optionsAccessor;
    private readonly Action<string>? log;

    public FoundAskClient(HttpClient httpClient, IOptions<VoiceOptions> options, ICredentialHealthSink? health = null, Action<string>? log = null)
    {
        claude = new ClaudeMessagesClient(httpClient, () => options.Value.ApiKey, health);
        optionsAccessor = options;
        this.log = log;
    }

    public async Task<(bool Read, FoundAsk? Ask)> ReadAsync(
        string from, string words, DateOnly today, bool mailOnly, CancellationToken cancellation = default)
    {
        try
        {
            var options = optionsAccessor.Value;
            var request = ClaudeRequest.Plain(options.FastModel, MaxTokens, FoundAsks.Instruction, FoundAsks.Prompt(from, words, today));
            var reply = await claude.SendAsync(request, cancellation);
            return (true, FoundAsks.Read(reply.Text, words, today, mailOnly));
        }
        catch (Exception e)
        {
            log?.Invoke(ClaudeCallLine.Failed("found-asks", e));
            return (false, null);
        }
    }
}
