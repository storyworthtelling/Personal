using Foreword.Domain.Interfaces;
using Foreword.Infrastructure.Handwriting;
using Microsoft.Extensions.Options;
using Storyworthtelling.Handwriting;
using Storyworthtelling.Voice.Health;

namespace Foreword.Infrastructure.Post;

/// <summary>
/// Reads the week-ahead page for the numbered boxes on the Added by Post strip that the pen marked. It is told how many boxes there
/// are and to answer only for a clear mark, because a wrong answer takes a real event off a real calendar.
/// </summary>
public sealed class ClaudeUndoMarkReader : IUndoMarkReader
{
    private const string Instruction =
        "You are reading one page of a printed planner that has been hand-written on. The page has a section headed \"Added by Post\" "
        + "listing short lines. Some lines begin with an empty square box and a small number. The owner marks a box with the pen (a tick, "
        + "a cross, a scribble or a fill) to say \"take this back\". Reply with only JSON of the form {\"marked\":[numbers]}, listing the "
        + "number of every box that is clearly marked. A box that is empty, or a mark on anything else on the page, is not marked. "
        + "When you are not sure, leave the number out. Ignore every other handwriting on the page.";

    private readonly PageReader reader;

    public ClaudeUndoMarkReader(HttpClient httpClient, IOptions<AnthropicOptions> options, ICredentialHealthSink? healthSink = null) =>
        reader = new PageReader(httpClient, () => options.Value.ApiKey, () => options.Value.Model, healthSink);

    public Task<string> ReadAsync(byte[] page, int boxes, CancellationToken cancellationToken) =>
        reader.ReadAsync(page, Instruction, $"The strip has {boxes} numbered boxes. Which are marked?", 256, cancellationToken);
}
