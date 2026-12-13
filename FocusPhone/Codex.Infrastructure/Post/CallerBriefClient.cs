using Codex.Domain.Calls;
using Microsoft.Extensions.Options;
using Storyworthtelling.Voice;
using Storyworthtelling.Voice.Claude;
using Storyworthtelling.Voice.Health;

namespace Codex.Infrastructure.Post;

/// <summary>
/// Writes the answer screen's summary of a caller's week (Phase 2, release 1): the week's messages, filed ones included, go to
/// Claude's fast tier with <see cref="CallerBrief.Instruction"/>, and two or three sentences come back. No key, a refusal or any
/// failure answers no summary and says which, never an exception: the screen still shows the photo and the last hour's words.
/// </summary>
public sealed class CallerBriefClient
{
    private const int MaxTokens = 300;

    private readonly ClaudeMessagesClient claude;
    private readonly IOptions<VoiceOptions> optionsAccessor;
    private readonly Action<string>? log;

    public CallerBriefClient(HttpClient httpClient, IOptions<VoiceOptions> options, ICredentialHealthSink? health = null, Action<string>? log = null)
    {
        claude = new ClaudeMessagesClient(httpClient, () => options.Value.ApiKey, health);
        optionsAccessor = options;
        this.log = log;
    }

    public async Task<(string? Summary, CallerBriefOutcome Outcome)> SummariseAsync(
        string caller, IReadOnlyList<CallerMessage> week, DateTimeOffset now, CancellationToken cancellation = default)
    {
        if (week.Count == 0)
        {
            return (null, CallerBriefOutcome.None);
        }

        var options = optionsAccessor.Value;
        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            return (null, CallerBriefOutcome.NoKey);
        }

        try
        {
            var request = ClaudeRequest.Plain(options.FastModel, MaxTokens, CallerBrief.Instruction, CallerBrief.Prompt(caller, week, now));
            var reply = await claude.SendAsync(request, cancellation);
            var summary = CallerBrief.Summary(reply.Text);
            return summary is null ? (null, CallerBriefOutcome.Failed) : (summary, CallerBriefOutcome.Written);
        }
        catch (Exception e)
        {
            log?.Invoke(ClaudeCallLine.Failed("caller-brief", e));
            return (null, CallerBriefOutcome.Failed);
        }
    }
}
