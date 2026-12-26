using Foreword.Domain.ComingUp;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Handwriting;
using Microsoft.Extensions.Options;
using Storyworthtelling.Voice.Claude;
using Storyworthtelling.Voice.Health;

namespace Foreword.Infrastructure.ComingUp;

/// <summary>One call on the fast tier for the titles the words don't settle. Every failure is no answers, and they are asked about again.</summary>
public sealed class ClaudeSchoolReader(HttpClient http, IOptions<AnthropicOptions> options, ICredentialHealthSink? health = null) : ISchoolReader
{
    private readonly ClaudeMessagesClient claude = new(http, () => options.Value.ApiKey, health);

    public async Task<IReadOnlyDictionary<int, bool>> ReadAsync(IReadOnlyList<string> titles, CancellationToken cancellationToken)
    {
        if (titles.Count == 0 || string.IsNullOrWhiteSpace(options.Value.ApiKey))
        {
            return new Dictionary<int, bool>();
        }

        try
        {
            var reply = await claude.SendAsync(
                ClaudeRequest.Plain(ClaudeModels.Fast, 1500, SchoolReading.Instruction, HomeNeeds.Ask(titles)), cancellationToken);
            return HomeNeeds.Parse(reply.Text, titles.Count);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return new Dictionary<int, bool>();
        }
    }
}
