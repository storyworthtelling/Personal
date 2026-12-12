using Foreword.Domain.Interfaces;
using Foreword.Infrastructure.Handwriting;
using Microsoft.Extensions.Options;
using Storyworthtelling.Handwriting;
using Storyworthtelling.Voice.Health;

namespace Foreword.Infrastructure.ReadBack;

/// <summary>
/// Reads The Day's checklist page for the boxes the pen ticked. It is told every line the page printed, numbered, and to
/// answer only for a clear mark, because a wrong answer closes a task the owner never did.
/// </summary>
public sealed class ClaudeChecklistTickReader : IChecklistTickReader
{
    private const string Instruction =
        "You are reading a printed planner that has been hand-written on. One page is headed \"Checklist\" and lists short lines, "
        + "each beside an empty square box, under the headings Morning, During the day, Evening and Shared. The owner marks a box "
        + "with the pen (a check mark, a cross, a scribble, a fill or a line struck through the words) to say the line is done. "
        + "Reply with only JSON of the form {\"checked\":[numbers]}, using the numbers given with the page, listing every line whose "
        + "box is clearly marked. A box that is empty, or writing anywhere else on the page, is not marked. When you are not sure, "
        + "leave the number out. Ignore every other handwriting on every page.";

    private readonly PageReader reader;

    public ClaudeChecklistTickReader(HttpClient httpClient, IOptions<AnthropicOptions> options, ICredentialHealthSink? healthSink = null) =>
        reader = new PageReader(httpClient, () => options.Value.ApiKey, () => options.Value.Model, healthSink);

    public Task<string> ReadAsync(byte[] page, string question, CancellationToken cancellationToken) =>
        reader.ReadAsync(page, Instruction, question, 512, cancellationToken);
}
