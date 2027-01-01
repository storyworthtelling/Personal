using Foreword.Domain.Interfaces;
using Foreword.Domain.Reading;
using Storyworthtelling.Voice;

namespace Foreword.Infrastructure.Reading;

/// <summary>
/// The owner's handwriting on the reading pages, in a file of its own sealed with the vault passphrase, like the prayer
/// archive beside it and under the same rule: the page is taken off the tablet once this has it, so a file that didn't
/// open is never written over.
/// </summary>
public sealed class DrivePenNotes(IDriveTextFile file, Func<string> passphrase) : IPenNotes
{
    /// <summary>The address, not a description: a rename leaves the notes behind.</summary>
    public const string FileName = "storyworthtelling-foreword-pen-notes.json";

    private readonly SealedList<PenNote> list = new(file, passphrase, "The pen notes", PenNotesCodec.Write, PenNotesCodec.Read, PenNotesCodec.IsNewer);

    public async Task<PenNotesRead> LoadAsync(CancellationToken cancellationToken)
    {
        var (status, notes) = await list.LoadAsync(cancellationToken);
        return new PenNotesRead(status, notes);
    }

    public Task AddAsync(IReadOnlyList<PenNote> notes, CancellationToken cancellationToken) => list.ChangeAsync(kept =>
    {
        var added = notes.ExceptBy(kept.Select(note => note.Id), note => note.Id).ToList();
        return added.Count == 0 ? kept : [.. kept, .. added];
    }, cancellationToken);

    public Task RemoveAsync(IReadOnlyList<string> ids, CancellationToken cancellationToken) =>
        list.ChangeAsync(kept => kept.Any(note => ids.Contains(note.Id)) ? [.. kept.Where(note => !ids.Contains(note.Id))] : kept, cancellationToken);
}
