using Foreword.Domain.Interfaces;
using Foreword.Domain.Reading;
using Foreword.Infrastructure.Handwriting;
using Microsoft.Extensions.Options;
using Storyworthtelling.Voice.Claude;
using Storyworthtelling.Voice.Health;

namespace Foreword.Infrastructure.Reading;

/// <summary>Sends pictures of the translation's own lines, each after its verse's name. Its failures never hold what was read.</summary>
public sealed class ClaudeTranslationReader(HttpClient http, IOptions<AnthropicOptions> options, ICredentialHealthSink? health = null) : ITranslationReader
{
    // The model's thinking comes out of this too.
    private const int MaxTokens = 16000;

    private readonly ClaudeMessagesClient claude = new(http, () => options.Value.ApiKey, health);

    public bool IsReady => claude.HasKey;

    public async Task<IReadOnlyDictionary<int, TypedWords>> ReadAsync(IReadOnlyList<HandwrittenVerse> verses, CancellationToken cancellationToken)
    {
        var reply = await claude.SendAsync(new ClaudeRequest(ClaudeModels.Standard, MaxTokens, [ClaudeBlock.Text(TranslationReading.Instruction)],
            [.. verses.SelectMany((verse, at) => new[] { ClaudeBlock.Text(TranslationReading.Ask(at + 1, verse)), ClaudeBlock.Image("image/png", Convert.ToBase64String(verse.Png)) })]), cancellationToken);
        if (reply.StopReason == "max_tokens") // not copy: a wire word
        {
            throw new InvalidDataException("The reply was truncated.");
        }

        var read = TranslationReading.Parse(reply.Text, verses.Count);
        return read.Count > 0 ? read : throw new InvalidDataException("The reply had no verses in it.");
    }
}
