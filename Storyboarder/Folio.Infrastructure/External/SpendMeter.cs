using Folio.Domain.Cost;

namespace Folio.Infrastructure.External;

/// <summary>
/// Gathers what each Claude call cost for the draft it was made for. The client is shared by every book, so
/// it cannot know the draft: the pipeline opens a scope (<see cref="For"/>) around the work it does on one
/// draft, and every call recorded inside it, however deep in its awaits, is that draft's. The pipeline then
/// takes the draft's tally and keeps it on the draft. A call made outside any scope is nobody's.
/// </summary>
public sealed class SpendMeter
{
    private readonly AsyncLocal<Guid?> current = new();
    private readonly Dictionary<Guid, DraftSpend> tallies = [];
    private readonly Lock gate = new();

    public IDisposable For(Guid draftId)
    {
        var previous = current.Value;
        current.Value = draftId;
        return new Scope(this, previous);
    }

    public void Record(CallCost call)
    {
        if (current.Value is not { } draft)
            return;
        lock (gate)
            tallies[draft] = tallies.GetValueOrDefault(draft, DraftSpend.None).Add(call);
    }

    public DraftSpend Take(Guid draftId)
    {
        lock (gate)
            return tallies.Remove(draftId, out var spend) ? spend : DraftSpend.None;
    }

    private sealed class Scope(SpendMeter meter, Guid? previous) : IDisposable
    {
        public void Dispose() => meter.current.Value = previous;
    }
}
