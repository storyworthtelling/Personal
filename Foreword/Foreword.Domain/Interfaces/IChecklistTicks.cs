using Foreword.Domain.Document;

namespace Foreword.Domain.Interfaces;

/// <summary>Remembers what the last checklist printed, so the next morning's read of that page knows what each box was.</summary>
public interface IChecklistShownBook
{
    void Shown(ChecklistShown page);

    ChecklistShown? ShownOn(DateOnly date);
}

/// <summary>Reads a page for the checklist boxes the pen ticked. The reply is the model's, shaped as <see cref="ChecklistTicks.Parse"/> reads it.</summary>
public interface IChecklistTickReader
{
    Task<string> ReadAsync(byte[] page, string question, CancellationToken cancellationToken);
}
