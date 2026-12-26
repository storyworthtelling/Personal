using Storyworthtelling.Pipeline;

namespace Folio.Infrastructure.Pipeline;

/// <summary>
/// Everything the worker advances: outlines first, then books. An outline is minutes of work and a book hours,
/// so an outline added while a novel is being read is not made to wait behind it.
/// </summary>
public sealed class FolioPipeline(OutlineProcessor outlines, ReviewProcessor books) : IPipelineStep
{
    public Task<ProcessResult> ProcessNextAsync(CancellationToken cancellationToken) =>
        FirstWithWork([outlines, books], cancellationToken);

    /// <summary>The first step with work to do; else the soonest wait among them; else idle.</summary>
    public static async Task<ProcessResult> FirstWithWork(IReadOnlyList<IPipelineStep> steps, CancellationToken cancellationToken)
    {
        ProcessResult? soonest = null;
        foreach (var step in steps)
        {
            var result = await step.ProcessNextAsync(cancellationToken);
            if (result.Outcome == ProcessOutcome.DidWork)
                return result;
            if (result.Outcome == ProcessOutcome.Waiting && (soonest is null || result.Wait < soonest.Value.Wait))
                soonest = result;
        }
        return soonest ?? ProcessResult.Idle;
    }
}
